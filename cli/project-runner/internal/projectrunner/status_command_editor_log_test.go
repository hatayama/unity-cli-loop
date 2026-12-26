package projectrunner

import (
	"context"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// statusDepsWithEditorLog is statusTestDeps for a running Editor whose server refuses connections and
// whose log reads as activity.
func statusDepsWithEditorLog(t *testing.T, projectRoot string, activity unityprocess.EditorLogActivity, found bool) statusCommandDeps {
	deps := statusTestDeps(t)
	deps.isUnityProcessRunning = fakeUnityProcessLookup(t, projectRoot, true, nil)
	deps.readEditorLogActivity = func(string) (unityprocess.EditorLogActivity, bool) { return activity, found }
	return deps
}

// Verifies ServerUnavailable with an Editor log silent past the threshold says Unity waits before it loads
// C#, reports the silence and the last line, and points at that line instead of Safe Mode.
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
}

// Verifies a log that is still being written, or no log at all, keeps the usual ServerUnavailable report.
func TestRunStatusCommandServerUnavailableKeepsTheUsualReportWithoutALogSilence(t *testing.T) {
	for name, testCase := range map[string]struct {
		activity unityprocess.EditorLogActivity
		found    bool
	}{
		"log still growing": {unityprocess.EditorLogActivity{SecondsSinceWrite: 3, LastLine: "Importing"}, true},
		"no log":            {unityprocess.EditorLogActivity{}, false},
	} {
		t.Run(name, func(t *testing.T) {
			projectRoot := writeFakeUnityProject(t)
			deps := statusDepsWithEditorLog(t, projectRoot, testCase.activity, testCase.found)

			run := runStatusForTest(context.Background(), unreachableConnection(projectRoot), nil, deps)

			report := assertStatusReport(t, run, "ServerUnavailable")
			assertStatusFields(t, report, "ConnectionError", "UnityProcessRunning")
		})
	}
}
