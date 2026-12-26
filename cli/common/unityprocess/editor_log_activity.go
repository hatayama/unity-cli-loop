package unityprocess

import (
	"io"
	"math"
	"os"
	"strings"
	"time"
	"unicode/utf8"
)

const (
	// editorLogTailBytes bounds how much of the end of a log is read to find its last line.
	editorLogTailBytes = 8 * 1024
	// editorLogLastLineMaxBytes keeps a reported last line readable when Unity wrote a very long one.
	editorLogLastLineMaxBytes = 300
)

// EditorLogActivity is what the Editor log shows about an Editor that does not answer: how long the log
// has been silent and the last thing written to it.
type EditorLogActivity struct {
	SecondsSinceWrite float64
	LastLine          string
}

// ReadEditorLogActivity reads the log at path as of now, and returns false when there is no log to read or
// the log was last written before the running Editor of projectRoot took its lockfile, since such a log is
// left from an earlier session and its silence says nothing about the running Editor.
// Why it helps: before the package's C# loads, the log is the only sign of what the Editor is doing, and
// a log that stopped growing means the Editor waits on something.
func ReadEditorLogActivity(projectRoot string, path string, now time.Time) (EditorLogActivity, bool) {
	if path == "" {
		return EditorLogActivity{}, false
	}
	file, err := os.Open(path)
	if err != nil {
		return EditorLogActivity{}, false
	}
	defer func() { _ = file.Close() }()
	info, err := file.Stat()
	if err != nil || info.IsDir() {
		return EditorLogActivity{}, false
	}

	if lockfile, lockErr := os.Stat(LockfilePath(projectRoot)); lockErr == nil && info.ModTime().Before(lockfile.ModTime()) {
		return EditorLogActivity{}, false
	}

	silence := math.Max(0, now.Sub(info.ModTime()).Seconds())
	return EditorLogActivity{
		SecondsSinceWrite: math.Floor(silence),
		LastLine:          lastEditorLogLine(file, info.Size()),
	}, true
}

func lastEditorLogLine(file *os.File, size int64) string {
	start := max(0, size-editorLogTailBytes)
	tail := make([]byte, size-start)
	if _, err := file.ReadAt(tail, start); err != nil && err != io.EOF {
		return ""
	}
	lines := strings.Split(string(tail), "\n")
	for index := len(lines) - 1; index >= 0; index-- {
		line := strings.TrimSpace(lines[index])
		if line == "" {
			continue
		}
		return cutAtRuneBoundary(line, editorLogLastLineMaxBytes)
	}
	return ""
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
