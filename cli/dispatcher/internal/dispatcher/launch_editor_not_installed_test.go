package dispatcher

import (
	"bytes"
	"context"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/clicore"
)

// Verifies a launch whose Editor is not installed changes nothing: a running Editor and what an Editor left behind stay,
// Temp is not cleaned, and the requested log is not created.
func TestRunLaunchChangesNothingWhenTheEditorIsNotInstalled(t *testing.T) {
	cases := []struct {
		name    string
		restart bool
		running *clicore.UnityProcess
	}{
		{name: "launch"},
		{name: "restart of a running Editor", restart: true, running: &clicore.UnityProcess{Pid: 333}},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			projectRoot := createVersionedLaunchTestProject(t)
			createStaleUnityLockfile(t, projectRoot)
			logFile := filepath.Join(t.TempDir(), "new directory", "editor.log")
			deps, events := forkedCopyTestDeps(t, testCase.running, 444)
			deps.resolveUnityExecutablePath = noEditorInstalled
			var stdout, stderr bytes.Buffer

			code := runLaunchWithDeps(
				context.Background(),
				launchOptions{projectPath: projectRoot, restart: testCase.restart, logFile: logFile},
				projectRoot,
				&stdout,
				&stderr,
				deps,
			)

			if code != 1 || !strings.Contains(stderr.String(), errorCodeUnityEditorNotInstalled) {
				t.Fatalf("expected %s: code=%d stderr=%s", errorCodeUnityEditorNotInstalled, code, stderr.String())
			}
			if len(*events) != 0 {
				t.Fatalf("nothing may be stopped or started, got %q", *events)
			}
			if _, err := os.Stat(unityLockfilePath(projectRoot)); err != nil {
				t.Fatalf("Temp must stay as it was: %v", err)
			}
			if _, err := os.Stat(filepath.Dir(logFile)); !os.IsNotExist(err) {
				t.Fatalf("the log must not be created for an Editor that cannot start: %v", err)
			}
		})
	}
}
