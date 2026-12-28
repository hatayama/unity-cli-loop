package dispatcher

import (
	"bytes"
	"context"
	"errors"
	"fmt"
	"os"
	"slices"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
)

// forkedCopyTestDeps returns launch dependencies for a project with the given Editor, nil for none, and the given
// forked copies. The returned slice records in order what launch did about them and when it went on to start an Editor.
func forkedCopyTestDeps(t *testing.T, editor *clicore.UnityProcess, copyPids ...int) (launchDeps, *[]string) {
	t.Helper()
	events := []string{}
	record := func(format string, values ...any) { events = append(events, fmt.Sprintf(format, values...)) }
	deps := isolatedLaunchTestDeps(t)
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) { return editor, nil }
	deps.findRunningUnityProcessDefinitively = deps.findRunningUnityProcess
	deps.requestUnityQuit = func(context.Context, string) bool {
		record("ask to quit")
		return true
	}
	deps.findForkedEditorCopies = func(context.Context, string) ([]int, error) {
		record("look for copies")
		return copyPids, nil
	}
	deps.killUnityProcess = func(pid int) error {
		record("kill %d", pid)
		return nil
	}
	deps.waitForUnityProcessExit = func(_ context.Context, _ string, pid int, _ time.Duration, _ time.Duration) error {
		record("wait for %d", pid)
		return nil
	}
	// Launch waits for the lockfile right after it started an Editor.
	deps.waitForUnityStartupMarker = func(context.Context, string, time.Duration, time.Duration) error {
		record("start an Editor")
		return nil
	}
	return deps, &events
}

// Verifies every launch that finds or leaves no Editor running stops the copies an Editor left behind, after the Editor
// itself and before a new one starts, and that a launch which reuses the running Editor leaves its copies alone.
func TestRunLaunchStopsForkedCopiesOnlyWithoutAnEditor(t *testing.T) {
	editor := &clicore.UnityProcess{Pid: 333}
	cases := []struct {
		name    string
		options launchOptions
		editor  *clicore.UnityProcess
		want    []string
	}{
		{
			"quit",
			launchOptions{quit: true},
			editor,
			[]string{"ask to quit", "wait for 333", "look for copies", "kill 444", "wait for 444"},
		},
		{
			"quit without an Editor",
			launchOptions{quit: true},
			nil,
			[]string{"look for copies", "kill 444", "wait for 444"},
		},
		{
			"restart",
			launchOptions{restart: true},
			editor,
			[]string{"ask to quit", "wait for 333", "look for copies", "kill 444", "wait for 444", "start an Editor"},
		},
		{
			"launch without an Editor",
			launchOptions{},
			nil,
			[]string{"look for copies", "kill 444", "wait for 444", "start an Editor"},
		},
		{"launch with an Editor", launchOptions{}, editor, []string{}},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			projectRoot := createVersionedLaunchTestProject(t)
			deps, events := forkedCopyTestDeps(t, testCase.editor, 444)
			options := testCase.options
			options.projectPath = projectRoot
			var stdout, stderr bytes.Buffer

			code := runLaunchWithDeps(context.Background(), options, projectRoot, &stdout, &stderr, deps)

			if code != 0 {
				t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
			}
			if !slices.Equal(*events, testCase.want) {
				t.Fatalf("events = %q, want %q", *events, testCase.want)
			}
		})
	}
}

// Verifies --quit still reports the Editor and how it stopped, not the copy that was cleaned up after it.
func TestRunLaunchQuitReportsTheEditorAndNotItsCopy(t *testing.T) {
	projectRoot := createLaunchTestProject(t)
	deps, _ := forkedCopyTestDeps(t, &clicore.UnityProcess{Pid: 333}, 444)
	var stdout, stderr bytes.Buffer

	code := runLaunchWithDeps(context.Background(), launchOptions{projectPath: projectRoot, quit: true}, projectRoot, &stdout, &stderr, deps)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if response.PreviousProcessId == nil || *response.PreviousProcessId != 333 || response.StopMethod != string(launchStopMethodQuit) {
		t.Fatalf("response = %#v, want pid 333 stopped with %q", response, launchStopMethodQuit)
	}
}

// Verifies launch starts no Editor when a leftover copy could not be stopped, since that copy still holds the project.
func TestRunLaunchReportsACopyThatCannotBeStopped(t *testing.T) {
	projectRoot := createVersionedLaunchTestProject(t)
	deps, events := forkedCopyTestDeps(t, nil, 444)
	deps.killUnityProcess = func(int) error { return errors.New("kill denied") }
	var stdout, stderr bytes.Buffer

	code := runLaunchWithDeps(context.Background(), launchOptions{projectPath: projectRoot}, projectRoot, &stdout, &stderr, deps)

	if code != 1 {
		t.Fatalf("exit code = %d, want 1: stdout=%s", code, stdout.String())
	}
	if slices.Contains(*events, "start an Editor") {
		t.Fatalf("events = %q, want no Editor started", *events)
	}
}

// Verifies which failures stopping the copies reports: a copy that is already gone is not one, while a lookup, a kill or
// an exit wait that fails is.
func TestStopForkedEditorCopiesReportsFailures(t *testing.T) {
	failure := errors.New("failed")
	cases := []struct {
		name   string
		change func(*launchDeps)
		want   error
	}{
		{"already gone", func(deps *launchDeps) { deps.killUnityProcess = func(int) error { return os.ErrProcessDone } }, nil},
		{"kill fails", func(deps *launchDeps) { deps.killUnityProcess = func(int) error { return failure } }, failure},
		{"lookup fails", func(deps *launchDeps) {
			deps.findForkedEditorCopies = func(context.Context, string) ([]int, error) { return nil, failure }
		}, failure},
		{"does not exit", func(deps *launchDeps) {
			deps.waitForUnityProcessExit = func(context.Context, string, int, time.Duration, time.Duration) error { return failure }
		}, failure},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			deps, _ := forkedCopyTestDeps(t, nil, 444)
			testCase.change(&deps)

			err := stopForkedEditorCopies(context.Background(), "/projects/sample", deps)

			if !errors.Is(err, testCase.want) {
				t.Fatalf("err = %v, want %v", err, testCase.want)
			}
		})
	}
}
