package affectedtests

// keywordMethods are the extension methods that a keyword can call.
var keywordMethods = map[string][]string{
	"await":      {"GetAwaiter", "GetAsyncEnumerator"},
	"descending": {"OrderByDescending", "ThenByDescending"},
	"foreach":    {"GetEnumerator"},
	"from":       {"SelectMany", "Cast"},
	"group":      {"GroupBy"},
	"join":       {"Join", "GroupJoin"},
	"let":        {"Select"},
	"orderby":    {"OrderBy", "ThenBy"},
	"select":     {"Select"},
	"where":      {"Where"},
}

// implicitCallReader finds where code calls extension methods without naming them.
type implicitCallReader struct {
	patterns patternReader
}

// read returns the names of the extension methods that code can call at the next token. It has to be called for each token
// in order.
func (reader *implicitCallReader) read(index int) []string {
	tokens := reader.patterns.tokens
	next := tokens[index]
	isPositional := reader.patterns.read(index)
	switch {
	case isPositional || takesValueApart(tokens, index):
		return []string{"Deconstruct"}
	case fillsCollection(tokens, index):
		return []string{"Add"}
	case next.kind == tokenWord && !next.isEscaped():
		return keywordMethods[next.text]
	default:
		return nil
	}
}

// takesValueApart reports whether the mark at index is the "=" of "(a, b) = value", or the bracket before the names in
// "foreach (var (a, b) in values)" and "foreach ((int a, int b) in values)".
func takesValueApart(tokens []token, index int) bool {
	if index < 1 {
		return false
	}
	if isAssignment(tokens, index) {
		return isMark(tokens[index-1], ")")
	}
	before := index - 1
	if isKeyword(tokens[before], "var") {
		before--
	}
	return isMark(tokens[index], "(") && before > 0 && isKeyword(tokens[before-1], "foreach")
}

// isAssignment tells "=" from the marks of "==" and "=>".
func isAssignment(tokens []token, index int) bool {
	return index+1 < len(tokens) && isMark(tokens[index], "=") && !isAnyMark(tokens[index+1], "=", ">")
}

// fillsCollection reports whether the mark at index is the brace before the elements of a new collection, as in
// "new List<int> { 1, 2 }".
func fillsCollection(tokens []token, index int) bool {
	if index < 1 || !isMark(tokens[index], "{") || !startsElement(tokens, index+1) {
		return false
	}
	created := index - 1
	if isMark(tokens[created], "=") {
		// As in "new Bag { Items = { 1, 2 } }". An array looks the same, as in "int[] ids = { 1, 2 }", and counts as well.
		return true
	}
	if isMark(tokens[created], ")") {
		created = findOpening(tokens, created, "(", ")") - 1
		if created >= 0 && isKeyword(tokens[created], "new") {
			return true
		}
	}
	start := findNameStart(tokens, created)
	return start > 0 && isKeyword(tokens[start-1], "new")
}

// startsElement tells the first element of a collection from "Name = value", "[key] = value", and the end.
func startsElement(tokens []token, index int) bool {
	if index >= len(tokens) || isMark(tokens[index], "}") {
		return false
	}
	end := index + 1
	if isMark(tokens[index], "[") {
		end = findClosing(tokens, index)
	}
	return !isAssignment(tokens, end)
}

// patternReader follows the patterns in tokens, as in "is Point(1, 2)", "case { Start: (1, 2) }", and
// "switch { (1, 2) => 3 }".
type patternReader struct {
	tokens []token
	// open says for each open bracket what stands in it.
	open []bracketContent
}

type bracketContent int

const (
	otherContent bracketContent = iota
	// patternContent is the parts of a pattern.
	patternContent
	// armContent is the arms of a switch expression, each of which begins with a pattern.
	armContent
)

// read reports whether the next token is the bracket of a positional pattern, which takes a value apart. It has to be
// called for each token in order.
func (reader *patternReader) read(index int) bool {
	switch bracketStep(reader.tokens[index]) {
	case 1:
		content := reader.findContent(index)
		reader.open = append(reader.open, content)
		return content == patternContent && isMark(reader.tokens[index], "(")
	case -1:
		reader.open = reader.open[:max(len(reader.open)-1, 0)]
	}
	return false
}

// findContent returns what stands in the bracket that opens at index.
func (reader *patternReader) findContent(index int) bracketContent {
	if index > 0 && isMark(reader.tokens[index], "{") && isKeyword(reader.tokens[index-1], "switch") {
		return armContent
	}
	// The name of a type can stand before the bracket.
	if reader.startsPattern(index) || reader.startsPattern(findNameStart(reader.tokens, index-1)) {
		return patternContent
	}
	return otherContent
}

// startsPattern reports whether what begins at index is a pattern.
func (reader *patternReader) startsPattern(index int) bool {
	if index < 1 {
		return false
	}
	previous := reader.tokens[index-1]
	if previous.kind == tokenWord {
		return !previous.isEscaped() && patternWords[previous.text]
	}
	around := otherContent
	if len(reader.open) > 0 {
		around = reader.open[len(reader.open)-1]
	}
	switch around {
	case patternContent:
		// The dot is that of "..", which a pattern for the rest of a list can follow.
		return isAnyMark(previous, "[", ",", ":", ".")
	case armContent:
		return isAnyMark(previous, "{", ",")
	default:
		return false
	}
}

// patternWords are those that a pattern can follow.
var patternWords = wordSet("and case is not or")
