package unityprocess

import (
	"math"
	"os"
	"time"
)

// EditorLogActivity is what the Editor log shows about an Editor that does not answer: how long the log
// has been silent and the last thing written to it.
type EditorLogActivity struct {
	SecondsSinceWrite float64
	LastLine          string
}

// ReadEditorLogActivity reads the log at path as of now, and returns false when there is no log to read, when
// no line of it may be shown, or when it was last written before the running Editor of projectRoot took its
// lockfile, since such a log is left from an earlier session and its silence says nothing about the running Editor.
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

	if startedAt, ok := SessionStartedAt(projectRoot); ok && info.ModTime().Before(startedAt) {
		return EditorLogActivity{}, false
	}

	lines := lastEditorLogLines(file, info.Size(), 1)
	if len(lines) == 0 {
		return EditorLogActivity{}, false
	}
	silence := math.Max(0, now.Sub(info.ModTime()).Seconds())
	return EditorLogActivity{SecondsSinceWrite: math.Floor(silence), LastLine: lines[0]}, true
}
