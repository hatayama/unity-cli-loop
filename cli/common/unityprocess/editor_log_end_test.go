package unityprocess

import (
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"
	"time"
)

// startedEditorLogHead is what an Editor writes before anything else: its command line, with the access token an Editor
// opened from Unity Hub gets, and the project it opened.
func startedEditorLogHead(projectPath string) []string {
	return []string{
		"[Licensing::Module] Licensing is initialized",
		"",
		"COMMAND LINE ARGUMENTS:",
		"Unity",
		"-projectPath",
		projectPath,
		"-accessToken",
		"<SECRET_VALUE>",
		"Successfully changed project path to: " + projectPath,
		projectPath,
	}
}

func writeLinesForTest(t *testing.T, lineEnding string, lines ...string) string {
	t.Helper()
	path := filepath.Join(t.TempDir(), "Editor.log")
	if err := os.WriteFile(path, []byte(strings.Join(lines, lineEnding)+lineEnding), 0o600); err != nil {
		t.Fatal(err)
	}
	return path
}

// Verifies the end of a log is its last eight lines with text, in their order, without indentation, blank lines or
// Windows line endings, so that a reason above the shutdown lines of the package manager is among them.
func TestReadEditorLogEndReturnsTheLastLinesWithText(t *testing.T) {
	for name, lineEnding := range map[string]string{"LF": "\n", "CRLF": "\r\n"} {
		t.Run(name, func(t *testing.T) {
			path := writeLinesForTest(t, lineEnding, "line 1", "line 2", "line 3", "line 4", "line 5", "line 6",
				"An error occurred while resolving packages:",
				"  Project has invalid dependencies:",
				"    com.example.missing: The file [/packages/missing/package.json] cannot be found",
				"",
				"[Package Manager] Server process was shutdown",
				"")

			lines, ok := ReadEditorLogEnd(path, time.Time{})

			want := []string{
				"line 3", "line 4", "line 5", "line 6",
				"An error occurred while resolving packages:",
				"Project has invalid dependencies:",
				"com.example.missing: The file [/packages/missing/package.json] cannot be found",
				"[Package Manager] Server process was shutdown",
			}
			if !ok || !slices.Equal(lines, want) {
				t.Fatalf("lines = %#v, ok = %v, want %#v", lines, ok, want)
			}
		})
	}
}

// Verifies a log shorter than eight lines comes back whole, and that an empty log, a missing one and a directory are not
// taken for a log.
func TestReadEditorLogEndOfAShortEmptyOrMissingLog(t *testing.T) {
	lines, ok := ReadEditorLogEnd(writeLinesForTest(t, "\n", "only line"), time.Time{})
	if !ok || !slices.Equal(lines, []string{"only line"}) {
		t.Fatalf("short log: lines = %#v, ok = %v", lines, ok)
	}
	empty := writeEditorLogActivityFixture(t, "", time.Now())
	for _, path := range []string{empty, "", filepath.Join(t.TempDir(), "missing.log"), t.TempDir()} {
		if lines, ok := ReadEditorLogEnd(path, time.Time{}); ok || len(lines) != 0 {
			t.Fatalf("%q: lines = %#v, ok = %v", path, lines, ok)
		}
	}
}

// Verifies a log last written before the Editor started is not read, since it is left from an earlier session, while one
// written since is.
func TestReadEditorLogEndIgnoresALogFromAnEarlierSession(t *testing.T) {
	startedAt := time.Date(2026, 12, 28, 12, 0, 0, 0, time.UTC)
	stale := writeEditorLogActivityFixture(t, "old session\n", startedAt.Add(-time.Second))
	if lines, ok := ReadEditorLogEnd(stale, startedAt); ok || len(lines) != 0 {
		t.Fatalf("a log from an earlier session was read: %#v", lines)
	}
	current := writeEditorLogActivityFixture(t, "this session\n", startedAt.Add(time.Second))
	if lines, ok := ReadEditorLogEnd(current, startedAt); !ok || !slices.Equal(lines, []string{"this session"}) {
		t.Fatalf("lines = %#v, ok = %v", lines, ok)
	}
}

