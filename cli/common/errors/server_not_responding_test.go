package clierrors

import (
	"errors"
	"strings"
	"testing"
)

// Verifies the not-responding error appends its cause to the message and exposes
// the cause text only when a cause exists.
func TestUnityServerNotRespondingErrorDescribesCause(t *testing.T) {
	cases := []struct {
		name      string
		cause     error
		message   string
		causeText string
	}{
		{
			name:      "without cause",
			message:   "Unity is running but the Unity CLI Loop server is not responding",
			causeText: "",
		},
		{
			name:      "with cause",
			cause:     errors.New("i/o timeout"),
			message:   "Unity is running but the Unity CLI Loop server is not responding: i/o timeout",
			causeText: "i/o timeout",
		},
	}

	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			err := UnityServerNotRespondingError{Cause: testCase.cause}

			if err.Error() != testCase.message {
				t.Fatalf("unexpected Error(): %q", err.Error())
			}
			if err.causeText() != testCase.causeText {
				t.Fatalf("unexpected cause text: %q", err.causeText())
			}
			if err.Unwrap() != testCase.cause {
				t.Fatalf("expected Unwrap to return the cause, got %v", err.Unwrap())
			}
		})
	}
}

// Verifies both not-responding errors make the focus-window advice conditional on Unity having a window, since
// these errors do not know whether the Editor runs in batch mode, and no longer give it unconditionally.
func TestUnityServerNotRespondingErrorsMakeFocusAdviceConditionalOnWindow(t *testing.T) {
	const conditionalAdvice = "If a GUI Unity Editor appears stalled in the background, run `uloop focus-window`."
	const unconditionalAdvice = "Run `uloop focus-window` if Unity appears stalled in the background."
	notResponding := UnityServerNotRespondingError{ProjectRoot: "/project"}
	for _, testCase := range []struct {
		name     string
		cliError CLIError
	}{
		{name: "before dispatch", cliError: unityServerNotRespondingCLIError(notResponding, ErrorContext{})},
		{name: "after dispatch", cliError: unityServerNotRespondingAfterDispatchError(notResponding, ErrorContext{})},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			hasConditional := false
			for _, action := range testCase.cliError.NextActions {
				if action == unconditionalAdvice {
					t.Fatalf("NextActions still advise focus-window unconditionally: %#v", testCase.cliError.NextActions)
				}
				hasConditional = hasConditional || action == conditionalAdvice
			}
			if !hasConditional {
				t.Fatalf("NextActions = %#v, want %q", testCase.cliError.NextActions, conditionalAdvice)
			}
		})
	}
}

// Verifies the not-responding errors name a batch Unity another tool started and its process ID, and advise nothing that
// is refused for it or needs a window.
func TestUnityServerNotRespondingErrorsNameAForeignBatchEditor(t *testing.T) {
	notResponding := UnityServerNotRespondingError{ProjectRoot: "/project", ForeignBatchPid: 4321}
	for name, cliError := range map[string]CLIError{
		"before dispatch": unityServerNotRespondingCLIError(notResponding, ErrorContext{}),
		"after dispatch":  unityServerNotRespondingAfterDispatchError(notResponding, ErrorContext{}),
	} {
		t.Run(name, func(t *testing.T) {
			if !strings.Contains(cliError.Message, "in batch mode, started by another tool (PID 4321)") {
				t.Errorf("Message = %q", cliError.Message)
			}
			if cliError.Details["ProcessId"] != 4321 {
				t.Errorf("Details = %#v, want ProcessId 4321", cliError.Details)
			}
			actions := strings.Join(cliError.NextActions, "\n")
			for _, unwanted := range []string{"focus-window", "--restart"} {
				if strings.Contains(actions, unwanted) {
					t.Errorf("NextActions advise %s: %s", unwanted, actions)
				}
			}
		})
	}
}
