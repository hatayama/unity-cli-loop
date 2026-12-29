package affectedtests

import (
	"slices"
	"strings"
)

// headerPart is where a token stands in the header of a type.
type headerPart int

const (
	outsideHeader headerPart = iota
	beforeBaseList
	inBaseList
	// inBaseArguments is inside brackets in a base list, such as those around what a record passes to its base.
	inBaseArguments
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
	if header.part == inBaseList && (isNested || header.depth > 0) {
		return inBaseArguments
	}
	return header.part
}

func startsTypeHeader(tokens []token, index int) bool {
	if index+1 >= len(tokens) || tokens[index+1].kind != tokenWord {
		return false
	}
	next := tokens[index]
	if isKeyword(next, "record") {
		return startsRecord(tokens, index)
	}
	return isKeyword(next, "class") || isKeyword(next, "struct") || isKeyword(next, "interface")
}

// startsRecord tells "record Name" from the uses of record as a name, as in "{ record is null }" and "var record in".
func startsRecord(tokens []token, index int) bool {
	if isValueOperator(tokens[index+1]) {
		return false
	}
	if index == 0 || tokens[index-1].kind == tokenDirective {
		return true
	}
	previous := tokens[index-1]
	return isAnyMark(previous, "{", "}", ";", "]") || previous.kind == tokenWord && typeModifiers[previous.text]
}

var typeModifiers = wordSet("public protected internal private file new sealed abstract partial readonly unsafe")

// findBaseNames returns the names in base lists the way the code writes them, without type arguments.
func findBaseNames(baseLists []token) []string {
	names := []string{}
	depth := 0
	for index, next := range baseLists {
		switch {
		case isMark(next, "<"):
			depth++
		case isMark(next, ">"):
			depth--
		case next.kind != tokenWord || depth > 0:
		case isQualifierMark(baseLists[index-1]) && len(names) > 0:
			names[len(names)-1] += "." + next.text
		default:
			names = append(names, next.text)
		}
	}
	return names
}

// hasPart reports whether a name with dots has the given part.
func hasPart(name string, part string) bool {
	return slices.Contains(strings.Split(name, "."), part)
}
