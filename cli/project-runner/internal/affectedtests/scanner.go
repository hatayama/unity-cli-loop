package affectedtests

import (
	"hash/fnv"
	"strings"
	"unicode"
	"unicode/utf8"
)

type tokenKind int

const (
	// tokenWord is an identifier or a keyword.
	tokenWord tokenKind = iota
	// tokenString is a whole string literal without interpolation; its text is the content between the quotes.
	tokenString
	// tokenText is a number, a character, or a piece of text around an interpolation.
	tokenText
	// tokenDirective is a preprocessor line.
	tokenDirective
	// tokenMark is a punctuation mark.
	tokenMark
)

// token is one piece of C# code. Comments, white space, and region names leave none.
type token struct {
	kind tokenKind
	text string
	// opening is what stands before the text: the @ of an identifier that is never a keyword, or the quotes of a string
	// with the $ and @ before them, which decide what the text means.
	opening string
}

func (word token) isEscaped() bool {
	return word.opening != ""
}

// scanTokens splits C# source into tokens.
// Why not a full parser: the analysis reads every source that could depend on a change, on every run, and only
// needs to know which names the code uses and where a type begins and ends.
func scanTokens(source string) []token {
	// Why drop carriage returns: git can store other line ends than it writes to disk, and one inside a string
	// would make the same code look changed.
	source = strings.ReplaceAll(strings.TrimPrefix(source, "\ufeff"), "\r\n", "\n")
	scanning := scanner{source: source, atLineStart: true}
	scanning.scanCode(false)
	return scanning.tokens
}

// digestTokens is equal for two token lists only when the code is the same.
func digestTokens(tokens []token) uint64 {
	digest := fnv.New64a()
	for _, digested := range tokens {
		_, _ = digest.Write([]byte{byte(digested.kind)})
		_, _ = digest.Write([]byte(digested.opening))
		_, _ = digest.Write([]byte{0})
		_, _ = digest.Write([]byte(digested.text))
		_, _ = digest.Write([]byte{0})
	}
	return digest.Sum64()
}

type scanner struct {
	source      string
	position    int
	atLineStart bool
	tokens      []token
}

func (s *scanner) emit(kind tokenKind, text string) {
	s.tokens = append(s.tokens, token{kind: kind, text: text})
}

func (s *scanner) startsWith(prefix string) bool {
	return strings.HasPrefix(s.source[s.position:], prefix)
}

// countRun returns how many times mark repeats from the position on.
func (s *scanner) countRun(mark byte) int {
	count := 0
	for s.position+count < len(s.source) && s.source[s.position+count] == mark {
		count++
	}
	return count
}

// scanCode reads code to the end of the source, or, inside an interpolation, to the brace or the format that
// ends it, which it leaves unread.
func (s *scanner) scanCode(inInterpolation bool) {
	depth := 0
	for s.position < len(s.source) {
		mark := s.source[s.position]
		if inInterpolation && depth == 0 && (mark == '}' || s.isFormatStart()) {
			return
		}
		if s.skipBlank() || s.scanLiteral() || s.scanWord() {
			continue
		}
		switch mark {
		case '(', '[', '{':
			depth++
		case ')', ']', '}':
			depth--
		}
		s.scanPunctuation()
	}
}

// isFormatStart reports whether the position is at the colon before the format of an interpolation.
func (s *scanner) isFormatStart() bool {
	return s.source[s.position] == ':' && !s.startsWith("::")
}

// skipBlank skips white space, a comment, or a preprocessor line, and reports whether there was one.
func (s *scanner) skipBlank() bool {
	mark := s.source[s.position]
	switch {
	case mark == '\n':
		s.position++
		s.atLineStart = true
		return true
	case mark == ' ' || mark == '\t' || mark == '\r' || mark == '\f' || mark == '\v':
		s.position++
		return true
	case s.startsWith("//"):
		s.takeLine()
		return true
	case s.startsWith("/*"):
		s.skipPast("*/")
		return true
	case mark == '#' && s.atLineStart:
		s.scanDirective()
		return true
	default:
		s.atLineStart = false
		return false
	}
}

// takeLine returns the rest of the line and moves to its end.
func (s *scanner) takeLine() string {
	rest := s.source[s.position:]
	end := strings.IndexByte(rest, '\n')
	if end < 0 {
		end = len(rest)
	}
	s.position += end
	return rest[:end]
}

func (s *scanner) skipPast(mark string) {
	end := strings.Index(s.source[s.position+len(mark):], mark)
	if end < 0 {
		s.position = len(s.source)
		return
	}
	s.position += len(mark) + end + len(mark)
}

func (s *scanner) scanDirective() {
	line, _, _ := strings.Cut(s.takeLine(), "//")
	text := strings.Join(strings.Fields(strings.TrimPrefix(line, "#")), " ")
	if strings.HasPrefix(text, "region") || strings.HasPrefix(text, "endregion") {
		return
	}
	s.emit(tokenDirective, text)
}

// scanLiteral reads a number, a character, or a string, and reports whether there was one.
func (s *scanner) scanLiteral() bool {
	mark := s.source[s.position]
	switch {
	case mark == '"':
		s.scanString(s.position, 0, false)
		return true
	case mark == '\'':
		s.scanCharacter()
		return true
	case isDigit(mark):
		s.scanNumber()
		return true
	case mark == '$' || mark == '@':
		return s.scanPrefixedString()
	default:
		return false
	}
}

