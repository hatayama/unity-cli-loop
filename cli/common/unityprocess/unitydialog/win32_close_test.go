package unitydialog

import (
	"context"
	"errors"
	"reflect"
	"strings"
	"testing"
	"time"
)

const win32CloseProbeModalHandle uintptr = 0x2000

// A modal Editor window (EditorWindow.ShowModal) as a real Editor on Windows listed it: no button
// uloop can press, and a close button in its title bar.
func win32CloseProbeModalWindow() win32Window {
	window := win32ModalWindow("UnityContainerWndClass", "Probe modal",
		win32Control{ClassName: "UnityGUIViewWndClass", Text: "UnityEditor.EditorWindow", Visible: true})
	window.Handle = win32CloseProbeModalHandle
	window.CloseButton = win32CloseButtonAvailable
	return window
}

var win32CloseProbeModalDialog = Dialog{Title: "Probe modal", Message: "", Buttons: []string{}}

// win32CloseInspectorForTest is an inspector on Windows whose Unity process has the ID 4242, that
// lists windows and closes them with the given functions.
func win32CloseInspectorForTest(
	t *testing.T,
	listWindows func(context.Context, int) ([]win32Window, error),
	closeWindow func(context.Context, win32CloseTargetResult) error,
) Inspector {
	t.Helper()
	inspector := win32DialogInspectorForTest(t, unityProcessWithPID(4242), listWindows)
	inspector.pressCloseButton = closeWindow
	return inspector
}

// recordingCloseButtonPress returns a close that records each target it is given and succeeds.
func recordingCloseButtonPress(closed *[]win32CloseTargetResult) func(context.Context, win32CloseTargetResult) error {
	return func(_ context.Context, target win32CloseTargetResult) error {
		*closed = append(*closed, target)
		return nil
	}
}

// Verifies the close button is read from the window style, the class style, and the title bar's
// close button state, and that only WS_SYSMENU, CS_NOCLOSE, STATE_SYSTEM_INVISIBLE, and
// STATE_SYSTEM_UNAVAILABLE change the answer.
func TestWin32CloseButtonFrom(t *testing.T) {
	const offscreen = 0x00010000 // STATE_SYSTEM_OFFSCREEN
	for _, testCase := range []struct {
		name         string
		style        uint32
		classStyle   uint32
		titleBarRead bool
		closeState   uint32
		want         win32CloseButton
	}{
		{name: "no system menu", style: 0, titleBarRead: true, want: win32CloseButtonMissing},
		{name: "no system menu and title bar not read", style: 0, titleBarRead: false, want: win32CloseButtonMissing},
		{name: "title bar not read", style: win32StyleSystemMenu, titleBarRead: false, want: win32CloseButtonUnknown},
		{name: "invisible", style: win32StyleSystemMenu, titleBarRead: true, closeState: win32StateSystemInvisible, want: win32CloseButtonMissing},
		{name: "class without close", style: win32StyleSystemMenu, classStyle: win32ClassStyleNoClose, titleBarRead: true, want: win32CloseButtonDisabled},
		{name: "unavailable", style: win32StyleSystemMenu, titleBarRead: true, closeState: win32StateSystemUnavailable, want: win32CloseButtonDisabled},
		{name: "offscreen only", style: win32StyleSystemMenu, titleBarRead: true, closeState: offscreen, want: win32CloseButtonAvailable},
		{name: "nothing set", style: win32StyleSystemMenu, titleBarRead: true, want: win32CloseButtonAvailable},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			got := win32CloseButtonFrom(testCase.style, testCase.classStyle, testCase.titleBarRead, testCase.closeState)
			if got != testCase.want {
				t.Fatalf("close button = %v, want %v", got, testCase.want)
			}
		})
	}
}

// Verifies a failed window listing fails as not started and closes nothing.
func TestCloseWin32WindowFailsWithoutClosingWhenTheListingFails(t *testing.T) {
	listWindows := func(context.Context, int) ([]win32Window, error) {
		return nil, errors.New("EnumWindows failed: access is denied")
	}
	inspector := win32CloseInspectorForTest(t, listWindows, failingCloseButtonPress(t))

	_, err := inspector.CloseWindow(context.Background(), "/project")

	assertPressNotStarted(t, err, true)
	if !strings.Contains(err.Error(), "EnumWindows failed: access is denied") {
		t.Fatalf("error = %v, want the listing failure", err)
	}
}

