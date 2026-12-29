package affectedtests

const attributeSuffix = "Attribute"

// attributeReader follows the attribute lists in tokens.
type attributeReader struct {
	tokens []token
	// open says for each open bracket whether an attribute list began with it, and closed the same for the last closed one.
	open   []bool
	closed bool
}

// read reports whether the name of an attribute ends at the next token. It has to be called for each token in order.
func (reader *attributeReader) read(index int) bool {
	switch bracketStep(reader.tokens[index]) {
	case 1:
		reader.open = append(reader.open, reader.startsList(index))
	case -1:
		reader.closed = reader.isInList()
		reader.open = reader.open[:max(len(reader.open)-1, 0)]
	}
	return reader.isInList() && reader.tokens[index].kind == tokenWord && isListedName(reader.tokens, index)
}

func (reader *attributeReader) isInList() bool {
	return len(reader.open) > 0 && reader.open[len(reader.open)-1]
}

// startsList tells the bracket before attributes from that of an index or an array, which follows a value or a type, and
// from that of a list of values, which nothing it could belong to follows.
func (reader *attributeReader) startsList(index int) bool {
	tokens := reader.tokens
	if !isMark(tokens[index], "[") {
		return false
	}
	if end := findClosing(tokens, index); end < len(tokens) && !canHaveAttributes(tokens[end]) {
		return false
	}
	switch {
	case index == 0 || tokens[index-1].kind == tokenDirective || isKeyword(tokens[index-1], "return"):
		return true
	case isMark(tokens[index-1], "]"):
		return reader.closed
	default:
		return tokens[index-1].kind == tokenMark && !isMark(tokens[index-1], "!")
	}
}

// canHaveAttributes reports whether the token can begin what stands after attributes: a declaration, a lambda, a
// preprocessor line, or more attributes.
func canHaveAttributes(next token) bool {
	switch next.kind {
	case tokenWord:
		return next.isEscaped() || !valueOperators[next.text]
	case tokenDirective:
		return true
	default:
		return isAnyMark(next, "[", "(", "~")
	}
}

// isListedName reports whether the word at index ends one of the names in a list, as in "[target: First, Outer.Second(1)]".
func isListedName(tokens []token, index int) bool {
	if index+1 >= len(tokens) || !isAnyMark(tokens[index+1], "]", "(", ",", "<") {
		return false
	}
	start := findNameStart(tokens, index)
	return start > 0 && isAnyMark(tokens[start-1], "[", ",", ":")
}

// addAttribute adds the attribute whose name ends at index. It can be inside a type that the name begins with.
func (names *usedNames) addAttribute(tokens []token, index int, wanted interest) {
	word := tokens[index].text
	if fullName := word + attributeSuffix; wanted.types[fullName] {
		names.marks[fullName] = true
		names.addTypeName(tokens, index, fullName)
	} else if wanted.types[word] {
		names.marks[word] = true
	}
	for ; index >= 2 && isQualifierMark(tokens[index-1]); index -= 2 {
		if around := tokens[index-2].text; wanted.types[around] {
			names.marks[around] = true
		}
	}
}
