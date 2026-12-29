package affectedtests

import (
	"slices"
	"strings"
)

// declarationReader finds the outermost types in the tokens of one file.
type declarationReader struct {
	tokens     []token
	position   int
	wanted     interest
	conditions conditionReader
	// namespaces are the open namespaces, from the outermost one on.
	namespaces []namespaceScope
	// declarationStart is where the attributes and modifiers of the next type begin.
	declarationStart int
	spans            []typeSpan
	// fileTokens are the using directives and the symbols, which count for every type of the file.
	fileTokens []token
	fileUses   *usedNames
	// assemblyTokens are the global using directives and the attributes that count for the whole assembly.
	assemblyTokens []token
	assemblyUses   *usedNames
	globalImports  imports
}

func newDeclarationReader(tokens []token, wanted interest) *declarationReader {
	return &declarationReader{
		tokens:        tokens,
		wanted:        wanted,
		conditions:    conditionReader{tokens: tokens},
		fileUses:      newUsedNames(),
		assemblyUses:  newUsedNames(),
		globalImports: newImports(),
	}
}

type namespaceScope struct {
	name string
	// imports are the namespaces that using directives inside this one open.
	imports []string
}

// typeSpan is where one outermost type stands.
type typeSpan struct {
	namespace string
	name      string
	imports   []string
	// conditions are the preprocessor lines before it that decide whether it is compiled.
	conditions []token
	start      int
	end        int
}

func (r *declarationReader) read() sourceFile {
	for r.position < len(r.tokens) {
		r.readNamespaceMember()
	}
	return r.buildFile()
}

func (r *declarationReader) current() token {
	return r.tokens[r.position]
}

// at returns the token a number of places after the position, or an empty one past the end.
func (r *declarationReader) at(offset int) token {
	if r.position+offset >= len(r.tokens) {
		return token{kind: tokenMark}
	}
	return r.tokens[r.position+offset]
}

func isMark(tested token, text string) bool {
	return tested.kind == tokenMark && tested.text == text
}

func isKeyword(tested token, text string) bool {
	return tested.kind == tokenWord && !tested.escaped && tested.text == text
}

func (r *declarationReader) readNamespaceMember() {
	next := r.current()
	switch {
	case next.kind == tokenDirective:
		r.readDirective()
	case isKeyword(next, "namespace"):
		r.readNamespace()
	case isKeyword(next, "using"):
		r.readUsing()
	case isKeyword(next, "global") && isKeyword(r.at(1), "using"):
		r.readGlobalUsing()
	case isKeyword(next, "extern"):
		r.position = r.findMark(";", r.position) + 1
		r.declarationStart = r.position
	case isKeyword(next, "delegate"):
		r.readDelegate()
	case isTypeKeyword(next) && r.at(1).kind == tokenWord:
		r.readType()
	case isMark(next, "["):
		r.readAttributes()
	case isMark(next, "}"):
		r.leaveNamespace()
	default:
		r.position++
	}
}

// readDirective keeps a preprocessor line that defines a symbol, on which any code of the file can depend.
func (r *declarationReader) readDirective() {
	if keyword := directiveKeyword(r.current().text); keyword == "define" || keyword == "undef" {
		r.fileTokens = append(r.fileTokens, r.withConditions(r.position, r.position+1)...)
	}
	r.position++
}

// withConditions returns the tokens between two positions after the preprocessor lines that decide whether they are
// compiled.
func (r *declarationReader) withConditions(start int, end int) []token {
	return slices.Concat(r.conditions.readTo(start), r.tokens[start:end])
}

func (r *declarationReader) namespace() string {
	names := []string{}
	for _, scope := range r.namespaces {
		names = append(names, scope.name)
	}
	return strings.Join(names, ".")
}

func (r *declarationReader) readNamespace() {
	r.position++
	name := strings.Builder{}
	for r.position < len(r.tokens) && !isMark(r.current(), "{") && !isMark(r.current(), ";") {
		if r.current().kind != tokenDirective {
			name.WriteString(r.current().text)
		}
		r.position++
	}
	r.position++
	r.declarationStart = r.position
	r.namespaces = append(r.namespaces, namespaceScope{name: name.String()})
}

func (r *declarationReader) leaveNamespace() {
	r.position++
	r.declarationStart = r.position
	if len(r.namespaces) > 0 {
		r.namespaces = r.namespaces[:len(r.namespaces)-1]
	}
}

