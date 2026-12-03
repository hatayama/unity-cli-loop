package unitydialog

import (
	"context"
	"errors"
	"reflect"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// Close output for a modal Editor window whose buttons the OS cannot name, after its close button
// was clicked: the values are the ones read before the click.
const accessibilityClosedOutput = `{"processFound":true,"dialogFound":true,"closed":true,"refusal":"","closeTargetGone":false,"windowTitle":"Probe modal","texts":["Probe modal","Body text"],"buttons":[null,null,null]}`

var accessibilityCloseProbeDialog = Dialog{Title: "Probe modal", Message: "Body text", Buttons: []string{}}

func assertCloseResult(t *testing.T, got CloseResult, err error, want CloseResult) {
	t.Helper()
	if err != nil {
		t.Fatalf("unexpected error: %v", err)
	}
	if !reflect.DeepEqual(got, want) {
		t.Fatalf("result = %#v, want %#v", got, want)
	}
}

// Verifies the close script's JSON maps to each result the contract allows: denied Accessibility, a
// read Unity did not answer, no process, no dialog, each refusal, a target gone before the press, a
// press whose outcome is unknown, and a closed window.
func TestCloseResultFromOutput(t *testing.T) {
	cases := []struct {
		name       string
		output     string
		want       CloseResult
		notStarted bool
		// plainErr expects an error that does not claim nothing was pressed.
		plainErr bool
		// wantErr, when set, must be part of the error text.
		wantErr string
	}{
		{
			name:       "accessibility denied",
			output:     `{"accessibilityDenied":true,"processFound":false}`,
			notStarted: true,
			wantErr:    "Accessibility",
		},
		{
			name:       "accessibility api disabled",
			output:     `{"processFound":true,"axError":-25211,"axStep":"windows"}`,
			notStarted: true,
			wantErr:    "Accessibility",
		},
		{
			name:       "screen locked",
			output:     `{"screenLocked":true,"processFound":false}`,
			notStarted: true,
			wantErr:    "screen is locked",
		},
		{
			name:       "window read as the application",
			output:     `{"processFound":true,"unreadableWindowRole":"AXApplication"}`,
			notStarted: true,
			wantErr:    `role "AXApplication"`,
		},
		{
			name:       "read not answered",
			output:     `{"processFound":true,"axError":-25204,"axStep":"windows"}`,
			notStarted: true,
			wantErr:    "AXError -25204 while reading windows",
		},
		{
			name:       "process not listed",
			output:     `{"processFound":false}`,
			notStarted: true,
			wantErr:    "not running as an application",
		},
		{
			name:     "press not answered",
			output:   `{"processFound":true,"dialogFound":true,"closed":false,"refusal":"","closeTargetGone":false,"pressError":-25204,"windowTitle":"T","texts":[],"buttons":[null]}`,
			plainErr: true,
			wantErr:  "returned AXError -25204",
		},
		{
			name:   "no dialog",
			output: `{"processFound":true,"dialogFound":false}`,
			want:   CloseResult{DialogFound: false},
		},
		{
			name:   "dialog with named buttons",
			output: `{"processFound":true,"dialogFound":true,"closed":false,"refusal":"hasButtons","closeTargetGone":false,"windowTitle":"","texts":["Probe title","Body text"],"buttons":["OK","Cancel"]}`,
			want: CloseResult{
				DialogFound: true,
				Refusal:     WindowCloseRefusedHasButtons,
				Dialog:      Dialog{Title: "Probe title", Message: "Body text", Buttons: []string{"OK", "Cancel"}},
			},
		},
		{
			name:   "no close button",
			output: `{"processFound":true,"dialogFound":true,"closed":false,"refusal":"noCloseButton","closeTargetGone":false,"windowTitle":"Probe modal","texts":["Body text"],"buttons":[]}`,
			want: CloseResult{
				DialogFound: true,
				Refusal:     WindowCloseRefusedNoCloseButton,
				Dialog:      accessibilityCloseProbeDialog,
			},
		},
		{
			name:   "close button disabled",
			output: `{"processFound":true,"dialogFound":true,"closed":false,"refusal":"closeButtonDisabled","closeTargetGone":false,"windowTitle":"Probe modal","texts":["Body text"],"buttons":[null]}`,
			want: CloseResult{
				DialogFound: true,
				Refusal:     WindowCloseRefusedCloseButtonDisabled,
				Dialog:      accessibilityCloseProbeDialog,
			},
		},
		{
			name:   "another window in front of a buttonless dialog",
			output: `{"processFound":true,"dialogFound":true,"closed":false,"refusal":"notInFront","closeTargetGone":false,"frontWindowTitle":"Inner modal","windowTitle":"Probe modal","texts":["Body text"],"buttons":[]}`,
			want: CloseResult{
				DialogFound:      true,
				Refusal:          WindowCloseRefusedNotInFront,
				Dialog:           accessibilityCloseProbeDialog,
				FrontWindowTitle: "Inner modal",
			},
		},
		{
			name:   "notInFront refusal for a dialog with named buttons and an empty front title",
			output: `{"processFound":true,"dialogFound":true,"closed":false,"refusal":"notInFront","closeTargetGone":false,"frontWindowTitle":"","windowTitle":"","texts":["Probe title","Body text"],"buttons":["OK","Cancel"]}`,
			want: CloseResult{
				DialogFound: true,
				Refusal:     WindowCloseRefusedNotInFront,
				Dialog:      Dialog{Title: "Probe title", Message: "Body text", Buttons: []string{"OK", "Cancel"}},
			},
		},
		{
			name:   "a front window title with another refusal is dropped",
			output: `{"processFound":true,"dialogFound":true,"closed":false,"refusal":"noCloseButton","closeTargetGone":false,"frontWindowTitle":"Inner modal","windowTitle":"Probe modal","texts":["Body text"],"buttons":[]}`,
			want: CloseResult{
				DialogFound: true,
				Refusal:     WindowCloseRefusedNoCloseButton,
				Dialog:      accessibilityCloseProbeDialog,
			},
		},
		{
			name:       "close target gone",
			output:     `{"processFound":true,"dialogFound":true,"closed":false,"refusal":"","closeTargetGone":true,"windowTitle":"Probe modal","texts":[],"buttons":[null]}`,
			notStarted: true,
		},
		{
			name:   "closed",
			output: accessibilityClosedOutput,
			want:   CloseResult{DialogFound: true, Closed: true, Dialog: accessibilityCloseProbeDialog},
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			got, err := closeResultFromAccessibilityOutput([]byte(testCase.output))

			if testCase.notStarted || testCase.plainErr {
				assertPressNotStarted(t, err, testCase.notStarted)
				if !strings.Contains(err.Error(), testCase.wantErr) {
					t.Fatalf("error = %q, want it to contain %q", err.Error(), testCase.wantErr)
				}
				return
			}
			assertCloseResult(t, got, err, testCase.want)
		})
	}
}

