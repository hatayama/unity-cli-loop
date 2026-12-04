//go:build windows

package unitydialog

import (
	"context"
	"fmt"
	"os"
	"reflect"
	"runtime"
	"testing"
	"time"
	"unsafe"

	"golang.org/x/sys/windows"
)

const (
	testMessageClose = 0x0010 // WM_CLOSE
	testMenuGrayed   = 0x0001 // MF_BYCOMMAND | MF_GRAYED; MF_BYCOMMAND is 0
	// A dialog window with a close button in its title bar.
	testClosableDialogStyle = testShownDialogStyle | win32StyleSystemMenu
)

// createModalWindow makes a dialog window owned by a disabled window, so that it holds this
// process's thread as a modal dialog holds Unity's. The windows are destroyed when the test ends,
// on the thread that made them, which the caller must keep locked.
func (factory testWindowFactory) createModalWindow(style uint32) (windows.HWND, windows.HWND) {
	factory.t.Helper()
	owner := factory.create("#32770", "uloop test owner", testShownDialogStyle, 0, 0)
	dialog := factory.create("#32770", "uloop test close", style, owner, 0)
	factory.setEnabled(owner, false)
	factory.t.Cleanup(func() {
		factory.destroy(dialog)
		factory.destroy(owner)
	})
	return owner, dialog
}

// grayCloseItem grays the close item of the window's system menu, which is what an application does
// to disable its close button. Only tests read or change the system menu.
func (factory testWindowFactory) grayCloseItem(window windows.HWND) {
	factory.t.Helper()
	dll := windows.NewLazySystemDLL("user32.dll")
	menu, _, callErr := dll.NewProc("GetSystemMenu").Call(uintptr(window), 0)
	if menu == 0 {
		factory.t.Fatalf("GetSystemMenu failed: %v", callErr)
	}
	previous, _, _ := dll.NewProc("EnableMenuItem").Call(menu, win32SystemCommandClose, testMenuGrayed)
	if int32(previous) == -1 {
		factory.t.Fatalf("EnableMenuItem found no close item")
	}
}

// testWindowClassEx is WNDCLASSEXW.
type testWindowClassEx struct {
	size       uint32
	style      uint32
	procedure  uintptr
	classExtra int32
	extra      int32
	instance   windows.Handle
	icon       uintptr
	cursor     uintptr
	background uintptr
	menuName   *uint16
	className  *uint16
	smallIcon  uintptr
}

// createModalWindowOfClassWithoutClose is createModalWindow for a dialog of a class registered
// with CS_NOCLOSE. The class is unregistered after the windows are destroyed.
func (factory testWindowFactory) createModalWindowOfClassWithoutClose(style uint32) windows.HWND {
	factory.t.Helper()
	dll := windows.NewLazySystemDLL("user32.dll")
	module, _, callErr := windows.NewLazySystemDLL("kernel32.dll").NewProc("GetModuleHandleW").Call(0)
	if module == 0 {
		factory.t.Fatalf("GetModuleHandleW failed: %v", callErr)
	}
	instance := windows.Handle(module)
	className, err := windows.UTF16PtrFromString(fmt.Sprintf("uloopTestNoClose%d", time.Now().UnixNano()))
	if err != nil {
		factory.t.Fatalf("class name: %v", err)
	}
	class := testWindowClassEx{
		style:     win32ClassStyleNoClose,
		procedure: dll.NewProc("DefWindowProcW").Addr(),
		instance:  instance,
		className: className,
	}
	class.size = uint32(unsafe.Sizeof(class))
	var atom uintptr
	atom, _, callErr = dll.NewProc("RegisterClassExW").Call(uintptr(unsafe.Pointer(&class)))
	if atom == 0 {
		factory.t.Fatalf("RegisterClassExW failed: %v", callErr)
	}
	factory.t.Cleanup(func() {
		_, _, _ = dll.NewProc("UnregisterClassW").Call(uintptr(unsafe.Pointer(className)), uintptr(instance))
	})

	owner := factory.create("#32770", "uloop test owner", testShownDialogStyle, 0, 0)
	position := int32(testWindowOffscreen)
	dialog, _, createErr := factory.createWindow.Call(
		uintptr(testWindowExStyleUnobtrusive),
		uintptr(unsafe.Pointer(className)),
		0,
		uintptr(style),
		uintptr(position), uintptr(position), 200, 100,
		uintptr(owner),
		0,
		uintptr(instance),
		0,
	)
	if dialog == 0 {
		factory.destroy(owner)
		factory.t.Fatalf("CreateWindowExW of the class without close failed: %v", createErr)
	}
	factory.setEnabled(owner, false)
	// Why registered after the class cleanup: cleanups run last first, so the windows go before the
	// class they belong to.
	factory.t.Cleanup(func() {
		factory.destroy(windows.HWND(dialog))
		factory.destroy(owner)
	})
	return windows.HWND(dialog)
}

