package affectedtests

// findExtensionMethods returns the names of the extension methods declared in the tokens of a type.
func findExtensionMethods(tokens []token) []string {
	names := []string{}
	for index, next := range tokens {
		if !isKeyword(next, "this") || index+1 >= len(tokens) || !startsParameterType(tokens[index+1]) {
			continue
		}
		if name := methodNameBefore(tokens, index); name != "" {
			names = append(names, name)
		}
	}
	return names
}

// startsParameterType tells "this Type name" from the uses of this as a value.
func startsParameterType(next token) bool {
	return next.kind == tokenWord && !isValueOperator(next) || isMark(next, "(")
}

// isValueOperator reports whether the word can follow a value or a pattern.
func isValueOperator(word token) bool {
	return !word.isEscaped() && valueOperators[word.text]
}

var valueOperators = wordSet("and as is or switch when with")

// parameterModifiers can stand before this, as in "ref this Type name".
var parameterModifiers = wordSet("in readonly ref scoped")

// methodNameBefore returns the name of the method whose first parameter has the modifier at index; "" when the
// modifier does not stand there.
func methodNameBefore(tokens []token, index int) string {
	index--
	for index >= 0 && tokens[index].kind == tokenWord && parameterModifiers[tokens[index].text] {
		index--
	}
	for index >= 0 && isMark(tokens[index], "]") {
		index = findOpening(tokens, index, "[", "]") - 1
	}
	if index < 1 || !isMark(tokens[index], "(") {
		return ""
	}
	index--
	if isMark(tokens[index], ">") {
		index = findOpening(tokens, index, "<", ">") - 1
	}
	if index < 0 || tokens[index].kind != tokenWord {
		return ""
	}
	return tokens[index].text
}

// keywordMethods are the methods that a keyword calls.
var keywordMethods = map[string]string{
	"await":      "GetAwaiter",
	"descending": "OrderByDescending",
	"foreach":    "GetEnumerator",
	"from":       "SelectMany",
	"group":      "GroupBy",
	"join":       "Join",
	"let":        "Select",
	"orderby":    "OrderBy",
	"select":     "Select",
	"where":      "Where",
}

// findImplicitMethod returns the name of the extension method that code can call at index without naming it; "" for none.
func findImplicitMethod(tokens []token, index int) string {
	next := tokens[index]
	switch {
	case takesValueApart(tokens, index):
		return "Deconstruct"
	case isKeyword(next, "foreach") && index > 0 && isKeyword(tokens[index-1], "await"):
		return "GetAsyncEnumerator"
	case next.kind == tokenWord && !next.isEscaped():
		return keywordMethods[next.text]
	default:
		return ""
	}
}

// takesValueApart reports whether the mark at index is the "=" of "(a, b) = value", the first bracket in
// "foreach ((int a, int b) in values)", or that of a pattern such as "is (1, 2)", "case Point(1, 2)", and
// "switch { (1, 2) =>".
func takesValueApart(tokens []token, index int) bool {
	if isMark(tokens[index], "=") {
		// Not in "(a) == b" and "(a, b) => c".
		return index > 0 && isMark(tokens[index-1], ")") && index+1 < len(tokens) && !isAnyMark(tokens[index+1], "=", ">")
	}
	if !isMark(tokens[index], "(") {
		return false
	}
	before := index - 1
	if before >= 0 && tokens[before].kind == tokenWord && !patternWords[tokens[before].text] {
		// The name of a type, or var.
		before = findNameStart(tokens, before) - 1
	}
	if before < 0 {
		return false
	}
	if tokens[before].kind == tokenWord {
		return patternWords[tokens[before].text]
	}
	return before > 0 && (isMark(tokens[before], "(") && isKeyword(tokens[before-1], "foreach") ||
		isMark(tokens[before], "{") && isKeyword(tokens[before-1], "switch"))
}

// patternWords are those that a pattern can follow.
var patternWords = wordSet("and case is not or")

// findNameStart returns the position where the name begins whose last part is at index, as in "Outer.Name".
func findNameStart(tokens []token, index int) int {
	for index >= 2 && isQualifierMark(tokens[index-1]) {
		index -= 2
	}
	return index
}

// findOpening returns the position of the mark that the closing one at index belongs to, or -1.
func findOpening(tokens []token, index int, opening string, closing string) int {
	for depth := 0; index >= 0; index-- {
		switch {
		case isMark(tokens[index], closing):
			depth++
		case isMark(tokens[index], opening):
			depth--
		}
		if depth == 0 {
			return index
		}
	}
	return -1
}
