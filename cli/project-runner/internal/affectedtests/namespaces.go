package affectedtests

import (
	"maps"
	"slices"
	"strings"
)

// namespaceScope is an open namespace.
type namespaceScope struct {
	name string
	// tokens are the using directives inside it, and the preprocessor lines that decide whether they and it count.
	tokens []token
	// imports are the namespaces that these directives open.
	imports map[string]bool
}

// addUsing adds a using directive inside the namespace. imported is the namespace that it opens, or "" for none, and
// enclosing are this namespace and those around it.
func (scope *namespaceScope) addUsing(directive []token, imported string, enclosing []string) {
	scope.tokens = append(scope.tokens, directive...)
	scope.imports[imported] = true
	// The name can also begin in one of the namespaces around the directive.
	for _, around := range enclosing {
		scope.imports[joinName(around, imported)] = true
	}
}

// openNamespaces are the namespaces around a position under certain conditions.
type openNamespaces struct {
	// scopes begin with the outermost namespace.
	scopes []*namespaceScope
	// conditions says which preprocessor conditions are true or false then.
	conditions map[string]bool
}

func (open openNamespaces) name() string {
	names := []string{}
	for _, scope := range open.scopes {
		names = append(names, scope.name)
	}
	return strings.Join(names, ".")
}

// under returns the same namespaces with one more known condition.
func (open openNamespaces) under(condition string, isTrue bool) openNamespaces {
	conditions := maps.Clone(open.conditions)
	conditions[condition] = isTrue
	return openNamespaces{scopes: open.scopes, conditions: conditions}
}

// namespaceReader follows which namespaces are open.
// Why several alternatives: a conditional block can open a namespace that ends in another one, and what stands between
// them is in the namespace that the compiler took.
type namespaceReader struct {
	alternatives []openNamespaces
	blocks       []namespaceBlock
}

// namespaceBlock is an open conditional block.
type namespaceBlock struct {
	// finished are the alternatives at the end of its earlier branches, and others those in which none of its conditions
	// was true so far.
	finished []openNamespaces
	others   []openNamespaces
}

func newNamespaceReader() *namespaceReader {
	return &namespaceReader{alternatives: []openNamespaces{{conditions: map[string]bool{}}}}
}

func (reader *namespaceReader) enter(scope *namespaceScope) {
	for index, open := range reader.alternatives {
		reader.alternatives[index].scopes = append(slices.Clone(open.scopes), scope)
	}
}

func (reader *namespaceReader) leave() {
	for index, open := range reader.alternatives {
		reader.alternatives[index].scopes = open.scopes[:max(len(open.scopes)-1, 0)]
	}
	reader.alternatives = mergeAlternatives(reader.alternatives)
}

// followDirective takes a preprocessor line, which can begin or end a branch.
func (reader *namespaceReader) followDirective(line string) {
	keyword := directiveKeyword(line)
	condition := line[len(keyword):]
	switch keyword {
	case "if":
		reader.blocks = append(reader.blocks, namespaceBlock{others: reader.alternatives})
		reader.enterBranch(condition)
		return
	case "define", "undef":
		reader.forgetConditions()
		return
	}
	if len(reader.blocks) == 0 {
		return
	}
	block := &reader.blocks[len(reader.blocks)-1]
	switch keyword {
	case "elif":
		block.finished = append(block.finished, reader.alternatives...)
		reader.enterBranch(condition)
	case "else":
		block.finished = append(block.finished, reader.alternatives...)
		reader.alternatives, block.others = block.others, nil
	case "endif":
		reader.alternatives = mergeAlternatives(slices.Concat(block.finished, reader.alternatives, block.others))
		reader.blocks = reader.blocks[:len(reader.blocks)-1]
	}
}

// forgetConditions drops what is known about the conditions, which a changed symbol can turn into the opposite.
func (reader *namespaceReader) forgetConditions() {
	for index := range reader.alternatives {
		reader.alternatives[index].conditions = map[string]bool{}
	}
}

// enterBranch goes on with the alternatives in which the condition of the next branch can be true.
func (reader *namespaceReader) enterBranch(condition string) {
	block := &reader.blocks[len(reader.blocks)-1]
	candidates := block.others
	reader.alternatives, block.others = nil, nil
	for _, open := range candidates {
		isTrue, isKnown := open.conditions[condition]
		if !isKnown || isTrue {
			reader.alternatives = append(reader.alternatives, open.under(condition, true))
		}
		if !isKnown || !isTrue {
			block.others = append(block.others, open.under(condition, false))
		}
	}
}

// names returns the full names of the namespace that is open.
func (reader *namespaceReader) names() []string {
	names := []string{}
	for _, open := range reader.alternatives {
		names = append(names, open.name())
	}
	return names
}

// scopes returns every open namespace.
func (reader *namespaceReader) scopes() []*namespaceScope {
	scopes := []*namespaceScope{}
	for _, open := range reader.alternatives {
		for _, scope := range open.scopes {
			if !slices.Contains(scopes, scope) {
				scopes = append(scopes, scope)
			}
		}
	}
	return scopes
}

// maxAlternatives is more than code has whose blocks match each other. Without a limit, each block that closes a namespace
// under another condition than the one that opened it could double the alternatives.
const maxAlternatives = 16

// mergeAlternatives joins the alternatives with the same open namespaces, which need only the conditions they share.
func mergeAlternatives(alternatives []openNamespaces) []openNamespaces {
	merged := []openNamespaces{}
	for _, open := range alternatives {
		index := slices.IndexFunc(merged, func(known openNamespaces) bool { return slices.Equal(known.scopes, open.scopes) })
		if index < 0 {
			merged = append(merged, open)
			continue
		}
		maps.DeleteFunc(merged[index].conditions, func(condition string, isTrue bool) bool {
			known, isKnown := open.conditions[condition]
			return !isKnown || known != isTrue
		})
	}
	return merged[:min(len(merged), maxAlternatives)]
}

// enclosingNamespaces returns the namespace and those around it.
func enclosingNamespaces(namespace string) []string {
	enclosing := []string{}
	for namespace != "" {
		enclosing = append(enclosing, namespace)
		namespace = namespace[:max(strings.LastIndexByte(namespace, '.'), 0)]
	}
	return enclosing
}