// logTitleBarCloseState writes what GetTitleBarInfo says about the window's close button, so a run
// on Windows shows the state bits behind each answer.
func logTitleBarCloseState(t *testing.T, name string, window windows.HWND) {
	t.Helper()
	api := newWin32WindowAPI()
	info := win32TitleBarInfo{}
	info.cbSize = uint32(unsafe.Sizeof(info))
	read, _, _ := api.getTitleBarInfo.Call(uintptr(window), uintptr(unsafe.Pointer(&info)))
	t.Logf("%s: GetTitleBarInfo read=%v rgstate[5]=%#x", name, read != 0, info.rgstate[win32TitleBarCloseButton])
}

// lockThreadUntilCleanup keeps the test on one OS thread until its cleanups have run.
// Why a cleanup and not a deferred unlock: the windows are destroyed in cleanups, which run after
// the test function's deferred calls, and a window can be destroyed only on the thread that made it.
// Cleanups run last first, so this one, registered before any window, runs after they are destroyed.
func lockThreadUntilCleanup(t *testing.T) {
	t.Helper()
	runtime.LockOSThread()
	t.Cleanup(runtime.UnlockOSThread)
}

// closeTargetOf names the dialog window as the window to close.
func closeTargetOf(dialog windows.HWND) win32CloseTargetResult {
	threadID, _ := windows.GetWindowThreadProcessId(dialog, nil)
	return win32CloseTargetResult{DialogFound: true, DialogHandle: uintptr(dialog), DialogThreadID: threadID}
}

// Verifies the close sends a real modal dialog window exactly one WM_SYSCOMMAND with SC_CLOSE, the
// message a click on its title bar's close button sends, and neither WM_COMMAND nor WM_CLOSE. The
// window passes every check made right before the close.
func TestPressWin32CloseButtonSendsTheCloseCommand(t *testing.T) {
	lockThreadUntilCleanup(t)
	factory := newTestWindowFactory(t)
	_, dialog := factory.createModalWindow(testClosableDialogStyle)
	logTitleBarCloseState(t, "closable dialog", dialog)
	messages := factory.recordMessages(dialog, win32MessageSystemCommand, win32MessageCommand, testMessageClose)

	err := pressWin32CloseButton(context.Background(), closeTargetOf(dialog))
	if err != nil {
		t.Fatalf("pressWin32CloseButton returned error: %v", err)
	}
	want := []testWindowMessage{{message: win32MessageSystemCommand, wparam: win32SystemCommandClose, lparam: 0}}
	if !reflect.DeepEqual(*messages, want) {
		t.Fatalf("messages = %#v, want %#v", *messages, want)
	}
}

