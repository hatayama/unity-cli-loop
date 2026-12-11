//go:build windows

package unitydialog

import (
	"context"
	"os"
	"reflect"
	"runtime"
	"testing"

	"golang.org/x/sys/windows"
)

const testWindowLongProcedure = -4 // GWLP_WNDPROC

// testWindowMessage is one message a test window was sent.
type testWindowMessage struct {
	message uint32
	wparam  uintptr
	lparam  uintptr
}

// recordMessages replaces the window's procedure with one that records every message named in
// messages, answers it with 0 without handing it on, and hands every other message to the
// procedure the window had.
// Why only the named ones: the check before a press or a close asks a window of this process for
// its text with WM_GETTEXTLENGTH and WM_GETTEXT, which would otherwise be recorded too.
func (factory testWindowFactory) recordMessages(window windows.HWND, messages ...uint32) *[]testWindowMessage {
	factory.t.Helper()
	dll := windows.NewLazySystemDLL("user32.dll")
	setWindowLong := dll.NewProc("SetWindowLongPtrW")
	callWindowProcedure := dll.NewProc("CallWindowProcW")

	recorded := &[]testWindowMessage{}
	var original uintptr
	procedure := windows.NewCallback(func(handle uintptr, message uintptr, wparam uintptr, lparam uintptr) uintptr {
		for _, named := range messages {
			if uint32(message) == named {
				*recorded = append(*recorded, testWindowMessage{message: named, wparam: wparam, lparam: lparam})
				return 0
			}
		}
		result, _, _ := callWindowProcedure.Call(original, handle, message, wparam, lparam)
		return result
	})
	// Why the cast through int32: the index is negative, and a negative constant does not convert to uintptr.
	index := int32(testWindowLongProcedure)
	original, _, callErr := setWindowLong.Call(uintptr(window), uintptr(index), procedure)
	if original == 0 {
		factory.t.Fatalf("SetWindowLongPtrW failed: %v", callErr)
	}
	return recorded
}

// createDialogWithButton makes a dialog window that records its WM_COMMAND messages and one
// button in it, and returns the press target that names them. The caller destroys the dialog on
// the thread that created it.
func (factory testWindowFactory) createDialogWithButton(
	dialogStyle uint32,
	buttonID int,
) (win32PressTargetResult, *[]testWindowMessage) {
	factory.t.Helper()
	dialog := factory.create("#32770", "uloop test dialog", dialogStyle, 0, 0)
	button := factory.create("Button", "&Later", testWindowStyleChild|testWindowStyleVisible, dialog, buttonID)
	threadID, _ := windows.GetWindowThreadProcessId(dialog, nil)
	target := win32PressTargetResult{
		DialogFound:    true,
		ButtonFound:    true,
		DialogHandle:   uintptr(dialog),
		DialogThreadID: threadID,
		ButtonHandle:   uintptr(button),
		ButtonID:       buttonID,
	}
	return target, factory.recordMessages(dialog, win32MessageCommand)
}

const testShownDialogStyle = testWindowStylePopup | testWindowStyleVisible | testWindowStyleCaption

// Verifies the press sends a real dialog window exactly one WM_COMMAND that carries the button's
// control ID with the clicked notification and the button's handle, as a clicked button does.
func TestPressWin32WindowButtonSendsTheClickToTheDialog(t *testing.T) {
	// A window answers a message on the thread that created it, so creating and pressing must stay
	// on one thread.
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()

	factory := newTestWindowFactory(t)
	target, messages := factory.createDialogWithButton(testShownDialogStyle, 3)
	defer factory.destroy(windows.HWND(target.DialogHandle))

	err := pressWin32WindowButton(context.Background(), target)
	if err != nil {
		t.Fatalf("pressWin32WindowButton returned error: %v", err)
	}
	want := []testWindowMessage{{message: win32MessageCommand, wparam: 3, lparam: target.ButtonHandle}}
	if !reflect.DeepEqual(*messages, want) {
		t.Fatalf("messages = %#v, want %#v", *messages, want)
	}
}

