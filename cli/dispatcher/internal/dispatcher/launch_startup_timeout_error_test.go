package dispatcher

import (
	"context"
	"errors"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
)

func TestLaunchTimeoutErrorMessages(t *testing.T) {
	// Verifies the startup timeout includes its cause only when one exists, and the exit timeout names the pid and duration.
	if message := (launchStartupTimeoutError{}).Error(); message != "Unity startup did not finish before the launch timeout" {
		t.Fatalf("unexpected message without cause: %s", message)
	}
	withCause := launchStartupTimeoutError{cause: errors.New("tools not ready")}
	if message := withCause.Error(); message != "Unity startup did not finish before the launch timeout: tools not ready" {
		t.Fatalf("unexpected message with cause: %s", message)
	}
	exitTimeout := launchProcessExitTimeoutError{pid: 42, timeout: 3 * time.Second}
	if message := exitTimeout.Error(); message != "Unity process 42 did not exit within 3s" {
		t.Fatalf("unexpected exit timeout message: %s", message)
	}
}

// Verifies the startup timeout advice tells a batch Editor's caller to read the Editor log, since there is no
// window to focus, and keeps the focus advice for a GUI Editor.
func TestLaunchStartupTimeoutAdviceMatchesEditorMode(t *testing.T) {
	for _, testCase := range []struct {
		name           string
		batch          bool
		expectedAction string
	}{
		{name: "Gui_FocusesEditor", batch: false, expectedAction: "If Unity appears stuck, focus the Editor and check the Console or Editor log."},
		{name: "Batch_ChecksEditorLog", batch: true, expectedAction: "If Unity appears stuck, check the Editor log; a batch Editor has no window to look at."},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			err := launchStartupTimeoutError{projectRoot: "/project", batch: testCase.batch}

			cliError := err.ToCLIError(clierrors.ErrorContext{Command: clicore.LaunchCommandName})

			if len(cliError.NextActions) != 3 || cliError.NextActions[2] != testCase.expectedAction {
				t.Fatalf("NextActions = %#v, want third action %q", cliError.NextActions, testCase.expectedAction)
			}
		})
	}
}

// Verifies the readiness wait carries the batch flag into the startup timeout it returns, so the advice can
// match the Editor that launch waited for.
func TestWaitForLaunchReadinessMarksStartupTimeoutWithBatch(t *testing.T) {
	for _, batch := range []bool{false, true} {
		deps := defaultLaunchDeps()
		deps.waitForToolReadiness = func(_ context.Context, projectRoot string, _ time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule) error {
			return clierrors.UnityServerNotRespondingError{
				ProjectRoot: projectRoot,
				Endpoint:    "/tmp/uloop/UnityCliLoop-sample.sock",
				Cause:       errors.New("timed out waiting for Unity tool readiness"),
			}
		}

		_, err := waitForLaunchReadinessWithDeps(context.Background(), t.TempDir(), false, batch, deps)

		var startupErr launchStartupTimeoutError
		if !errors.As(err, &startupErr) || startupErr.batch != batch {
			t.Fatalf("batch=%v: expected a startup timeout carrying batch=%v, got %#v", batch, batch, err)
		}
	}
}
