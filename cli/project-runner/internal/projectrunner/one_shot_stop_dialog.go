package projectrunner

import (
	"errors"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
)

// oneShotStopBlockedText says what goes on in Unity when a dialog keeps a one-shot's stop from running, and how to
// end it once the dialog is closed.
type oneShotStopBlockedText struct {
	stillRunning     string
	closedNextAction string
}

// oneShotStopBlockedByDialog rewords a dialog that kept the one-shot's stop from running. Why: the stop's own error
// says the command was not run and is safe to retry, but the start earlier in the same command did run, so it goes
// on in Unity and running the one-shot again would start another. Any other error is returned unchanged.
func oneShotStopBlockedByDialog(err error, command string, text oneShotStopBlockedText) error {
	var blocked blockedByDialogError
	if !errors.As(err, &blocked) || (!blocked.notSent && blocked.notRun == nil) {
		return err
	}
	return blockedByDialogError{
		command:          command,
		dialogs:          blocked.dialogs,
		canPress:         blocked.canPress,
		stopped:          text.stillRunning,
		closedNextAction: text.closedNextAction,
		phase:            clierrors.ErrorPhaseExecution,
		safeToRetry:      false,
		details:          blockedStopDetails(blocked, command),
	}
}

// blockedStopDetails keeps what the stop's error reported beside Dialogs, such as the stall Unity
// saw before it answered main_thread_blocked.
func blockedStopDetails(blocked blockedByDialogError, command string) map[string]any {
	details := map[string]any{}
	for key, value := range blocked.details {
		details[key] = value
	}
	if blocked.notRun != nil {
		notRun := clierrors.ClassifyError(blocked.notRun, clierrors.ErrorContext{Command: command})
		for key, value := range notRun.Details {
			details[key] = value
		}
	}
	return details
}