// scanPrefixedString reads a string that $ or @ introduces.
func (s *scanner) scanPrefixedString() bool {
	start := s.position
	verbatim := s.countRun('@') == 1
	if verbatim {
		s.position++
	}
	interpolations := s.countRun('$')
	s.position += interpolations
	if !verbatim && s.countRun('@') == 1 {
		verbatim = true
		s.position++
	}
	if s.position < len(s.source) && s.source[s.position] == '"' {
		s.scanString(start, interpolations, verbatim)
		return true
	}
	s.position = start
	return false
}

// scanString reads a string from its first quote on. start is where the $ and @ before it begin, and interpolations is
// the number of $.
func (s *scanner) scanString(start int, interpolations int, verbatim bool) {
	quotes := s.countRun('"')
	isRaw := !verbatim && quotes >= 3
	if !isRaw {
		quotes = 1
	}
	s.position += quotes
	s.scanStringBody(stringShape{
		opening:    s.source[start:s.position],
		closing:    strings.Repeat(`"`, quotes),
		holeBraces: interpolations,
		isVerbatim: verbatim,
		isRaw:      isRaw,
	})
}

// stringShape says how the content of a string is written.
type stringShape struct {
	opening string
	closing string
	// holeBraces is the number of braces that open an interpolation; 0 when the string has none.
	holeBraces int
	isVerbatim bool
	isRaw      bool
}

// endsWithLine reports whether a line end closes the string, as it does for a broken regular one.
func (shape stringShape) endsWithLine() bool {
	return !shape.isVerbatim && !shape.isRaw
}

func (s *scanner) scanStringBody(shape stringShape) {
	partStart := s.position
	for s.position < len(s.source) {
		mark := s.source[s.position]
		switch {
		case mark == '\n' && shape.endsWithLine():
			s.emitStringPart(shape, s.source[partStart:s.position])
			return
		case mark == '\\' && shape.endsWithLine():
			s.position = min(s.position+2, len(s.source))
		case shape.isVerbatim && s.startsWith(`""`):
			s.position += 2
		case s.startsWith(shape.closing):
			s.emitStringPart(shape, s.source[partStart:s.position])
			s.position += len(shape.closing)
			return
		case mark == '{' && shape.holeBraces > 0:
			if !s.enterHole(shape, partStart) {
				continue
			}
			partStart = s.position
		default:
			s.position++
		}
	}
	s.emitStringPart(shape, s.source[partStart:])
}

// enterHole reads one interpolation, and reports false when the braces are text.
func (s *scanner) enterHole(shape stringShape, partStart int) bool {
	braces := s.countRun('{')
	isText := braces < shape.holeBraces || (!shape.isRaw && braces%2 == 0)
	s.position += braces
	if isText {
		return false
	}
	s.emit(tokenText, s.source[partStart:s.position])
	s.scanCode(true)
	formatStart := s.position
	if end := strings.IndexByte(s.source[s.position:], '}'); end >= 0 {
		s.position += end
	} else {
		s.position = len(s.source)
	}
	s.emit(tokenText, s.source[formatStart:s.position])
	s.position += min(s.countRun('}'), shape.holeBraces)
	return true
}

// emitStringPart adds the text of a string, or the last part of it when the string has interpolations.
func (s *scanner) emitStringPart(shape stringShape, text string) {
	kind := tokenString
	if shape.holeBraces > 0 {
		kind = tokenText
	}
	s.tokens = append(s.tokens, token{kind: kind, text: text, opening: shape.opening})
}

func (s *scanner) scanCharacter() {
	start := s.position
	s.position++
	for s.position < len(s.source) && s.source[s.position] != '\'' && s.source[s.position] != '\n' {
		if s.source[s.position] == '\\' {
			s.position++
		}
		s.position++
	}
	s.position = min(s.position+1, len(s.source))
	s.emit(tokenText, s.source[start:s.position])
}

func (s *scanner) scanNumber() {
	start := s.position
	for s.position < len(s.source) && s.continuesNumber(start) {
		s.position++
	}
	s.emit(tokenText, s.source[start:s.position])
}

func (s *scanner) continuesNumber(start int) bool {
	mark := s.source[s.position]
	switch {
	case mark == '_' || isDigit(mark) || mark >= 'a' && mark <= 'z' || mark >= 'A' && mark <= 'Z':
		return true
	case mark == '.':
		return s.position+1 < len(s.source) && isDigit(s.source[s.position+1])
	case mark == '+' || mark == '-':
		previous := s.source[s.position-1]
		return (previous == 'e' || previous == 'E') && !strings.HasPrefix(strings.ToLower(s.source[start:s.position]), "0x")
	default:
		return false
	}
}

func isDigit(mark byte) bool {
	return mark >= '0' && mark <= '9'
}

// scanWord reads an identifier or a keyword, and reports whether there was one.
func (s *scanner) scanWord() bool {
	start := s.position
	if s.source[start] == '@' {
		s.position++
	}
	wordStart := s.position
	for s.position < len(s.source) {
		letter, size := utf8.DecodeRuneInString(s.source[s.position:])
		isLaterDigit := s.position > wordStart && unicode.IsDigit(letter)
		if letter != '_' && !unicode.IsLetter(letter) && !isLaterDigit {
			break
		}
		s.position += size
	}
	if s.position == wordStart {
		s.position = start
		return false
	}
	s.tokens = append(s.tokens, token{kind: tokenWord, text: s.source[wordStart:s.position], opening: s.source[start:wordStart]})
	return true
}

func (s *scanner) scanPunctuation() {
	if s.startsWith("::") {
		s.emit(tokenMark, "::")
		s.position += 2
		return
	}
	_, size := utf8.DecodeRuneInString(s.source[s.position:])
	s.emit(tokenMark, s.source[s.position:s.position+size])
	s.position += size
}
