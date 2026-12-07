//go:build windows

package unitydialog

import (
	"context"
	"errors"
	"unsafe"

	"golang.org/x/sys/windows"
)

const (
	win32MessageSystemCommand = 0x0112 // WM_SYSCOMMAND
	win32SystemCommandClose   = 0xF060 // SC_CLOSE
)

// pressWin32CloseButton sends the dialog what a click on its title bar's close button sends.
// Why WM_SYSCOMMAND with SC_CLOSE and not WM_CLOSE: a click on the close button sends the window
// WM_SYSCOMMAND with SC_CLOSE, which DefWindowProc turns into WM_CLOSE, so this does what the
// user's click does. A real Editor closed and cancelled its modal Editor window, its file picker, and
// its message box with either message.
// Why Unity is not brought to the front: a real Editor closed the dialog with another application in
// front, and the front application did not change.
// Why the dialog and its close button are checked first: the dialog may have closed, stopped
// holding Unity, or lost its close button since its windows were read, or its handle may now name a
// window of another thread (another process included); a different window that the same thread
// made under the same handle value cannot be told apart (see isSameModalDialog). Such a handle is
// sent no close, for the same reasons pressWin32WindowButton checks before it presses.
// Why win32ClickError words the result: the close is sent with SendMessageTimeout, as a press is,
// so its failures mean the same. That includes reading an invalid window handle as nothing sent:
// on a real Editor, every close sent to a modal Editor window, a file picker, and a message box
// (nine sends of SC_CLOSE or WM_CLOSE) returned nonzero, though each window destroyed itself while
// closing. A close that is delivered therefore reports success, and an invalid handle means only
// that the window was gone before the close was sent.
func pressWin32CloseButton(ctx context.Context, target win32CloseTargetResult) error {
	api := newWin32WindowAPI()
	dialog := windows.HWND(target.DialogHandle)
	if !api.isSameModalDialog(dialog, target.DialogThreadID) {
		return PressNotStartedError{Err: errors.New(
			"the dialog closed, was hidden or disabled, stopped holding Unity, or its handle now names a window of another thread " +
				"before its close button was pressed")}
	}
	if api.closeButton(dialog) != win32CloseButtonAvailable {
		return PressNotStartedError{Err: errors.New("the dialog's close button was removed or disabled before it was pressed")}
	}
	timeout, hasTime := win32SendTimeout(ctx)
	if !hasTime {
		return PressNotStartedError{Err: errors.New("no time was left to press the close button")}
	}
	var result uintptr
	sent, _, callErr := api.sendMessageTimeout.Call(
		uintptr(dialog),
		win32MessageSystemCommand,
		win32SystemCommandClose,
		0,
		win32SendAbortIfHung,
		uintptr(timeout.Milliseconds()),
		uintptr(unsafe.Pointer(&result)),
	)
	return win32ClickError(sent, callErr)
}