// Verifies a listing that runs out of time fails as not started, says why it stopped, and closes
// nothing.
func TestCloseWin32WindowReportsAStoppedListingAsNotStarted(t *testing.T) {
	listWindows := func(ctx context.Context, _ int) ([]win32Window, error) {
		<-ctx.Done()
		return nil, ctx.Err()
	}
	inspector := win32CloseInspectorForTest(t, listWindows, failingCloseButtonPress(t))
	inspector.timeout = 50 * time.Millisecond

	_, err := inspector.CloseWindow(context.Background(), "/project")

	assertPressNotStarted(t, err, true)
	if !strings.Contains(err.Error(), "reading Unity's windows did not finish within 50ms") {
		t.Fatalf("error = %v, want a timeout error", err)
	}
}

// Verifies that without a modal window, only the main window or a utility window whose owner is
// enabled, no dialog is found and nothing is closed, after listing the Unity process's windows.
func TestCloseWin32WindowFindsNoDialogAndClosesNothing(t *testing.T) {
	utility := win32Window{
		ClassName: "UnityContainerWndClass", Title: "Utility", Visible: true, Enabled: true,
		HasOwner: true, OwnerEnabled: true, CloseButton: win32CloseButtonAvailable,
	}
	var listedPID int
	listWindows := func(_ context.Context, pid int) ([]win32Window, error) {
		listedPID = pid
		return []win32Window{utility, win32EnabledMainWindow, win32InputMethodWindow}, nil
	}
	inspector := win32CloseInspectorForTest(t, listWindows, failingCloseButtonPress(t))

	got, err := inspector.CloseWindow(context.Background(), "/project")

	assertCloseResult(t, got, err, CloseResult{DialogFound: false})
	if listedPID != 4242 {
		t.Fatalf("listed process ID = %d, want 4242", listedPID)
	}
}

// Verifies a message box, which lists buttons, is refused untouched whatever its close button is,
// including when Windows did not say.
func TestCloseWin32WindowRefusesAMessageBox(t *testing.T) {
	for name, closeButton := range map[string]win32CloseButton{
		"available": win32CloseButtonAvailable,
		"missing":   win32CloseButtonMissing,
		"unknown":   win32CloseButtonUnknown,
	} {
		t.Run(name, func(t *testing.T) {
			windows := win32ProbeDialogWindows()
			windows[0].CloseButton = closeButton
			inspector := win32CloseInspectorForTest(t, listingWin32Windows(windows), failingCloseButtonPress(t))

			got, err := inspector.CloseWindow(context.Background(), "/project")

			want := CloseResult{DialogFound: true, Refusal: WindowCloseRefusedHasButtons, Dialog: win32PressProbeDialog}
			assertCloseResult(t, got, err, want)
		})
	}
}

// Verifies a dialog without buttons whose window has no close button is refused untouched.
func TestCloseWin32WindowRefusesWithoutACloseButton(t *testing.T) {
	modal := win32CloseProbeModalWindow()
	modal.CloseButton = win32CloseButtonMissing
	inspector := win32CloseInspectorForTest(
		t, listingWin32Windows([]win32Window{modal, win32DisabledMainWindow}), failingCloseButtonPress(t))

	got, err := inspector.CloseWindow(context.Background(), "/project")

	want := CloseResult{DialogFound: true, Refusal: WindowCloseRefusedNoCloseButton, Dialog: win32CloseProbeModalDialog}
	assertCloseResult(t, got, err, want)
}

// Verifies a dialog without buttons whose close button is disabled is refused untouched.
func TestCloseWin32WindowRefusesADisabledCloseButton(t *testing.T) {
	modal := win32CloseProbeModalWindow()
	modal.CloseButton = win32CloseButtonDisabled
	inspector := win32CloseInspectorForTest(
		t, listingWin32Windows([]win32Window{modal, win32DisabledMainWindow}), failingCloseButtonPress(t))

	got, err := inspector.CloseWindow(context.Background(), "/project")

	want := CloseResult{DialogFound: true, Refusal: WindowCloseRefusedCloseButtonDisabled, Dialog: win32CloseProbeModalDialog}
	assertCloseResult(t, got, err, want)
}

