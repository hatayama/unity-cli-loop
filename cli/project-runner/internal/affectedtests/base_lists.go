package affectedtests

// headerPart is where a token stands in the header of a type.
type headerPart int

const (
	outsideHeader headerPart = iota
	beforeBaseList
	inBaseList
	inConstraints
)

// splitBaseLists separates the base lists of the types declared in tokens from the rest.
func splitBaseLists(tokens []token) (rest []token, baseLists []token) {
	rest = make([]token, 0, len(tokens))
	header := headerReader{tokens: tokens}
	for index, next := range tokens {
		if header.read(index) == inBaseList {
			baseLists = append(baseLists, next)
			continue
		}
		rest = append(rest, next)
	}
	return rest, baseLists
}

// findOwnBaseList returns the base list of the first type declared in tokens, without those of the types inside it.
func findOwnBaseList(tokens []token) []token {
	own := []token{}
	header := headerReader{tokens: tokens}
	for index, next := range tokens {
		former := header.part
		part := header.read(index)
		if part == inBaseList {
			own = append(own, next)
		}
		if former != outsideHeader && part == outsideHeader {
			break
		}
	}
	return own
}

// headerReader follows the headers of the types declared in tokens.
type headerReader struct {
	tokens []token
	part   headerPart
	// depth counts the open brackets in a header, whose content belongs to the part around them.
	depth int
}

// read returns the part in which the next token stands. It has to be called for each token in order.
func (header *headerReader) read(index int) headerPart {
	next := header.tokens[index]
	if startsTypeHeader(header.tokens, index) {
		header.part = beforeBaseList
		header.depth = 0
		return header.part
	}
	if header.part == outsideHeader {
		return header.part
	}
	isNested := header.depth > 0
	header.depth += bracketStep(next)
	switch {
	case isNested:
	case isMark(next, "{") || isMark(next, ";"):
		header.part = outsideHeader
	case isKeyword(next, "where"):
		header.part = inConstraints
	case header.part == beforeBaseList && isMark(next, ":"):
		header.part = inBaseList
	}
	return header.part
}

func startsTypeHeader(tokens []token, index int) bool {
	next := tokens[index]
	if next.kind != tokenWord || next.escaped || index+1 >= len(tokens) {
		return false
	}
	name := tokens[index+1]
	switch next.text {
	case "class", "struct", "interface", "record":
		// A constraint can also be written "class", and another one can follow it.
		return name.kind == tokenWord && !isKeyword(name, "where")
	default:
		return false
	}
}

// findBaseNames returns the last part of each name in base lists that is not inside type arguments.
func findBaseNames(baseLists []token) []string {
	names := []string{}
	depth := 0
	for index, next := range baseLists {
		switch {
		case isMark(next, "<") || isMark(next, "("):
			depth++
		case isMark(next, ">") || isMark(next, ")"):
			depth--
		case next.kind == tokenWord && depth == 0 && !isFollowedByPart(baseLists, index):
			names = append(names, next.text)
		}
	}
	return names
}

func isFollowedByPart(tokens []token, index int) bool {
	return index+1 < len(tokens) && isQualifierMark(tokens[index+1])
}
