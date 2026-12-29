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
	part := outsideHeader
	for index, next := range tokens {
		part = followHeader(part, tokens, index)
		if part == inBaseList {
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
	part := outsideHeader
	for index, next := range tokens {
		former := part
		part = followHeader(part, tokens, index)
		if part == inBaseList {
			own = append(own, next)
		}
		if former != outsideHeader && part == outsideHeader {
			break
		}
	}
	return own
}

func followHeader(part headerPart, tokens []token, index int) headerPart {
	next := tokens[index]
	switch {
	case startsTypeHeader(tokens, index):
		return beforeBaseList
	case part == outsideHeader:
		return outsideHeader
	case isMark(next, "{") || isMark(next, ";"):
		return outsideHeader
	case isKeyword(next, "where"):
		return inConstraints
	case part == beforeBaseList && isMark(next, ":"):
		return inBaseList
	default:
		return part
	}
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