// Verifies output that breaks the contract is an error that does not claim nothing was clicked:
// closed together with a refusal, neither closed nor refused, an unknown refusal, and non-JSON.
func TestCloseResultFromOutputRejectsContractViolations(t *testing.T) {
	outputs := map[string]string{
		"contract violation closed with refusal": `{"processFound":true,"dialogFound":true,"closed":true,"refusal":"hasButtons","windowTitle":"Probe modal","texts":[],"buttons":[]}`,
		"contract violation neither":             `{"processFound":true,"dialogFound":true,"closed":false,"refusal":"","windowTitle":"Probe modal","texts":[],"buttons":[]}`,
		"contract violation unknown refusal":     `{"processFound":true,"dialogFound":true,"closed":false,"refusal":"sideways","windowTitle":"Probe modal","texts":[],"buttons":[]}`,
		"contract violation output is not JSON":  `execution error`,
	}
	for name, output := range outputs {
		t.Run(name, func(t *testing.T) {
			got, err := closeResultFromAccessibilityOutput([]byte(output))

			assertPressNotStarted(t, err, false)
			if !strings.Contains(err.Error(), "unreadable osascript output") {
				t.Fatalf("error = %v, want an unreadable output error", err)
			}
			if !reflect.DeepEqual(got, CloseResult{}) {
				t.Fatalf("result = %#v, want the zero result", got)
			}
		})
	}
}

