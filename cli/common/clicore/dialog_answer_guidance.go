package clicore

import "github.com/hatayama/unity-cli-loop/common/unityprocess/unitydialog"

// DialogAnswerNextActions tells the reader how to get the dialogs, frontmost first, closed: press a
// button of the frontmost one when uloop can, close its window when it lists no Buttons, or ask the
// user otherwise. closedNextAction is the last step, which names the command to run once the
// dialog is closed.
func DialogAnswerNextActions(dialogs []unitydialog.Dialog, canAnswerDialogs bool, closedNextAction string) []string {
	if !canAnswerDialogs || len(dialogs) == 0 {
		return unanswerableDialogNextActions(closedNextAction)
	}
	if len(dialogs[0].Buttons) == 0 {
		return closeWindowDialogNextActions(closedNextAction)
	}
	return []string{
		"Read the dialog's Title, Message, and Buttons, then press the button that fits what the user asked for: " +
			"uloop press-dialog-button --label \"<button>\".",
		"Ask the user first when no button clearly fits or the choice would discard work (such as \"Don't Save\").",
		closedNextAction,
	}
}

// closeWindowDialogNextActions is CloseWindowDialogNextActions followed by closedNextAction.
func closeWindowDialogNextActions(closedNextAction string) []string {
	return append(CloseWindowDialogNextActions(), closedNextAction)
}

func unanswerableDialogNextActions(closedNextAction string) []string {
	return []string{
		"uloop cannot press a button in this dialog. Show the user its Title and Message and ask them to answer it in Unity.",
		closedNextAction,
	}
}

// CloseWindowDialogNextActions tells the reader how to get a dialog that lists no Buttons closed
// when uloop can close its window.
// Why it asks for care: closing the window does what its close button does, which usually cancels
// the dialog, so the reader must check that cancelling fits the user's request and loses no work,
// and otherwise leave the answer to the user.
func CloseWindowDialogNextActions() []string {
	return []string{
		"uloop cannot read this dialog's buttons. Closing its window with uloop press-dialog-button --close-window " +
			"does what the window's close button does, which usually cancels the dialog.",
		"Close it only when cancelling fits what the user asked for and loses no work; " +
			"otherwise show the user its Title and ask them to answer it in Unity.",
	}
}
