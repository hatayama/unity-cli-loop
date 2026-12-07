package clicore

import (
	"reflect"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/unityprocess/unitydialog"
)

const guidanceTestClosedNextAction = "Run uloop status once the dialog is closed."

// Verifies which guidance DialogAnswerNextActions picks: ask the user where uloop cannot answer or
// sees no dialog, press by label when the frontmost dialog lists Buttons, and close the window when
// it lists none. The closed step always comes last.
func TestDialogAnswerNextActions(t *testing.T) {
	withButtons := unitydialog.Dialog{Title: "Probe title", Buttons: []string{"OK", "Cancel"}}
	withoutButtons := unitydialog.Dialog{Title: "Probe modal", Buttons: []string{}}
	askTheUser := []string{
		"uloop cannot press a button in this dialog. Show the user its Title and Message and ask them to answer it in Unity.",
		guidanceTestClosedNextAction,
	}
	for _, testCase := range []struct {
		name        string
		dialogs     []unitydialog.Dialog
		canAnswer   bool
		wantFirst   string
		wantLength  int
		wantExactly []string
	}{
		{name: "cannot answer", dialogs: []unitydialog.Dialog{withButtons}, canAnswer: false, wantExactly: askTheUser},
		{name: "cannot answer without buttons", dialogs: []unitydialog.Dialog{withoutButtons}, canAnswer: false, wantExactly: askTheUser},
		{name: "no dialogs", dialogs: nil, canAnswer: true, wantExactly: askTheUser},
		{name: "empty dialogs", dialogs: []unitydialog.Dialog{}, canAnswer: true, wantExactly: askTheUser},
		{name: "buttons", dialogs: []unitydialog.Dialog{withButtons}, canAnswer: true, wantFirst: "uloop press-dialog-button --label", wantLength: 3},
		{
			name:      "no buttons",
			dialogs:   []unitydialog.Dialog{withoutButtons, withButtons},
			canAnswer: true,
			wantExactly: []string{
				"uloop cannot read this dialog's buttons. Closing its window with uloop press-dialog-button --close-window " +
					"does what the window's close button does, which usually cancels the dialog.",
				"Close it only when cancelling fits what the user asked for and loses no work; " +
					"otherwise show the user its Title and ask them to answer it in Unity.",
				guidanceTestClosedNextAction,
			},
		},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			got := DialogAnswerNextActions(testCase.dialogs, testCase.canAnswer, guidanceTestClosedNextAction)

			if testCase.wantExactly != nil {
				if !reflect.DeepEqual(got, testCase.wantExactly) {
					t.Fatalf("NextActions = %q, want %q", got, testCase.wantExactly)
				}
				return
			}
			if len(got) != testCase.wantLength || !strings.Contains(got[0], testCase.wantFirst) {
				t.Fatalf("NextActions = %q, want %d steps starting with %q", got, testCase.wantLength, testCase.wantFirst)
			}
			if got[len(got)-1] != guidanceTestClosedNextAction {
				t.Fatalf("last step = %q, want the closed step", got[len(got)-1])
			}
		})
	}
}

// Verifies the ask-the-user guidance does not offer --close-window, which only fits where uloop can
// close the window.
func TestUnanswerableDialogNextActionsDoNotOfferCloseWindow(t *testing.T) {
	for _, step := range unanswerableDialogNextActions(guidanceTestClosedNextAction) {
		if strings.Contains(step, "--close-window") {
			t.Fatalf("step %q must not offer --close-window", step)
		}
	}
}
