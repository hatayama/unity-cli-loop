package affectedtests

import (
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
	if imported == "" {
		return
	}
	scope.imports[imported] = true
	// The name can also begin in one of the namespaces around the directive.
	for _, around := range enclosing {
		scope.imports[joinName(around, imported)] = true
	}
}

// openNamespaces are the namespaces around a position, from the outermost one on.
type openNamespaces []*namespaceScope

func (open openNamespaces) name() string {
	names := []string{}
	for _, scope := range open {
		names = append(names, scope.name)
	}
	return strings.Join(names, ".")
}

// namespaceReader follows which namespaces are open.
// Why several alternatives: the branches of a conditional block can open different ones, and a type after the block is in
// the one that the compiler took.
type namespaceReader struct {
	alternatives []openNamespaces
	blocks       []namespaceBlock
}

// namespaceBlock is an open conditional block.
type namespaceBlock struct {
	before []openNamespaces
	// after are the alternatives at the end of its branches so far.
	after []openNamespaces
}

func newNamespaceReader() *namespaceReader {
	return &namespaceReader{alternatives: []openNamespaces{{}}}
}

func (reader *namespaceReader) enter(scope *namespaceScope) {
	entered := []openNamespaces{}
	for _, open := range reader.alternatives {
		entered = append(entered, append(slices.Clone(open), scope))
	}
	reader.alternatives = entered
}

func (reader *namespaceReader) leave() {
	left := []openNamespaces{}
	for _, open := range reader.alternatives {
		left = append(left, open[:max(len(open)-1, 0)])
	}
	reader.alternatives = distinctNamespaces(left)
}

// followDirective takes a preprocessor line, which can begin or end a branch.
func (reader *namespaceReader) followDirective(line string) {
	last := len(reader.blocks) - 1
	switch keyword := directiveKeyword(line); {
	case keyword == "if":
		reader.blocks = append(reader.blocks, namespaceBlock{before: reader.alternatives})
	case last < 0:
	case keyword == "elif" || keyword == "else":
		reader.blocks[last].after = append(reader.blocks[last].after, reader.alternatives...)
		reader.alternatives = reader.blocks[last].before
	case keyword == "endif":
		reader.alternatives = distinctNamespaces(append(reader.blocks[last].after, reader.alternatives...))
		reader.blocks = reader.blocks[:last]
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
		for _, scope := range open {
			if !slices.Contains(scopes, scope) {
				scopes = append(scopes, scope)
			}
		}
	}
	return scopes
}

func distinctNamespaces(alternatives []openNamespaces) []openNamespaces {
	distinct := []openNamespaces{}
	for _, open := range alternatives {
		if !slices.ContainsFunc(distinct, func(known openNamespaces) bool { return slices.Equal(known, open) }) {
			distinct = append(distinct, open)
		}
	}
	return distinct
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
