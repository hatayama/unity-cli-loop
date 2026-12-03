package projectrunner

import (
	"context"
	"errors"
	"reflect"
	"strings"
	"testing"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/unityprocess/unitydialog"
)

var dialogTestButtonless = statusDialog{Title: "Probe modal", Message: "Body text", Buttons: []string{}}

var closeWindowArgs = []string{"--close-window"}

func closedFake() *fakeDialogCommand {
	return &fakeDialogCommand{
		canPress:    true,
		closeResult: unitydialog.CloseResult{DialogFound: true, Closed: true, Dialog: dialogTestButtonless},
	}
}

// refusedFake answers the close with refusal and fails the test if anything looks again afterwards.
func refusedFake(refusal unitydialog.WindowCloseRefusal, dialog statusDialog) *fakeDialogCommand {
	return &fakeDialogCommand{
		canPress:    true,
		closeResult: unitydialog.CloseResult{DialogFound: true, Refusal: refusal, Dialog: dialog},
	}
}

func assertClosedDialogOutput(t *testing.T, output map[string]any) {
	t.Helper()
	if output["Success"] != true || output["ClosedWindow"] != true {
		t.Fatalf("output must say the window was closed: %#v", output)
	}
	if _, ok := output["Pressed"]; ok {
		t.Fatalf("output must not carry Pressed: %#v", output)
	}
	assertDialogJSON(t, output["Title"], dialogTestButtonless.Title)
	assertDialogJSON(t, output["Message"], dialogTestButtonless.Message)
	assertDialogJSON(t, output["Buttons"], dialogTestButtonless.Buttons)
}

func assertNothingLookedAgain(t *testing.T, fake *fakeDialogCommand) {
	t.Helper()
	if fake.lookCalls != 0 || fake.pressCalls != 0 {
		t.Fatalf("look and press must not run: look=%d press=%d", fake.lookCalls, fake.pressCalls)
	}
}

// Verifies the argument rules of --close-window: it takes no value, appears at most once, cannot be
// combined with --label, and rejects extra arguments, all without touching a dialog.
func TestRunPressDialogButtonCloseWindowArguments(t *testing.T) {
	for _, testCase := range []struct {
		name        string
		args        []string
		wantMessage string
	}{
		{name: "with a value", args: []string{"--close-window=yes"}, wantMessage: "--close-window takes no value"},
		{name: "twice", args: []string{"--close-window", "--close-window"}, wantMessage: "--close-window can be given only once"},
		{
			name:        "label then close window",
			args:        []string{"--label", "OK", "--close-window"},
			wantMessage: "press-dialog-button takes either --label or --close-window, not both",
		},
		{
			name:        "close window then label",
			args:        []string{"--close-window", "--label", "OK"},
			wantMessage: "press-dialog-button takes either --label or --close-window, not both",
		},
		{name: "extra argument", args: []string{"--close-window", "extra"}, wantMessage: "press-dialog-button does not accept extra"},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			fake := closedFake()

			got := decodeDialogError(t, runPressDialogButtonForTest(context.Background(), testCase.args, fake),
				expectedDialogFailure{code: clierrors.ErrorCodeInvalidArgument, retryable: false, safeToRetry: false})

			if got.Message != testCase.wantMessage {
				t.Fatalf("Message = %q, want %q", got.Message, testCase.wantMessage)
			}
			if fake.pressCalls != 0 || fake.closeCalls != 0 || fake.lookCalls != 0 {
				t.Fatalf("nothing may run: press=%d close=%d look=%d", fake.pressCalls, fake.closeCalls, fake.lookCalls)
			}
		})
	}
}

// Verifies --close-window where uloop cannot press is DIALOG_NOT_ANSWERABLE before trying to close.
func TestCloseDialogWindowWhereUloopCannotPress(t *testing.T) {
	fake := closedFake()
	fake.canPress = false

	assertDialogFailure(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake),
		expectedDialogFailure{code: clierrors.ErrorCodeDialogNotAnswerable, retryable: false, safeToRetry: true})

	if fake.closeCalls != 0 || fake.lookCalls != 0 {
		t.Fatalf("close and look must not run: close=%d look=%d", fake.closeCalls, fake.lookCalls)
	}
}

