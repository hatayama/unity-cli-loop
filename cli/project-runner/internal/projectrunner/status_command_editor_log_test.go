package projectrunner

import (
	"context"
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// statusDepsWithEditorLog is statusTestDeps for a running Editor whose server refuses connections and
// whose log reads as activity.
func statusDepsWithEditorLog(t *testing.T, projectRoot string, activity unityprocess.EditorLogActivity, found bool) statusCommandDeps {
	deps := statusTestDeps(t)
	deps.findUnityProcess = fakeUnityProcessLookup(t, projectRoot, true, nil)
	deps.readEditorLogActivity = func(string, unityprocess.UnityProcess) (unityprocess.EditorLogActivity, bool) {
		return activity, found
	}
	return deps
}

// Verifies ServerUnavailable with an Editor log silent past the threshold says Unity waits before it loads
// C#, reports the silence and the last line, points at that line instead of Safe Mode, and names the
// Editor's process ID in the sample action.
func TestRunStatusCommandServerUnavailableReportsASilentEditorLog(t *testing.T) {
	projectRoot := writeFakeUnityProject(t)
	deps := statusDepsWithEditorLog(t, projectRoot,
		unityprocess.EditorLogActivity{SecondsSinceWrite: 272, LastLine: "[Package Manager] Resolving packages"}, true)

	run := runStatusForTest(context.Background(), unreachableConnection(projectRoot), nil, deps)

	report := assertStatusReport(t, run, "ServerUnavailable")
	assertStatusValue(t, report, "EditorLogSilentSeconds", 272.0)
	assertStatusValue(t, report, "EditorLogLastLine", "[Package Manager] Resolving packages")
	if message, _ := report["Message"].(string); !strings.Contains(message, "has not written to its Editor log for 272s") {
		t.Fatalf("Message = %q", message)
	}
	if !strings.Contains(run.stdout, "EditorLogLastLine") || strings.Contains(run.stdout, "Safe Mode window") {
		t.Fatalf("next actions should point at the log line, not Safe Mode:\n%s", run.stdout)
	}
	if !strings.Contains(run.stdout, "sample "+strconv.Itoa(fakeUnityProcessID)+" 5") {
		t.Fatalf("the sample action should name the process ID:\n%s", run.stdout)
	}
}

// Verifies a log that is still being written keeps the usual ServerUnavailable report.
func TestRunStatusCommandServerUnavailableKeepsTheUsualReportWhileTheLogGrows(t *testing.T) {
	projectRoot := writeFakeUnityProject(t)
	deps := statusDepsWithEditorLog(t, projectRoot, unityprocess.EditorLogActivity{SecondsSinceWrite: 3, LastLine: "Importing"}, true)

	run := runStatusForTest(context.Background(), unreachableConnection(projectRoot), nil, deps)

	report := assertStatusReport(t, run, "ServerUnavailable")
	assertStatusFields(t, report, "ConnectionError", "UnityProcessRunning")
	if message, _ := report["Message"].(string); strings.Contains(message, "could not find this Editor's log") {
		t.Fatalf("Message = %q", message)
	}
}

// Verifies that when the Editor's log cannot be found, ServerUnavailable says uloop cannot tell whether
// Unity is stuck, instead of leaving the usual candidates as if they were checked, and still offers the
// sample action with the process ID.
func TestRunStatusCommandServerUnavailableSaysWhenTheLogIsNotFound(t *testing.T) {
	projectRoot := writeFakeUnityProject(t)
	deps := statusDepsWithEditorLog(t, projectRoot, unityprocess.EditorLogActivity{}, false)

	run := runStatusForTest(context.Background(), unreachableConnection(projectRoot), nil, deps)

	report := assertStatusReport(t, run, "ServerUnavailable")
	assertStatusFields(t, report, "ConnectionError", "UnityProcessRunning")
	if message, _ := report["Message"].(string); !strings.Contains(message, "could not find this Editor's log") {
		t.Fatalf("Message = %q", message)
	}
	if !strings.Contains(run.stdout, "sample "+strconv.Itoa(fakeUnityProcessID)+" 5") {
		t.Fatalf("the sample action should be offered when the log is not found:\n%s", run.stdout)
	}
}

// Verifies the running Editor's -logFile is the log read, even when the default log is missing.
func TestReadRunningEditorLogActivityReadsTheLogFileTheEditorNames(t *testing.T) {
	projectRoot := t.TempDir()
	logPath := filepath.Join(t.TempDir(), "editor.log")
	if err := os.WriteFile(logPath, []byte("Done registering packages\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	written := time.Now().Add(-2 * time.Minute)
	if err := os.Chtimes(logPath, written, written); err != nil {
		t.Fatal(err)
	}

	activity, ok := readRunningEditorLogActivity(projectRoot, unityprocess.UnityProcess{Pid: 1, LogFile: logPath})

	if !ok || activity.LastLine != "Done registering packages" || activity.SecondsSinceWrite < 119 {
		t.Fatalf("activity = %#v, ok = %v", activity, ok)
	}
}