// Verifies very long lines are cut to a readable length, and that a line whose beginning is outside the part of the
// log that is read is left out instead of being shown from its middle.
func TestReadEditorLogEndOfLongLines(t *testing.T) {
	path := writeLinesForTest(t, "\n",
		"cut "+strings.Repeat("x", editorLogTailBytes), "long "+strings.Repeat("y", 2000), "last")

	lines, ok := ReadEditorLogEnd(path, time.Time{})

	if !ok || len(lines) != 2 || !strings.HasPrefix(lines[0], "long y") || len(lines[0]) != editorLogLastLineMaxBytes || lines[1] != "last" {
		t.Fatalf("lines = %#v, ok = %v", lines, ok)
	}
}

// Verifies nothing of the Editor's command line is ever shown, whose access token must not end up in an answer, wherever
// the log ends and wherever in it the command line stands. The same holds for the last line of a silent log, which then
// counts as unknown.
func TestEditorLogLinesNeverShowTheCommandLine(t *testing.T) {
	head := startedEditorLogHead("/projects/sample")
	untilToken := head[:slices.Index(head, "<SECRET_VALUE>")+1]
	shutdown := "[Package Manager] Server process was shutdown"
	opened := []string{"Successfully changed project path to: /projects/sample", "/projects/sample", shutdown}
	longLog := []string{"first line", strings.Repeat("x", 2*editorLogHeadBytes), "last line"}
	misleading := slices.Insert(slices.Clone(head), 3, "-title=Successfully changed project path to: nowhere")
	for _, testCase := range []struct {
		name string
		log  []string
		want []string
	}{
		{name: "ends right after it", log: append(slices.Clone(head), shutdown), want: opened},
		{name: "ends with the token", log: untilToken},
		{name: "ends with the token, far into the log", log: slices.Concat(longLog, untilToken)},
		{name: "ends right after it, far into the log", log: slices.Concat(longLog, head, []string{shutdown}), want: opened},
		{name: "ends with the token of a second one", log: slices.Concat(head, longLog, untilToken)},
		{name: "has an argument like the line after it", log: append(misleading, shutdown), want: opened},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			path := writeLinesForTest(t, "\r\n", testCase.log...)

			if lines, ok := ReadEditorLogEnd(path, time.Time{}); !ok || !slices.Equal(lines, testCase.want) {
				t.Fatalf("lines = %#v, ok = %v, want %#v", lines, ok, testCase.want)
			}
			wantLast := ""
			if len(testCase.want) > 0 {
				wantLast = shutdown
			}
			if activity, ok := ReadEditorLogActivity(t.TempDir(), path, time.Now()); ok != (wantLast != "") || activity.LastLine != wantLast {
				t.Fatalf("LastLine = %q, ok = %v, want %q", activity.LastLine, ok, wantLast)
			}
		})
	}
}

// Verifies a log that grew after its size was taken is read only up to that size, wherever in the Editor's start that
// was: no size shows the access token or fails.
func TestLastEditorLogLinesOfALogThatGrows(t *testing.T) {
	path := writeLinesForTest(t, "\n", append(startedEditorLogHead("/projects/sample"), "Loading GUID <-> Path mappings...")...)
	file, err := os.Open(path)
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _ = file.Close() }()
	info, err := file.Stat()
	if err != nil {
		t.Fatal(err)
	}
	for size := int64(0); size <= info.Size(); size++ {
		for _, line := range lastEditorLogLines(file, size, editorLogEndLines) {
			if strings.Contains(line, "-accessToken") || strings.Contains(line, "SECRET") {
				t.Fatalf("size %d shows %q", size, line)
			}
		}
	}
}