// Verifies a close that failed before anything was clicked is DIALOG_ANSWER_FAILED that is safe to
// retry.
func TestCloseDialogWindowNotStartedIsSafeToRetry(t *testing.T) {
	fake := &fakeDialogCommand{
		canPress: true,
		closeErr: unitydialog.PressNotStartedError{Err: errors.New("the dialog closed before its close button was pressed")},
	}

	got := decodeDialogError(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake),
		expectedDialogFailure{code: clierrors.ErrorCodeDialogAnswerFailed, retryable: false, safeToRetry: true})

	if !strings.Contains(got.Message, "the dialog closed before its close button was pressed") {
		t.Fatalf("Message must carry the cause: %q", got.Message)
	}
	assertNothingLookedAgain(t, fake)
}

// Verifies a close that failed after osascript started is DIALOG_ANSWER_FAILED that is not safe to
// retry, since the click may have landed.
func TestCloseDialogWindowFailureAfterStartIsNotSafeToRetry(t *testing.T) {
	fake := &fakeDialogCommand{canPress: true, closeErr: errors.New("osascript did not answer within 5s")}

	got := decodeDialogError(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake),
		expectedDialogFailure{code: clierrors.ErrorCodeDialogAnswerFailed, retryable: false, safeToRetry: false})

	if !strings.Contains(got.Message, "osascript did not answer within 5s") {
		t.Fatalf("Message must carry the cause: %q", got.Message)
	}
	assertNothingLookedAgain(t, fake)
}

// Verifies --close-window with no modal dialog open is DIALOG_NOT_OPEN.
func TestCloseDialogWindowWithNoDialog(t *testing.T) {
	fake := &fakeDialogCommand{canPress: true, closeResult: unitydialog.CloseResult{DialogFound: false}}

	assertDialogFailure(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake),
		expectedDialogFailure{code: clierrors.ErrorCodeDialogNotOpen, retryable: false, safeToRetry: true})

	assertNothingLookedAgain(t, fake)
}

// Verifies a dialog that lists buttons is refused as DIALOG_HAS_BUTTONS with the labels in Details
// and a hint to press one by label, and nothing looks again.
func TestCloseDialogWindowRefusesADialogWithButtons(t *testing.T) {
	fake := refusedFake(unitydialog.WindowCloseRefusedHasButtons, dialogTestPressed)

	got := decodeDialogError(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake),
		expectedDialogFailure{code: clierrors.ErrorCodeDialogHasButtons, retryable: false, safeToRetry: true})

	buttons, ok := got.Details["Buttons"].([]any)
	if !ok || !reflect.DeepEqual(buttons, []any{"Yes", "No", "Later"}) {
		t.Fatalf("Details.Buttons = %#v, want the dialog's labels", got.Details["Buttons"])
	}
	if len(got.NextActions) == 0 || !strings.Contains(got.NextActions[0], "--label") {
		t.Fatalf("NextActions must point to --label: %#v", got.NextActions)
	}
	if !strings.Contains(got.Message, dialogTestPressed.Title) {
		t.Fatalf("Message must name the dialog: %q", got.Message)
	}
	assertNothingLookedAgain(t, fake)
}

// Verifies a buttonless dialog whose window has no close button is DIALOG_NOT_ANSWERABLE, and
// nothing looks again.
func TestCloseDialogWindowWithoutCloseButton(t *testing.T) {
	fake := refusedFake(unitydialog.WindowCloseRefusedNoCloseButton, dialogTestButtonless)

	got := decodeDialogError(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake),
		expectedDialogFailure{code: clierrors.ErrorCodeDialogNotAnswerable, retryable: false, safeToRetry: true})

	if !strings.Contains(got.Message, "has no close button") {
		t.Fatalf("Message = %q, want it to say there is no close button", got.Message)
	}
	assertNothingLookedAgain(t, fake)
}

// Verifies a buttonless dialog whose close button is disabled is DIALOG_NOT_ANSWERABLE, and nothing
// looks again.
func TestCloseDialogWindowWithDisabledCloseButton(t *testing.T) {
	fake := refusedFake(unitydialog.WindowCloseRefusedCloseButtonDisabled, dialogTestButtonless)

	got := decodeDialogError(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake),
		expectedDialogFailure{code: clierrors.ErrorCodeDialogNotAnswerable, retryable: false, safeToRetry: true})

	if !strings.Contains(got.Message, "close button is disabled") {
		t.Fatalf("Message = %q, want it to say the close button is disabled", got.Message)
	}
	assertNothingLookedAgain(t, fake)
}