// Verifies a dialog destroyed before the close is sent nothing, and the failure says nothing was
// sent.
func TestPressWin32CloseButtonFailsForADestroyedDialog(t *testing.T) {
	lockThreadUntilCleanup(t)
	factory := newTestWindowFactory(t)
	_, dialog := factory.createModalWindow(testClosableDialogStyle)
	messages := factory.recordMessages(dialog, win32MessageSystemCommand, win32MessageCommand, testMessageClose)
	factory.destroy(dialog)

	err := pressWin32CloseButton(context.Background(), closeTargetOf(dialog))

	assertPressNotStarted(t, err, true)
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies a dialog whose owner was enabled again, so that it no longer holds the thread, is sent
// nothing, and the failure says nothing was sent.
func TestPressWin32CloseButtonClosesNothingWhenTheDialogNoLongerHoldsUnity(t *testing.T) {
	lockThreadUntilCleanup(t)
	factory := newTestWindowFactory(t)
	owner, dialog := factory.createModalWindow(testClosableDialogStyle)
	messages := factory.recordMessages(dialog, win32MessageSystemCommand, win32MessageCommand, testMessageClose)
	factory.setEnabled(owner, true)

	err := pressWin32CloseButton(context.Background(), closeTargetOf(dialog))

	assertPressNotStarted(t, err, true)
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies a dialog whose close button was disabled before the close is sent nothing, and the
// failure says nothing was sent.
func TestPressWin32CloseButtonClosesNothingWhenTheCloseButtonIsDisabled(t *testing.T) {
	lockThreadUntilCleanup(t)
	factory := newTestWindowFactory(t)
	_, dialog := factory.createModalWindow(testClosableDialogStyle)
	messages := factory.recordMessages(dialog, win32MessageSystemCommand, win32MessageCommand, testMessageClose)
	factory.grayCloseItem(dialog)
	logTitleBarCloseState(t, "grayed dialog", dialog)

	err := pressWin32CloseButton(context.Background(), closeTargetOf(dialog))

	assertPressNotStarted(t, err, true)
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies a dialog handle that names a window of another thread than the one read, as a reused
// handle would, is sent nothing, and the failure says nothing was sent.
func TestPressWin32CloseButtonClosesNothingInAWindowOfAnotherThread(t *testing.T) {
	lockThreadUntilCleanup(t)
	factory := newTestWindowFactory(t)
	_, dialog := factory.createModalWindow(testClosableDialogStyle)
	messages := factory.recordMessages(dialog, win32MessageSystemCommand, win32MessageCommand, testMessageClose)
	target := closeTargetOf(dialog)
	target.DialogThreadID++

	err := pressWin32CloseButton(context.Background(), target)

	assertPressNotStarted(t, err, true)
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies a close with no time left is sent nothing, and the failure says nothing was sent.
func TestPressWin32CloseButtonClosesNothingWhenItHasNoTimeLeft(t *testing.T) {
	lockThreadUntilCleanup(t)
	factory := newTestWindowFactory(t)
	_, dialog := factory.createModalWindow(testClosableDialogStyle)
	messages := factory.recordMessages(dialog, win32MessageSystemCommand, win32MessageCommand, testMessageClose)
	ctx, cancel := context.WithDeadline(context.Background(), time.Now())
	defer cancel()

	err := pressWin32CloseButton(ctx, closeTargetOf(dialog))

	assertPressNotStarted(t, err, true)
	if len(*messages) != 0 {
		t.Fatalf("messages = %#v, want none", *messages)
	}
}

// Verifies the listing reads the close button of a real modal dialog window: there with a system
// menu, missing without one, and disabled when its close item is grayed or its class has
// CS_NOCLOSE.
func TestListUnityProcessWindowsReadsTheCloseButton(t *testing.T) {
	for _, testCase := range []struct {
		name   string
		create func(factory testWindowFactory) windows.HWND
		want   win32CloseButton
	}{
		{
			name: "system menu",
			create: func(factory testWindowFactory) windows.HWND {
				_, dialog := factory.createModalWindow(testClosableDialogStyle)
				return dialog
			},
			want: win32CloseButtonAvailable,
		},
		{
			name: "no system menu",
			create: func(factory testWindowFactory) windows.HWND {
				_, dialog := factory.createModalWindow(testShownDialogStyle)
				return dialog
			},
			want: win32CloseButtonMissing,
		},
		{
			name: "grayed close item",
			create: func(factory testWindowFactory) windows.HWND {
				_, dialog := factory.createModalWindow(testClosableDialogStyle)
				factory.grayCloseItem(dialog)
				return dialog
			},
			want: win32CloseButtonDisabled,
		},
		{
			name: "class without close",
			create: func(factory testWindowFactory) windows.HWND {
				return factory.createModalWindowOfClassWithoutClose(testClosableDialogStyle)
			},
			want: win32CloseButtonDisabled,
		},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			lockThreadUntilCleanup(t)
			factory := newTestWindowFactory(t)
			dialog := testCase.create(factory)
			logTitleBarCloseState(t, testCase.name, dialog)

			listed, err := listUnityProcessWindows(context.Background(), os.Getpid())
			if err != nil {
				t.Fatalf("listUnityProcessWindows returned error: %v", err)
			}
			for _, window := range listed {
				if window.Handle != uintptr(dialog) {
					continue
				}
				if window.CloseButton != testCase.want {
					t.Fatalf("close button = %v, want %v", window.CloseButton, testCase.want)
				}
				return
			}
			t.Fatalf("the dialog %#x is not in the listing", dialog)
		})
	}
}
