package unityprocess

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"
	"unicode/utf8"
)

func writeEditorLogActivityFixture(t *testing.T, content string, modified time.Time) string {
	t.Helper()
	path := filepath.Join(t.TempDir(), "Editor.log")
	if err := os.WriteFile(path, []byte(content), 0o600); err != nil {
		t.Fatal(err)
	}
	if err := os.Chtimes(path, modified, modified); err != nil {
		t.Fatal(err)
	}
	return path
}

// Verifies the activity reports the seconds since the log was last written and its last non-empty line,
// skipping trailing blank lines and a Windows line ending.
func TestReadEditorLogActivityReportsSilenceAndLastLine(t *testing.T) {
	now := time.Date(2026, 12, 26, 12, 0, 0, 0, time.UTC)
	path := writeEditorLogActivityFixture(t, "first line\r\n[Package Manager] Resolving packages\r\n\r\n\n", now.Add(-95*time.Second))

	activity, ok := ReadEditorLogActivity(t.TempDir(), path, now)

	if !ok {
		t.Fatal("an existing log was not read")
	}
	if activity.SecondsSinceWrite != 95 {
		t.Fatalf("SecondsSinceWrite = %v, want 95", activity.SecondsSinceWrite)
	}
	if activity.LastLine != "[Package Manager] Resolving packages" {
		t.Fatalf("LastLine = %q", activity.LastLine)
	}
}

// Verifies only the tail of a long log is read and a very long last line is cut to a readable length.
func TestReadEditorLogActivityCutsALongLastLine(t *testing.T) {
	now := time.Now()
	content := strings.Repeat("filler line\n", 20000) + strings.Repeat("x", 2000) + "\n"
	path := writeEditorLogActivityFixture(t, content, now)

	activity, ok := ReadEditorLogActivity(t.TempDir(), path, now)

	if !ok || len(activity.LastLine) != editorLogLastLineMaxBytes || !strings.HasPrefix(activity.LastLine, "xxx") {
		t.Fatalf("activity = %#v, ok = %v", activity, ok)
	}
}

// Verifies a missing log and an empty path report nothing instead of a zero silence.
func TestReadEditorLogActivityWithoutALogReportsNothing(t *testing.T) {
	if _, ok := ReadEditorLogActivity(t.TempDir(), filepath.Join(t.TempDir(), "missing.log"), time.Now()); ok {
		t.Fatal("a missing log was reported")
	}
	if _, ok := ReadEditorLogActivity(t.TempDir(), "", time.Now()); ok {
		t.Fatal("an empty path was reported")
	}
}

// Verifies a log written after now (clock skew) reports zero seconds rather than a negative silence.
func TestReadEditorLogActivityClampsAFutureWrite(t *testing.T) {
	now := time.Now()
	path := writeEditorLogActivityFixture(t, "line\n", now.Add(10*time.Second))

	activity, ok := ReadEditorLogActivity(t.TempDir(), path, now)

	if !ok || activity.SecondsSinceWrite != 0 {
		t.Fatalf("activity = %#v, ok = %v", activity, ok)
	}
}

// Verifies cutting a long last line never splits a multi-byte character.
func TestReadEditorLogActivityKeepsMultiByteCharactersWhole(t *testing.T) {
	now := time.Now()
	path := writeEditorLogActivityFixture(t, "x"+strings.Repeat("あ", 200)+"\n", now)

	activity, ok := ReadEditorLogActivity(t.TempDir(), path, now)

	if !ok || !utf8.ValidString(activity.LastLine) || len(activity.LastLine) > editorLogLastLineMaxBytes {
		t.Fatalf("activity = %#v, ok = %v", activity, ok)
	}
}

// Verifies a log last written before the Editor took the project's lockfile is ignored as left from an
// earlier session, while a log written after it is read.
func TestReadEditorLogActivityIgnoresALogFromAnEarlierSession(t *testing.T) {
	now := time.Now()
	projectRoot := t.TempDir()
	if err := os.MkdirAll(filepath.Join(projectRoot, TempDirectoryName), 0o700); err != nil {
		t.Fatal(err)
	}
	lockfile := LockfilePath(projectRoot)
	if err := os.WriteFile(lockfile, nil, 0o600); err != nil {
		t.Fatal(err)
	}
	sessionStart := now.Add(-10 * time.Minute)
	if err := os.Chtimes(lockfile, sessionStart, sessionStart); err != nil {
		t.Fatal(err)
	}

	stale := writeEditorLogActivityFixture(t, "old session\n", sessionStart.Add(-time.Hour))
	if _, ok := ReadEditorLogActivity(projectRoot, stale, now); ok {
		t.Fatal("a log from an earlier session was read")
	}
	current := writeEditorLogActivityFixture(t, "this session\n", sessionStart.Add(time.Minute))
	if activity, ok := ReadEditorLogActivity(projectRoot, current, now); !ok || activity.LastLine != "this session" {
		t.Fatalf("activity = %#v, ok = %v", activity, ok)
	}
}
