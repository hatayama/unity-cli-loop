package unityprocess

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"
)

// loggedEditorForTest is a log an Editor left: the project it names, empty when it ended before it named one, when it was
// last written, and when that Editor opened its project, zero when it has ended.
type loggedEditorForTest struct {
	project string
	written time.Time
	opened  time.Time
}

func (log *loggedEditorForTest) write(t *testing.T, path string) {
	t.Helper()
	if log == nil {
		return
	}
	lines := []string{"[Licensing::Module] Licensing is initialized"}
	if log.project != "" {
		lines = startedEditorLogHead(log.project)
	}
	writeFileForTest(t, path, strings.Join(lines, "\r\n"), log.written)
	if !log.opened.IsZero() {
		writeFileForTest(t, LockfilePath(log.project), "", log.opened)
	}
}

func writeFileForTest(t *testing.T, path string, content string, written time.Time) {
	t.Helper()
	if err := os.MkdirAll(filepath.Dir(path), 0o700); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(path, []byte(content), 0o600); err != nil {
		t.Fatal(err)
	}
	if err := os.Chtimes(path, written, written); err != nil {
		t.Fatal(err)
	}
}

// Verifies which log is taken for the Editor started for the project at a given time. Every start renames Editor.log to
// Editor-prev.log, an Editor can end before its log names its project, an earlier session of the same project leaves logs
// that name it too, and newer Unity versions go on in a log inside the project, so a log counts only when nothing else
// can explain it.
func TestStartedEditorLogPath(t *testing.T) {
	const none, inProject = "", "log in the project"
	projectRoot := t.TempDir()
	startedAt := time.Date(2026, 12, 28, 12, 0, 0, 0, time.UTC)
	before := startedAt.Add(-time.Minute)
	after := startedAt.Add(3 * time.Second)
	ours := func(written time.Time) *loggedEditorForTest {
		return &loggedEditorForTest{project: projectRoot, written: written}
	}
	slashed := func(written time.Time) *loggedEditorForTest {
		return &loggedEditorForTest{project: filepath.ToSlash(projectRoot), written: written}
	}
	others := func(written time.Time) *loggedEditorForTest {
		return &loggedEditorForTest{project: t.TempDir(), written: written}
	}
	othersOpened := func(opened time.Time) *loggedEditorForTest {
		return &loggedEditorForTest{project: t.TempDir(), written: after, opened: opened}
	}
	unnamed := func(written time.Time) *loggedEditorForTest { return &loggedEditorForTest{written: written} }
	for _, testCase := range []struct {
		name     string
		current  *loggedEditorForTest
		previous *loggedEditorForTest
		project  *loggedEditorForTest
		want     string
	}{
		{name: "names the project", current: ours(after), previous: others(after), want: "Editor.log"},
		{name: "names the project with forward slashes, as on Windows", current: slashed(after), previous: others(after), want: "Editor.log"},
		{name: "another Editor started since", current: others(after), previous: ours(after), want: "Editor-prev.log"},
		{name: "both name the project", current: ours(after), previous: ours(after), want: "Editor.log"},
		{name: "ended before it named its project, next to an Editor that ran before", current: unnamed(after), previous: othersOpened(before), want: "Editor.log"},
		{name: "two other Editors started since, the last one unnamed", current: unnamed(after), previous: othersOpened(after), want: none},
		{name: "another Editor logged since and ended, the last one unnamed", current: unnamed(after), previous: others(after), want: none},
		{name: "ended before it named its project, after an earlier session", current: unnamed(after), previous: ours(before), want: "Editor.log"},
		{name: "first log on this computer", current: unnamed(after), want: "Editor.log"},
		{name: "goes on inside the project", current: ours(after), previous: others(after), project: ours(after), want: inProject},
		{name: "goes on inside the project, other Editors started since", current: others(after), previous: others(after), project: ours(after), want: inProject},
		{name: "an earlier session went on inside the project", current: ours(after), project: ours(before), want: "Editor.log"},
		{name: "log of an earlier session only", current: ours(before), previous: others(before), project: ours(before), want: none},
		{name: "log of an earlier session, moved by another project's Editor", current: others(after), previous: ours(before), want: none},
		{name: "other projects only", current: others(after), previous: others(after), want: none},
		{name: "two logs without a project", current: unnamed(after), previous: unnamed(after), want: none},
		{name: "a log without a project after one that names it", current: unnamed(after), previous: ours(after), want: none},
		{name: "another Editor started since, unnamed before", current: others(after), previous: unnamed(after), want: none},
		{name: "no log", want: none},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			directory := t.TempDir()
			projectLog := filepath.Join(projectRoot, "Logs", "Editor.log")
			if err := os.RemoveAll(filepath.Dir(projectLog)); err != nil {
				t.Fatal(err)
			}
			testCase.current.write(t, filepath.Join(directory, "Editor.log"))
			testCase.previous.write(t, filepath.Join(directory, "Editor-prev.log"))
			testCase.project.write(t, projectLog)
			want := testCase.want
			switch want {
			case none:
			case inProject:
				want = projectLog
			default:
				want = filepath.Join(directory, want)
			}

			if got := startedEditorLogPath(filepath.Join(directory, "Editor.log"), projectRoot, startedAt); got != want {
				t.Fatalf("startedEditorLogPath() = %q, want %q", got, want)
			}
		})
	}
	if got := startedEditorLogPath("", projectRoot, startedAt); got != none {
		t.Fatalf("without a default location: %q", got)
	}
}

// Verifies the log of the Editor that took the project's lockfile is the one inside the project when that Editor writes
// there, and the shared one when the log inside the project is left from an earlier session, as after a change back to an
// older Unity version.
func TestEditorLogPathForAnEditorThatLogsInsideTheProject(t *testing.T) {
	home := t.TempDir()
	t.Setenv("HOME", home)
	t.Setenv("LOCALAPPDATA", home)
	sharedLog := DefaultEditorLogPath()
	if sharedLog == "" {
		t.Skip("this platform has no known Editor log location")
	}
	projectRoot := t.TempDir()
	projectLog := filepath.Join(projectRoot, "Logs", "Editor.log")
	lockedAt := time.Date(2026, 12, 28, 12, 0, 0, 0, time.UTC)
	writeFileForTest(t, LockfilePath(projectRoot), "", lockedAt)
	log := loggedEditorForTest{project: projectRoot, written: lockedAt.Add(time.Millisecond)}
	log.write(t, sharedLog)
	log.write(t, projectLog)

	if got := EditorLogPathFor(projectRoot); got != projectLog {
		t.Fatalf("EditorLogPathFor() = %q, want %q", got, projectLog)
	}

	earlier := lockedAt.Add(-time.Hour)
	if err := os.Chtimes(projectLog, earlier, earlier); err != nil {
		t.Fatal(err)
	}
	if got := EditorLogPathFor(projectRoot); got != sharedLog {
		t.Fatalf("EditorLogPathFor() = %q, want %q", got, sharedLog)
	}
}