// Verifies close runs the close script through osascript with the Unity process ID only.
func TestCloseWindowRunsCloseScriptWithPid(t *testing.T) {
	var gotArgs []string
	command := func(_ context.Context, name string, args ...string) ([]byte, error) {
		gotArgs = append([]string{name}, args...)
		return []byte(accessibilityClosedOutput), nil
	}
	inspector := dialogInspectorForTest(t, "darwin", unityProcessWithPID(4242), command)

	got, err := inspector.CloseWindow(context.Background(), "/project")

	assertCloseResult(t, got, err, CloseResult{DialogFound: true, Closed: true, Dialog: accessibilityCloseProbeDialog})
	want := []string{"osascript", "-l", "JavaScript", "-e", accessibilityCloseScript, "4242"}
	if !reflect.DeepEqual(gotArgs, want) {
		t.Fatalf("command = %q, want %q", gotArgs, want)
	}
}

// Verifies closing outside macOS and Windows fails as not started, without a process lookup or a
// command.
func TestCloseWindowOnUnsupportedOSDoesNotStartOsascript(t *testing.T) {
	inspector := dialogInspectorForTest(t, "linux", failingProcessLookup(t), failingCommand(t))

	_, err := inspector.CloseWindow(context.Background(), "/project")

	assertPressNotStarted(t, err, true)
}

// Verifies closing fails as not started, without osascript or a window listing, when the Unity
// process cannot be found, on macOS and on Windows.
func TestCloseWindowFailsWithoutStartingWhenUnityIsNotFound(t *testing.T) {
	lookups := map[string]func(context.Context, string) (*unityprocess.UnityProcess, error){
		"lookup fails": func(context.Context, string) (*unityprocess.UnityProcess, error) {
			return nil, errors.New("ps refused")
		},
		"not running": func(context.Context, string) (*unityprocess.UnityProcess, error) {
			return nil, nil
		},
	}
	for name, lookup := range lookups {
		t.Run(name, func(t *testing.T) {
			inspector := dialogInspectorForTest(t, "darwin", lookup, failingCommand(t))

			_, err := inspector.CloseWindow(context.Background(), "/project")

			assertPressNotStarted(t, err, true)
		})
		t.Run(name+" on windows", func(t *testing.T) {
			inspector := win32DialogInspectorForTest(t, lookup, failingWindowList(t))

			_, err := inspector.CloseWindow(context.Background(), "/project")

			assertPressNotStarted(t, err, true)
		})
	}
}

// Verifies a failing osascript is an error with its text that does not claim nothing was clicked,
// because the script may have thrown after its click.
func TestCloseWindowOsascriptFailureIsNotANotStartedPress(t *testing.T) {
	command := func(context.Context, string, ...string) ([]byte, error) {
		return nil, errors.New("exit status 1: execution error (-10000)")
	}
	inspector := dialogInspectorForTest(t, "darwin", unityProcessWithPID(4242), command)

	_, err := inspector.CloseWindow(context.Background(), "/project")

	assertPressNotStarted(t, err, false)
	if !strings.Contains(err.Error(), "execution error (-10000)") {
		t.Fatalf("error = %v, want the osascript error text", err)
	}
}

// Verifies a timed-out or cancelled osascript each produce an error that says which, and neither
// claims nothing was clicked.
func TestCloseWindowReportsTimeoutAndCancellation(t *testing.T) {
	t.Run("times out", func(t *testing.T) {
		command := func(ctx context.Context, _ string, _ ...string) ([]byte, error) {
			<-ctx.Done()
			return nil, errors.New("signal: killed")
		}
		inspector := dialogInspectorForTest(t, "darwin", unityProcessWithPID(4242), command)
		inspector.timeout = 50 * time.Millisecond

		_, err := inspector.CloseWindow(context.Background(), "/project")

		if err == nil || !strings.Contains(err.Error(), "did not answer within 50ms") {
			t.Fatalf("error = %v, want a timeout error", err)
		}
		assertPressNotStarted(t, err, false)
	})
	t.Run("cancelled", func(t *testing.T) {
		ctx, cancel := context.WithCancel(context.Background())
		command := func(context.Context, string, ...string) ([]byte, error) {
			cancel()
			return nil, errors.New("signal: killed")
		}
		inspector := dialogInspectorForTest(t, "darwin", unityProcessWithPID(4242), command)

		_, err := inspector.CloseWindow(ctx, "/project")

		if !errors.Is(err, context.Canceled) || strings.Contains(err.Error(), "did not answer") {
			t.Fatalf("error = %v, want a cancellation", err)
		}
		assertPressNotStarted(t, err, false)
	})
}