// readUsing reads one using directive.
func (r *declarationReader) readUsing() {
	start := r.position
	directive := r.takeStatement()
	r.fileTokens = append(r.fileTokens, r.withConditions(start, r.position)...)
	namespace := importNames(directive[1:], r.fileUses, r.wanted)
	if namespace == "" {
		return
	}
	if len(r.namespaces) == 0 {
		r.fileUses.namespaces[namespace] = true
		return
	}
	scope := &r.namespaces[len(r.namespaces)-1]
	scope.imports = append(scope.imports, namespace)
	// The name can also begin in one of the namespaces around the directive.
	for _, enclosing := range enclosingNamespaces(r.namespace()) {
		scope.imports = append(scope.imports, joinName(enclosing, namespace))
	}
}

func (r *declarationReader) readGlobalUsing() {
	start := r.position
	directive := r.takeStatement()
	r.assemblyTokens = append(r.assemblyTokens, r.withConditions(start, r.position)...)
	shared := newUsedNames()
	if namespace := importNames(directive[2:], shared, r.wanted); namespace != "" {
		shared.namespaces[namespace] = true
	}
	r.assemblyUses.add(shared)
	r.globalImports.add(shared.imports)
}

// takeStatement returns the tokens up to and with the next semicolon, and moves past them.
func (r *declarationReader) takeStatement() []token {
	end := min(r.findMark(";", r.position)+1, len(r.tokens))
	statement := r.tokens[r.position:end]
	r.position = end
	r.declarationStart = end
	return statement
}

// importNames adds the names of a using directive, given without the keyword, and returns the namespace it
// opens; "" when it imports a type or declares an alias.
func importNames(directive []token, names *usedNames, wanted interest) string {
	if len(directive) > 0 && isKeyword(directive[0], "static") {
		names.collect(directive[1:], wanted)
		return ""
	}
	for index, mark := range directive {
		if isMark(mark, "=") && index > 0 {
			names.aliases[directive[index-1].text] = true
			names.collect(directive[index+1:], wanted)
			return ""
		}
	}
	namespace := strings.Builder{}
	for _, part := range directive {
		switch {
		case isMark(part, "::"):
			// The word before it is no part of the name, as in "global::".
			namespace.Reset()
		case part.kind == tokenWord || isMark(part, "."):
			namespace.WriteString(part.text)
		}
	}
	return namespace.String()
}

func (r *declarationReader) readAttributes() {
	start := r.position
	end := r.findClosing(start)
	isForAssembly := isMark(r.at(2), ":") && (isKeyword(r.at(1), "assembly") || isKeyword(r.at(1), "module"))
	r.position = end
	if !isForAssembly {
		return
	}
	r.declarationStart = end
	// Why drop these: they only let another assembly compile, and tests add them all the time.
	attribute := r.tokens[start:end]
	if slices.ContainsFunc(attribute, func(part token) bool { return part.text == "InternalsVisibleTo" }) {
		return
	}
	r.assemblyTokens = append(r.assemblyTokens, r.withConditions(start, end)...)
	r.assemblyUses.collect(attribute, r.wanted)
}

func (r *declarationReader) readType() {
	nameAt := r.position + 1
	if isKeyword(r.current(), "record") && (isKeyword(r.at(1), "struct") || isKeyword(r.at(1), "class")) {
		nameAt++
	}
	if nameAt >= len(r.tokens) {
		r.position = len(r.tokens)
		return
	}
	r.addType(r.tokens[nameAt].text, r.findTypeEnd(nameAt))
}

func (r *declarationReader) readDelegate() {
	end := min(r.findMark(";", r.position)+1, len(r.tokens))
	name := r.findDelegateName(r.position+1, end)
	if name == "" {
		r.position = end
		return
	}
	r.addType(name, end)
}

// findDelegateName returns the last word before the parameters, which follow the return type and the name.
func (r *declarationReader) findDelegateName(from int, end int) string {
	if from < end && isMark(r.tokens[from], "(") {
		// The return type is a tuple.
		from = r.findClosing(from)
	}
	name := ""
	depth := 0
	for _, next := range r.tokens[min(from, end):end] {
		switch {
		case isMark(next, "<"):
			depth++
		case isMark(next, ">"):
			depth--
		case depth > 0:
		case isMark(next, "("):
			return name
		case next.kind == tokenWord:
			name = next.text
		}
	}
	return name
}