// Verifies a dialog handle that names a window of another thread than the one read, as a reused
// handle would, is sent nothing, and the failure says no click was sent.
func TestPressWin32WindowButtonPressesNothingInAWindowOfAnotherThread(t *testing.T) {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()

	factory := newTestWindowFactory(t)
	target, messages := factory.createDialogWithButton(testShownDialogStyle, 3)
	defer factory.destroy(windows.HWND(target.DialogHandle))
	target.DialogThreadID++

	err := pressWin32WindowButton(context.Background(), target)

	assertPressNotStarted(t, err, true)
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies a dialog that is no longer shown is sent nothing, and the failure says no click was sent.
func TestPressWin32WindowButtonPressesNothingInAHiddenDialog(t *testing.T) {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()

	factory := newTestWindowFactory(t)
	target, messages := factory.createDialogWithButton(testWindowStylePopup|testWindowStyleCaption, 3)
	defer factory.destroy(windows.HWND(target.DialogHandle))

	err := pressWin32WindowButton(context.Background(), target)

	assertPressNotStarted(t, err, true)
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies a dialog whose window no longer exists makes the press fail as one that sent no click,
// instead of reporting a press.
func TestPressWin32WindowButtonFailsForADestroyedDialog(t *testing.T) {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()

	factory := newTestWindowFactory(t)
	target, _ := factory.createDialogWithButton(testShownDialogStyle, 3)
	factory.destroy(windows.HWND(target.DialogHandle))

	err := pressWin32WindowButton(context.Background(), target)

	assertPressNotStarted(t, err, true)
}

// Verifies a dialog that was disabled after it was read, as a nested modal dialog opened over it
// does, is sent nothing, and the failure says no click was sent.
func TestPressWin32WindowButtonPressesNothingInADisabledDialog(t *testing.T) {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()

	factory := newTestWindowFactory(t)
	target, messages := factory.createDialogWithButton(testShownDialogStyle, 3)
	defer factory.destroy(windows.HWND(target.DialogHandle))
	factory.setEnabled(windows.HWND(target.DialogHandle), false)

	err := pressWin32WindowButton(context.Background(), target)

	assertPressNotStarted(t, err, true)
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies a button that was disabled after the dialog was read is sent nothing, and the failure
// says no click was sent, because WM_COMMAND would act on the dialog even for a disabled button.
func TestPressWin32WindowButtonPressesNothingForADisabledButton(t *testing.T) {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()

	factory := newTestWindowFactory(t)
	target, messages := factory.createDialogWithButton(testShownDialogStyle, 3)
	defer factory.destroy(windows.HWND(target.DialogHandle))
	factory.setEnabled(windows.HWND(target.ButtonHandle), false)

	err := pressWin32WindowButton(context.Background(), target)

	assertPressNotStarted(t, err, true)
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies a button that was destroyed after the dialog was read is sent nothing, and the failure
// says no click was sent.
func TestPressWin32WindowButtonPressesNothingForADestroyedButton(t *testing.T) {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()

	factory := newTestWindowFactory(t)
	target, messages := factory.createDialogWithButton(testShownDialogStyle, 3)
	defer factory.destroy(windows.HWND(target.DialogHandle))
	factory.destroy(windows.HWND(target.ButtonHandle))

	err := pressWin32WindowButton(context.Background(), target)

	assertPressNotStarted(t, err, true)
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies a press whose context has already ended sends the dialog nothing and fails as one that
// sent no click, instead of reporting a press.
func TestPressWin32WindowButtonPressesNothingWhenItHasNoTimeLeft(t *testing.T) {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()

	factory := newTestWindowFactory(t)
	target, messages := factory.createDialogWithButton(testShownDialogStyle, 3)
	defer factory.destroy(windows.HWND(target.DialogHandle))
	ctx, cancel := context.WithCancel(context.Background())
	cancel()

	err := pressWin32WindowButton(ctx, target)

	assertPressNotStarted(t, err, true)
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies a press of a real dialog window that holds a text box the user can type in sends the
// dialog no click: the dialog is read from its real controls, returned without buttons, and not
// reported as pressed.
func TestPressWin32ButtonSendsNoClickToARealDialogWithAnEditableTextBox(t *testing.T) {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()

	factory := newTestWindowFactory(t)
	owner := factory.create("Static", "uloop test owner", testWindowStylePopup|testWindowStyleVisible, 0, 0)
	defer factory.destroy(owner)
	dialog := factory.create("#32770", "uloop test form", testShownDialogStyle, owner, 0)
	defer factory.destroy(dialog)
	factory.create("Edit", "Typed", testWindowStyleChild|testWindowStyleVisible, dialog, 1019)
	factory.create("Button", "&OK", testWindowStyleChild|testWindowStyleVisible|testButtonStyleDefault, dialog, 1)
	messages := factory.recordMessages(dialog, win32MessageCommand)
	factory.setEnabled(owner, false)
	inspector := win32DialogInspectorForTest(t, unityProcessWithPID(os.Getpid()), listUnityProcessWindows)
	inspector.pressWindowButton = pressWin32WindowButton

	result, err := inspector.pressWin32Button(context.Background(), os.Getpid(), "OK")

	want := PressResult{
		DialogFound: true,
		Dialog:      Dialog{Title: "uloop test form", Message: "Typed", Buttons: []string{}},
	}
	if err != nil || !reflect.DeepEqual(result, want) {
		t.Fatalf("press = %#v, %v; want %#v and no error", result, err, want)
	}
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies what the answer to a click means: an answered click is a press, a click Windows refused
// to deliver or could not deliver to a closed dialog was never sent, and any other unanswered click
// may have reached the dialog.
func TestWin32ClickErrorTellsAnUnsentClickFromAnUnansweredOne(t *testing.T) {
	if err := win32ClickError(1, windows.ERROR_SUCCESS); err != nil {
		t.Fatalf("answered click returned error: %v", err)
	}
	assertPressNotStarted(t, win32ClickError(0, windows.ERROR_ACCESS_DENIED), true)
	assertPressNotStarted(t, win32ClickError(0, windows.ERROR_INVALID_WINDOW_HANDLE), true)
	assertPressNotStarted(t, win32ClickError(0, windows.ERROR_TIMEOUT), false)
	assertPressNotStarted(t, win32ClickError(0, windows.ERROR_SUCCESS), false)
}
