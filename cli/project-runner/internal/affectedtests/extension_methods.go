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

// findNameStart returns the position where the name of a type begins whose last token is at index, as in "Outer<int>.Name"
// and "List<int>". It is negative when there is none.
func findNameStart(tokens []token, index int) int {
	for index >= 0 {
		if isMark(tokens[index], ">") {
			index = findTypeArguments(tokens, index) - 1
		}
		if index < 1 || !isQualifierMark(tokens[index-1]) {
			return index
		}
		index -= 2
	}
	return index
}

// findTypeArguments returns the position of the "<" that the ">" at index belongs to, or -1 when it compares values.
// Why it stops at the first token that no type argument has: each search would go through all the code before a comparison.
func findTypeArguments(tokens []token, index int) int {
	for depth := 0; index >= 0; index-- {
		next := tokens[index]
		switch {
		case isMark(next, ">"):
			depth++
		case isMark(next, "<"):
			depth--
		case next.kind != tokenWord && next.kind != tokenDirective && !isAnyMark(next, ",", ".", "::", "?", "*", "(", ")", "[", "]"):
			return -1
		}
		if depth == 0 {
			return index
		}
	}
	return -1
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
