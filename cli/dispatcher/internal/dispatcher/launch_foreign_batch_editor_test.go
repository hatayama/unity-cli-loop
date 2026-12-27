package dispatcher

import (
	"bytes"
	"context"
	"encoding/json"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// Verifies every form of launch refuses a project that a batch Unity of another tool has open: it names the process,
// stops and starts nothing, and leaves Temp, the lockfile and the recovery folder in place, even while the project's
// server answers.
func TestRunLaunchRefusesABatchEditorAnotherToolStarted(t *testing.T) {
	cases := []struct {
		name    string
		options launchOptions
	}{
		{"plain", launchOptions{}},
		{"batch", launchOptions{batch: true}},
		{"restart", launchOptions{restart: true}},
		{"quit", launchOptions{quit: true}},
		{"delete recovery", launchOptions{deleteRecovery: true}},
		{"restart and delete recovery", launchOptions{restart: true, deleteRecovery: true}},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			projectRoot := createVersionedLaunchTestProject(t)
			createStaleUnityLockfile(t, projectRoot)
			recoveryPath := filepath.Join(projectRoot, recoveryDirectoryPath)
			if err := os.MkdirAll(recoveryPath, 0o755); err != nil {
				t.Fatal(err)
			}
			deps, events := forkedCopyTestDeps(t, nil, 444)
			deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
				return nil, unityprocess.ForeignBatchEditorError{Pid: 4321}
			}
			deps.findRunningUnityProcessDefinitively = deps.findRunningUnityProcess
			deps.probeProjectIpcFallback = func(context.Context, string) error { return nil }
			options := testCase.options
			options.projectPath = projectRoot
			var stdout, stderr bytes.Buffer

			code := runLaunchWithDeps(context.Background(), options, projectRoot, &stdout, &stderr, deps)

			if code != 1 || stdout.Len() != 0 {
				t.Fatalf("exit code = %d, stdout = %s; want 1 and no answer", code, stdout.String())
			}
			var envelope struct{ Error clierrors.CLIError }
			if err := json.Unmarshal(stderr.Bytes(), &envelope); err != nil {
				t.Fatalf("stderr is no error envelope: %v\n%s", err, stderr.String())
			}
			if envelope.Error.ErrorCode != errorCodeUnityProjectAlreadyOpen {
				t.Errorf("ErrorCode = %q, want %q", envelope.Error.ErrorCode, errorCodeUnityProjectAlreadyOpen)
			}
			if !strings.Contains(envelope.Error.Message, "PID 4321") || !strings.Contains(envelope.Error.Message, "batch mode") {
				t.Errorf("Message = %q", envelope.Error.Message)
			}
			actions := strings.Join(envelope.Error.NextActions, "\n")
			if !strings.Contains(actions, "uloop status") || !strings.Contains(actions, "unity close <project path>") {
				t.Errorf("NextActions = %q", actions)
			}
			if len(*events) != 0 {
				t.Errorf("launch went on to %q", *events)
			}
			for _, path := range []string{unityLockfilePath(projectRoot), recoveryPath} {
				if _, err := os.Stat(path); err != nil {
					t.Errorf("launch deleted %s: %v", path, err)
				}
			}
		})
	}
}