// Verifies a dialog without buttons whose close button Windows did not describe fails as not
// started, names the dialog, and is not closed.
func TestCloseWin32WindowDoesNotCloseWhenTheCloseButtonIsUnknown(t *testing.T) {
	modal := win32CloseProbeModalWindow()
	modal.CloseButton = win32CloseButtonUnknown
	inspector := win32CloseInspectorForTest(
		t, listingWin32Windows([]win32Window{modal, win32DisabledMainWindow}), failingCloseButtonPress(t))

	_, err := inspector.CloseWindow(context.Background(), "/project")

	assertPressNotStarted(t, err, true)
	if !strings.Contains(err.Error(), `the dialog "Probe modal" has a usable close button`) {
		t.Fatalf("error = %v, want it to name the dialog", err)
	}
}

// Verifies the frontmost modal Editor window without buttons is closed once, through its own
// handle, and the result is the dialog read before the close.
func TestCloseWin32WindowClosesTheFrontmostModalEditorWindow(t *testing.T) {
	var closed []win32CloseTargetResult
	inspector := win32CloseInspectorForTest(t,
		listingWin32Windows([]win32Window{win32CloseProbeModalWindow(), win32DisabledMainWindow}),
		recordingCloseButtonPress(&closed))

	got, err := inspector.CloseWindow(context.Background(), "/project")

	assertCloseResult(t, got, err, CloseResult{DialogFound: true, Closed: true, Dialog: win32CloseProbeModalDialog})
	if len(closed) != 1 || closed[0].DialogHandle != win32CloseProbeModalHandle {
		t.Fatalf("closed = %#v, want one close of handle %#x", closed, win32CloseProbeModalHandle)
	}
}

// Verifies a file picker, which lists no buttons uloop may press, is closed through its handle.
func TestCloseWin32WindowClosesAFilePicker(t *testing.T) {
	picker := win32FilePickerWindow("Probe save", win32FilePickerSaveButton)
	picker.Handle = 0x3000
	picker.CloseButton = win32CloseButtonAvailable
	var closed []win32CloseTargetResult
	inspector := win32CloseInspectorForTest(t,
		listingWin32Windows([]win32Window{picker, win32DisabledMainWindow}), recordingCloseButtonPress(&closed))

	got, err := inspector.CloseWindow(context.Background(), "/project")

	want := CloseResult{
		DialogFound: true,
		Closed:      true,
		Dialog:      Dialog{Title: "Probe save", Message: "File &name:", Buttons: []string{}},
	}
	assertCloseResult(t, got, err, want)
	if len(closed) != 1 || closed[0].DialogHandle != 0x3000 {
		t.Fatalf("closed = %#v, want one close of the picker", closed)
	}
}

// Verifies only the frontmost of two modal windows decides: a buttonless window in front is closed
// even with a message box behind it, and a message box in front is refused even with a buttonless
// window behind it.
func TestCloseWin32WindowLooksOnlyAtTheFrontmostDialog(t *testing.T) {
	messageBox := win32ProbeDialogWindows()[0]
	messageBox.CloseButton = win32CloseButtonAvailable
	t.Run("buttonless in front", func(t *testing.T) {
		var closed []win32CloseTargetResult
		inspector := win32CloseInspectorForTest(t,
			listingWin32Windows([]win32Window{win32CloseProbeModalWindow(), messageBox, win32DisabledMainWindow}),
			recordingCloseButtonPress(&closed))

		got, err := inspector.CloseWindow(context.Background(), "/project")

		assertCloseResult(t, got, err, CloseResult{DialogFound: true, Closed: true, Dialog: win32CloseProbeModalDialog})
		if len(closed) != 1 || closed[0].DialogHandle != win32CloseProbeModalHandle {
			t.Fatalf("closed = %#v, want one close of the frontmost window", closed)
		}
	})
	t.Run("message box in front", func(t *testing.T) {
		inspector := win32CloseInspectorForTest(t,
			listingWin32Windows([]win32Window{messageBox, win32CloseProbeModalWindow(), win32DisabledMainWindow}),
			failingCloseButtonPress(t))

		got, err := inspector.CloseWindow(context.Background(), "/project")

		want := CloseResult{DialogFound: true, Refusal: WindowCloseRefusedHasButtons, Dialog: win32PressProbeDialog}
		assertCloseResult(t, got, err, want)
	})
}