// Verifies a dialog with another Unity window in front of it is DIALOG_NOT_ANSWERABLE naming both
// windows, asks the user to answer in Unity instead of suggesting --close-window again, and nothing
// looks again.
func TestCloseDialogWindowRefusesADialogBehindAnotherWindow(t *testing.T) {
	for _, testCase := range []struct {
		frontTitle  string
		wantMessage string
	}{
		{
			frontTitle:  "Inner modal",
			wantMessage: `Another Unity window ("Inner modal") is in front of the dialog "` + dialogTestButtonless.Title + `", so uloop did not close it.`,
		},
		{
			frontTitle:  "",
			wantMessage: `Another Unity window is in front of the dialog "` + dialogTestButtonless.Title + `", so uloop did not close it.`,
		},
	} {
		t.Run(testCase.frontTitle, func(t *testing.T) {
			fake := refusedFake(unitydialog.WindowCloseRefusedNotInFront, dialogTestButtonless)
			fake.closeResult.FrontWindowTitle = testCase.frontTitle

			got := decodeDialogError(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake),
				expectedDialogFailure{code: clierrors.ErrorCodeDialogNotAnswerable, retryable: false, safeToRetry: true})

			if got.Message != testCase.wantMessage {
				t.Fatalf("Message = %q, want %q", got.Message, testCase.wantMessage)
			}
			if !reflect.DeepEqual(got.NextActions, []string{"Ask the user to answer the dialog in Unity."}) {
				t.Fatalf("NextActions = %#v, want only the request to answer in Unity", got.NextActions)
			}
			assertNothingLookedAgain(t, fake)
		})
	}
}

// Verifies a closed window that is gone at the first recheck prints ClosedWindow with the dialog it
// read, without NextDialogs and without pressing a button.
func TestCloseDialogWindowSucceeds(t *testing.T) {
	fake := closedFake()

	output := decodeDialogOutput(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake))

	assertClosedDialogOutput(t, output)
	if _, ok := output["NextDialogs"]; ok {
		t.Fatalf("NextDialogs must be left out when no dialog follows: %#v", output)
	}
	if fake.closeCalls != 1 || fake.pressCalls != 0 || fake.lookCalls != 1 {
		t.Fatalf("calls: close=%d press=%d look=%d, want 1, 0, 1", fake.closeCalls, fake.pressCalls, fake.lookCalls)
	}
}

// Verifies a different dialog open after the window closed is reported in NextDialogs.
func TestCloseDialogWindowReportsNextDialogs(t *testing.T) {
	fake := closedFake()
	fake.looks = []dialogLookAnswer{{dialogs: []statusDialog{dialogTestFollowing}}}

	output := decodeDialogOutput(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake))

	assertClosedDialogOutput(t, output)
	assertDialogJSON(t, output["NextDialogs"], []statusDialog{dialogTestFollowing})
}

// Verifies a closed window that is still open after every recheck is DIALOG_ANSWER_FAILED that is
// not safe to retry.
func TestCloseDialogWindowStillOpen(t *testing.T) {
	fake := closedFake()
	fake.looks = []dialogLookAnswer{{dialogs: []statusDialog{dialogTestButtonless}}}

	got := decodeDialogError(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake),
		expectedDialogFailure{code: clierrors.ErrorCodeDialogAnswerFailed, retryable: false, safeToRetry: false})

	if !strings.Contains(got.Message, "still open") {
		t.Fatalf("Message = %q, want it to say the dialog is still open", got.Message)
	}
	if fake.lookCalls != dialogTestRecheckCount {
		t.Fatalf("look ran %d times, want %d", fake.lookCalls, dialogTestRecheckCount)
	}
}

// Verifies a recheck that fails after the click still reports the window as closed, without
// NextDialogs.
func TestCloseDialogWindowLookFailsAfterClose(t *testing.T) {
	fake := closedFake()
	fake.looks = []dialogLookAnswer{{err: errors.New("osascript could not read Unity's windows")}}

	output := decodeDialogOutput(t, runPressDialogButtonForTest(context.Background(), closeWindowArgs, fake))

	assertClosedDialogOutput(t, output)
	if _, ok := output["NextDialogs"]; ok {
		t.Fatalf("NextDialogs must be left out when the recheck failed: %#v", output)
	}
}
