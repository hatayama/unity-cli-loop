package unitydialog

import (
	"context"
	"fmt"
)

// win32CloseButton is what Windows says about the close button in a window's title bar.
type win32CloseButton int

const (
	// win32CloseButtonUnknown is a close button that was not read, or that Windows did not describe.
	win32CloseButtonUnknown win32CloseButton = iota
	win32CloseButtonAvailable
	win32CloseButtonMissing
	win32CloseButtonDisabled
)

const (
	win32StyleSystemMenu        = 0x00080000 // WS_SYSMENU
	win32ClassStyleNoClose      = 0x0200     // CS_NOCLOSE
	win32StateSystemUnavailable = 0x00000001 // STATE_SYSTEM_UNAVAILABLE
	win32StateSystemInvisible   = 0x00008000 // STATE_SYSTEM_INVISIBLE
)

// win32CloseButtonFrom reads the close button from the window's style, its class style, and the
// close button's state in its title bar info. titleBarRead is false when GetTitleBarInfo failed.
// Why WS_SYSMENU comes first: a window without it shows no close button in its title bar, whether or
// not its title bar info could be read.
// Why a title bar that could not be read is Unknown and not Available: closing such a window could
// press a close button the user cannot use.
// Why no other state bit is read: a dialog on another monitor or off the screen (STATE_SYSTEM_OFFSCREEN)
// still takes the close command.
func win32CloseButtonFrom(style uint32, classStyle uint32, titleBarRead bool, closeState uint32) win32CloseButton {
	if style&win32StyleSystemMenu == 0 {
		return win32CloseButtonMissing
	}
	if !titleBarRead {
		return win32CloseButtonUnknown
	}
	if closeState&win32StateSystemInvisible != 0 {
		return win32CloseButtonMissing
	}
	if classStyle&win32ClassStyleNoClose != 0 || closeState&win32StateSystemUnavailable != 0 {
		return win32CloseButtonDisabled
	}
	return win32CloseButtonAvailable
}

// win32CloseTargetResult is what choosing the window to close found. DialogFound is false when no
// modal window is open. Refusal is set when the frontmost one must not be closed.
// CloseButtonUnknown is true when Windows did not say whether its close button can be used.
// DialogHandle is the window the close goes to, and DialogThreadID the thread that made it when it
// was read; the close is sent only while the handle still names a window of that thread.
type win32CloseTargetResult struct {
	DialogFound        bool
	Refusal            WindowCloseRefusal
	CloseButtonUnknown bool
	Dialog             Dialog
	DialogHandle       uintptr
	DialogThreadID     uint32
}

// win32CloseTarget chooses the frontmost modal window, the one the listing shows first, and says
// whether its window may be closed.
// Why the buttons are looked at before the close button: macOS refuses in the same order, and a
// dialog with buttons is answered with --label whatever its close button is.
func win32CloseTarget(windows []win32Window) win32CloseTargetResult {
	modal := win32ModalWindows(windows)
	if len(modal) == 0 {
		return win32CloseTargetResult{}
	}
	window := modal[0]
	target := win32CloseTargetResult{
		DialogFound:    true,
		Dialog:         window.dialog(),
		DialogHandle:   window.Handle,
		DialogThreadID: window.ThreadID,
	}
	if len(target.Dialog.Buttons) > 0 {
		target.Refusal = WindowCloseRefusedHasButtons
		return target
	}
	switch window.CloseButton {
	case win32CloseButtonMissing:
		target.Refusal = WindowCloseRefusedNoCloseButton
	case win32CloseButtonDisabled:
		target.Refusal = WindowCloseRefusedCloseButtonDisabled
	case win32CloseButtonUnknown:
		target.CloseButtonUnknown = true
	}
	return target
}

// closeWin32Window closes the frontmost modal window of the Unity process on Windows, as
// pressWin32Button presses a button in it.
// Why a refused window gets no call at all: nothing, not even the check right before the close, is
// done to a window that was decided not to be closed.
func (inspector Inspector) closeWin32Window(ctx context.Context, pid int) (CloseResult, error) {
	closeCtx, cancel := context.WithTimeout(ctx, inspector.timeout)
	defer cancel()
	windows, err := inspector.listWindows(closeCtx, pid)
	// Why before err: a stopped listing returns the context's error, which hides why it stopped.
	if stopErr := inspector.stoppedLookError(ctx, closeCtx, "reading Unity's windows did not finish"); stopErr != nil {
		return CloseResult{}, PressNotStartedError{Err: stopErr}
	}
	if err != nil {
		return CloseResult{}, PressNotStartedError{Err: fmt.Errorf("could not read Unity's windows: %w", err)}
	}
	target := win32CloseTarget(windows)
	if !target.DialogFound {
		return CloseResult{DialogFound: false}, nil
	}
	if target.CloseButtonUnknown {
		return CloseResult{}, PressNotStartedError{Err: fmt.Errorf(
			"could not read whether the window of the dialog %q has a usable close button", target.Dialog.Title)}
	}
	result := CloseResult{DialogFound: true, Refusal: target.Refusal, Dialog: target.Dialog}
	if target.Refusal != WindowCloseNotRefused {
		return result, nil
	}
	if err := inspector.pressCloseButton(closeCtx, target); err != nil {
		return CloseResult{}, inspector.win32PressFailure(ctx, closeCtx, err)
	}
	result.Closed = true
	return result, nil
}