// Verifies a close that reports nothing was sent stays safe to retry and keeps its reason.
func TestCloseWin32WindowKeepsAnUnsentCloseNotStarted(t *testing.T) {
	closeWindow := func(context.Context, win32CloseTargetResult) error {
		return PressNotStartedError{Err: errors.New("the dialog's close button was removed or disabled before it was pressed")}
	}
	inspector := win32CloseInspectorForTest(t,
		listingWin32Windows([]win32Window{win32CloseProbeModalWindow(), win32DisabledMainWindow}), closeWindow)

	got, err := inspector.CloseWindow(context.Background(), "/project")

	assertPressNotStarted(t, err, true)
	if !strings.Contains(err.Error(), "removed or disabled before it was pressed") {
		t.Fatalf("error = %v, want the reason nothing was sent", err)
	}
	if !reflect.DeepEqual(got, CloseResult{}) {
		t.Fatalf("result = %#v, want the zero result", got)
	}
}

// Verifies a close the dialog did not answer is an error that does not claim nothing was sent,
// because the close may have reached the dialog.
func TestCloseWin32WindowReportsAnUnansweredCloseAsMaybeSent(t *testing.T) {
	closeWindow := func(context.Context, win32CloseTargetResult) error {
		return errors.New("the dialog did not answer the click, so the button may or may not have been pressed")
	}
	inspector := win32CloseInspectorForTest(t,
		listingWin32Windows([]win32Window{win32CloseProbeModalWindow(), win32DisabledMainWindow}), closeWindow)

	_, err := inspector.CloseWindow(context.Background(), "/project")

	assertPressNotStarted(t, err, false)
	if !strings.Contains(err.Error(), "may or may not have been pressed") {
		t.Fatalf("error = %v, want the close failure", err)
	}
}

// Verifies a close stopped by its time limit is worded as the stop, and keeps apart a close that
// sent nothing from one that may have been sent.
func TestCloseWin32WindowWordsAStoppedClose(t *testing.T) {
	for _, testCase := range []struct {
		name       string
		closeErr   error
		notStarted bool
		wantErr    string
	}{
		{
			name:       "nothing sent",
			closeErr:   PressNotStartedError{Err: errors.New("no time was left to press the close button")},
			notStarted: true,
			wantErr:    "the press did not start within 50ms",
		},
		{
			name:     "maybe sent",
			closeErr: errors.New("the dialog did not answer"),
			wantErr:  "the dialog did not answer the press within 50ms",
		},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			closeWindow := func(ctx context.Context, _ win32CloseTargetResult) error {
				<-ctx.Done()
				return testCase.closeErr
			}
			inspector := win32CloseInspectorForTest(t,
				listingWin32Windows([]win32Window{win32CloseProbeModalWindow(), win32DisabledMainWindow}), closeWindow)
			inspector.timeout = 50 * time.Millisecond

			_, err := inspector.CloseWindow(context.Background(), "/project")

			assertPressNotStarted(t, err, testCase.notStarted)
			if !strings.Contains(err.Error(), testCase.wantErr) {
				t.Fatalf("error = %v, want it to contain %q", err, testCase.wantErr)
			}
		})
	}
}

// Verifies the press and the close targets carry the thread that made the frontmost dialog, so the
// send can tell that its handle still names that dialog.
func TestWin32TargetsCarryTheDialogThread(t *testing.T) {
	windows := win32ProbeDialogWindows()
	windows[0].ThreadID = 7
	windows[1].ThreadID = 7
	modal := win32CloseProbeModalWindow()
	modal.ThreadID = 9
	main := win32DisabledMainWindow
	main.ThreadID = 9

	press := win32PressTarget(windows, "Later")
	closing := win32CloseTarget([]win32Window{modal, main})

	if press.DialogThreadID != 7 {
		t.Fatalf("press target thread = %d, want 7", press.DialogThreadID)
	}
	if closing.DialogThreadID != 9 {
		t.Fatalf("close target thread = %d, want 9", closing.DialogThreadID)
	}
}
