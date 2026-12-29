package affectedtests

import (
	"slices"
	"strings"
	"unicode"
)

// conditionReader follows the conditional blocks of a file, to tell which preprocessor lines decide whether a
// declaration is compiled.
type conditionReader struct {
	tokens   []token
	position int
	// blocks are those open at the position, each with the lines that began its branches up to there.
	blocks [][]token
}

// readTo returns the lines that decide whether the token at a position is compiled. The position must not be before
// the one of the last call.
func (reader *conditionReader) readTo(position int) []token {
	for ; reader.position < position; reader.position++ {
		if next := reader.tokens[reader.position]; next.kind == tokenDirective {
			reader.follow(next)
		}
	}
	return slices.Concat(reader.blocks...)
}

func (reader *conditionReader) follow(line token) {
	last := len(reader.blocks) - 1
	switch directiveKeyword(line.text) {
	case "if":
		reader.blocks = append(reader.blocks, []token{line})
	case "elif", "else":
		if last >= 0 {
			reader.blocks[last] = append(reader.blocks[last], line)
		}
	case "endif":
		reader.blocks = reader.blocks[:max(last, 0)]
	}
}

// directiveKeyword returns the first word of a preprocessor line. A bracket or "!" can follow it without a space.
func directiveKeyword(line string) string {
	end := strings.IndexFunc(line, func(letter rune) bool { return !unicode.IsLetter(letter) })
	if end < 0 {
		return line
	}
	return line[:end]
}
