package unityprocess

import (
	"errors"
	"io"
	"os"
	"strings"
	"time"
	"unicode/utf8"
)

const (
	// editorLogTailBytes bounds how much of the end of a log is read to find its last lines. It is far more than those
	// lines need, so that a command line that reaches into them is there from its beginning.
	editorLogTailBytes = 64 * 1024
	// editorLogLastLineMaxBytes keeps a reported line readable when Unity wrote a very long one.
	editorLogLastLineMaxBytes = 300
	// editorLogEndLines is how many lines tell how a log ends. Unity writes the reason it gives up as a few lines and
	// only shutdown messages after them.
	editorLogEndLines = 8
	// editorLogCommandLineMarker starts the part of a log that lists the Editor's command line arguments.
	editorLogCommandLineMarker = "COMMAND LINE ARGUMENTS:"
)

// ReadEditorLogEnd returns the last lines with text of the log at path, in their order. ok is false when there is no log
// with text, or when it was last written before startedAt, the start of the Editor whose log it should be: that log is
// left from an earlier session and says nothing about this one. ok is true without lines when none may be printed.
func ReadEditorLogEnd(path string, startedAt time.Time) (lines []string, ok bool) {
	if path == "" {
		return nil, false
	}
	file, err := os.Open(path)
	if err != nil {
		return nil, false
	}
	defer func() { _ = file.Close() }()
	info, err := file.Stat()
	if err != nil || info.IsDir() || info.Size() == 0 || info.ModTime().Before(startedAt) {
		return nil, false
	}
	return lastEditorLogLines(file, info.Size(), editorLogEndLines), true
}

// lastEditorLogLines returns up to count lines with text from the end of the log, which had the given size, in their
// order.
func lastEditorLogLines(file io.ReaderAt, size int64, count int) []string {
	tailStart := max(0, size-editorLogTailBytes)
	tail := make([]byte, size-tailStart)
	readBytes, err := file.ReadAt(tail, tailStart)
	if err != nil && !errors.Is(err, io.EOF) {
		return nil
	}
	text, isWhole := printableEditorLogText(string(tail[:readBytes]))
	// Why the first line is left out when it was cut: it would read as a line that Unity never wrote. Only a line that
	// is all there is stays.
	if lineEnd := strings.IndexByte(text, '\n'); isWhole && tailStart > 0 && lineEnd >= 0 && strings.TrimSpace(text[lineEnd:]) != "" {
		text = text[lineEnd:]
	}
	lines := []string{}
	for _, line := range strings.Split(text, "\n") {
		// Why TrimSpace: a log written on Windows ends its lines with "\r\n".
		if trimmed := strings.TrimSpace(line); trimmed != "" {
			lines = append(lines, cutAtRuneBoundary(trimmed, editorLogLastLineMaxBytes))
		}
	}
	return lines[max(0, len(lines)-count):]
}

// printableEditorLogText returns the part of tail, the end of a log, that uloop may print: what follows the Editor's
// command line, which Unity ends with the project it opened. isWhole is true when there is no command line in tail.
// Why never the command line: an Editor opened from Unity Hub gets an access token there, and what uloop prints ends up
// in transcripts and issues.
func printableEditorLogText(tail string) (text string, isWhole bool) {
	commandLine := strings.LastIndex(tail, editorLogCommandLineMarker)
	if commandLine < 0 {
		return tail, true
	}
	// Why the last one: an argument can hold the same words.
	projectPath := strings.LastIndex(tail[commandLine:], editorLogProjectPathMarker)
	if projectPath < 0 {
		return "", false
	}
	return tail[commandLine+projectPath:], false
}

// cutAtRuneBoundary shortens line to at most maxBytes without splitting a multi-byte character.
func cutAtRuneBoundary(line string, maxBytes int) string {
	if len(line) <= maxBytes {
		return line
	}
	cut := maxBytes
	for cut > 0 && !utf8.RuneStart(line[cut]) {
		cut--
	}
	return line[:cut]
}
