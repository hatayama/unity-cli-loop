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
	if next.kind == tokenWord {
		return next.isEscaped() || !valueOperators[next.text]
	}
	return isMark(next, "(")
}

var valueOperators = wordSet("as is switch with")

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
	switch next := tokens[index]; {
	case next.kind == tokenWord && !next.isEscaped() && keywordMethods[next.text] != "":
		return keywordMethods[next.text]
	case isKeyword(next, "var") && index+1 < len(tokens) && isMark(tokens[index+1], "("):
		return "Deconstruct"
	case isMark(next, "=") && index > 0 && isMark(tokens[index-1], ")"):
		// Not in "(x) == y" and "(x, y) => x".
		if index+1 < len(tokens) && !isAnyMark(tokens[index+1], "=", ">") {
			return "Deconstruct"
		}
	}
	return ""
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
