package projectrunner

import (
	"context"
	"errors"
	"fmt"
	"io"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityprocess/unitydialog"
)

// dialogCloseOutput is what press-dialog-button --close-window prints after the window closed. The
// dialog fields are the ones read before the click.
type dialogCloseOutput struct {
	Success      bool           `json:"Success"`
	ClosedWindow bool           `json:"ClosedWindow"`
	Title        string         `json:"Title"`
	Message      string         `json:"Message"`
	Buttons      []string       `json:"Buttons"`
	NextDialogs  []statusDialog `json:"NextDialogs,omitempty"`
}

// closeDialogWindow clicks the window close button of the frontmost modal dialog, which must list
// no button, and confirms the dialog closed the same way a --label press does.
// Why this order: the reasons nothing was clicked (no dialog, a refusal) are safe to retry, so they
// return first; only after a click does the recheck confirm the dialog went away.
func closeDialogWindow(
	ctx context.Context,
	projectRoot string,
	stdout io.Writer,
	stderr io.Writer,
	deps dialogCommandDeps,
) int {
	if !deps.canPress {
		writeDialogError(stderr, clicore.PressDialogButtonCommandName, projectRoot,
			notAnswerableError("uloop can close a dialog's window only on macOS and Windows."))
		return 1
	}
	result, err := deps.closeWindow(ctx, projectRoot)
	if err != nil {
		failure := answerFailedError("uloop could not close the dialog's window: "+err.Error(), deps)
		var notStarted unitydialog.PressNotStartedError
		// Why only here: once osascript started, a failure may come after the click landed, unless
		// the script reported that it stopped before pressing.
		failure.SafeToRetry = errors.As(err, &notStarted)
		writeDialogError(stderr, clicore.PressDialogButtonCommandName, projectRoot, failure)
		return 1
	}
	if failure, refused := unclosedDialogError(result); refused {
		writeDialogError(stderr, clicore.PressDialogButtonCommandName, projectRoot, failure)
		return 1
	}
	next, closed := waitUntilDialogCloses(ctx, deps, projectRoot, result.Dialog)
	if !closed {
		writeDialogError(stderr, clicore.PressDialogButtonCommandName, projectRoot, answerFailedError(
			fmt.Sprintf("uloop pressed the close button of the dialog %q, but it is still open.", result.Dialog.Title), deps))
		return 1
	}
	return writeDialogOutput(stdout, stderr, clicore.PressDialogButtonCommandName, projectRoot, dialogCloseOutput{
		Success:      true,
		ClosedWindow: true,
		Title:        result.Dialog.Title,
		Message:      result.Dialog.Message,
		Buttons:      result.Dialog.Buttons,
		NextDialogs:  next,
	})
}

// unclosedDialogError explains why a close attempt clicked nothing; refused is false after a click.
func unclosedDialogError(result unitydialog.CloseResult) (clierrors.CLIError, bool) {
	if !result.DialogFound {
		return dialogNotOpenError(), true
	}
	title := result.Dialog.Title
	switch result.Refusal {
	case unitydialog.WindowCloseNotRefused:
		return clierrors.CLIError{}, false
	case unitydialog.WindowCloseRefusedHasButtons:
		return clierrors.CLIError{
			ErrorCode:   clierrors.ErrorCodeDialogHasButtons,
			Message:     fmt.Sprintf("The dialog %q lists buttons; --close-window is only for a dialog that lists none.", title),
			SafeToRetry: true,
			NextActions: []string{
				"Press one of the listed Buttons with uloop press-dialog-button --label \"<button>\", spelled exactly.",
			},
			Details: map[string]any{"Buttons": result.Dialog.Buttons},
		}, true
	case unitydialog.WindowCloseRefusedNoCloseButton:
		return notAnswerableError(fmt.Sprintf(
			"The dialog %q lists no button, and its window has no close button.", title)), true
	case unitydialog.WindowCloseRefusedCloseButtonDisabled:
		return notAnswerableError(fmt.Sprintf(
			"The dialog %q lists no button, and its window's close button is disabled.", title)), true
	case unitydialog.WindowCloseRefusedNotInFront:
		return notAnswerableError(notInFrontMessage(result.FrontWindowTitle, title)), true
	default:
		// Unreachable while unitydialog keeps its contract; fail without claiming a click.
		return clierrors.CLIError{
			ErrorCode: clierrors.ErrorCodeInternalError,
			Message:   fmt.Sprintf("unknown close refusal %d", result.Refusal),
		}, true
	}
}

// notInFrontMessage says that another Unity window, named when it has a title, covers the dialog.
func notInFrontMessage(frontWindowTitle string, dialogTitle string) string {
	front := "Another Unity window"
	if frontWindowTitle != "" {
		front = fmt.Sprintf("Another Unity window (%q)", frontWindowTitle)
	}
	return fmt.Sprintf("%s is in front of the dialog %q, so uloop did not close it.", front, dialogTitle)
}