func (r *declarationReader) addType(name string, end int) {
	imports := []string{}
	for _, scope := range r.namespaces {
		imports = append(imports, scope.imports...)
	}
	start := r.declarationStart
	for r.tokens[start].kind == tokenDirective {
		start++
	}
	r.spans = append(r.spans, typeSpan{
		namespace:  r.namespace(),
		name:       name,
		imports:    imports,
		conditions: r.conditions.readTo(start),
		start:      start,
		end:        end,
	})
	r.position = end
	r.declarationStart = end
}

// findMark returns the position of the next mark, or the number of tokens when there is none.
func (r *declarationReader) findMark(text string, from int) int {
	for index := from; index < len(r.tokens); index++ {
		if isMark(r.tokens[index], text) {
			return index
		}
	}
	return len(r.tokens)
}

// findClosing returns the position after the bracket that closes the one at open.
func (r *declarationReader) findClosing(open int) int {
	depth := 0
	for index := open; index < len(r.tokens); index++ {
		depth += bracketStep(r.tokens[index])
		if depth == 0 {
			return index + 1
		}
	}
	return len(r.tokens)
}

func bracketStep(mark token) int {
	if mark.kind != tokenMark {
		return 0
	}
	switch mark.text {
	case "(", "[", "{":
		return 1
	case ")", "]", "}":
		return -1
	default:
		return 0
	}
}

// findTypeEnd returns the position after the body, or after the semicolon of a type without one.
func (r *declarationReader) findTypeEnd(from int) int {
	now := readState{}
	// Both branches of a conditional block can open the same brace, so each one starts from the same state.
	blockStarts := []readState{}
	for index := from; index < len(r.tokens); index++ {
		next := r.tokens[index]
		if next.kind == tokenDirective {
			now, blockStarts = followDirective(next.text, now, blockStarts)
			continue
		}
		// A header can have braces inside its brackets, as in "record A(int i) : B(new[] { i });".
		now.isBodyOpen = now.isBodyOpen || now.depth == 0 && isMark(next, "{")
		now.depth += bracketStep(next)
		isEnd := now.isBodyOpen && isMark(next, "}") || !now.isBodyOpen && isMark(next, ";")
		if now.depth == 0 && isEnd {
			return index + 1
		}
	}
	return len(r.tokens)
}

// readState is how far a type has been read.
type readState struct {
	depth      int
	isBodyOpen bool
}

// followDirective returns the state after a preprocessor line, and the states at the start of the conditional blocks
// still open.
func followDirective(directive string, now readState, blockStarts []readState) (readState, []readState) {
	switch directiveKeyword(directive) {
	case "if":
		return now, append(blockStarts, now)
	case "elif", "else":
		if len(blockStarts) == 0 {
			// The block began before the type, so this branch starts it again.
			return readState{}, blockStarts
		}
		return blockStarts[len(blockStarts)-1], blockStarts
	case "endif":
		return now, blockStarts[:max(len(blockStarts)-1, 0)]
	default:
		return now, blockStarts
	}
}

func (r *declarationReader) buildFile() sourceFile {
	r.fileUses.namespaces[""] = true
	r.assemblyUses.imports.add(r.fileUses.imports)
	file := sourceFile{
		assemblyDigest: digestTokens(r.assemblyTokens),
		assemblyUses:   r.assemblyUses,
		globalImports:  r.globalImports,
	}
	for _, span := range r.spans {
		file.types = append(file.types, r.buildType(span))
	}
	return file
}

func (r *declarationReader) buildType(span typeSpan) declaredType {
	tokens := r.tokens[span.start:span.end]
	body, baseLists := splitBaseLists(tokens)
	uses := newUsedNames()
	uses.add(r.fileUses)
	uses.collect(body, r.wanted)
	for _, namespace := range append(enclosingNamespaces(span.namespace), span.imports...) {
		uses.namespaces[namespace] = true
	}
	bases := newUsedNames()
	bases.imports.add(uses.imports)
	bases.collect(baseLists, r.wanted)
	return declaredType{
		namespace:        span.namespace,
		name:             span.name,
		digest:           digestTokens(slices.Concat(r.fileTokens, span.conditions, tokens)),
		uses:             uses,
		bases:            bases,
		baseNames:        findBaseNames(baseLists),
		ownBaseNames:     findBaseNames(findOwnBaseList(tokens)),
		extensionMethods: findExtensionMethods(tokens),
	}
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
