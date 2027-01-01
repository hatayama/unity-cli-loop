package clicore

import (
	"context"
	"errors"
	"strings"
	"testing"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
)

func failedAnswer(message string) error {
	return dynamicCodeFailedAnswer{message: message}
}

// Verifies that a wait ends once Unity has given the same failed answer for a minute, long before its timeout, with that
// answer in the error, and that it does not end sooner.
func TestWaitForToolReadinessStopsAtAnAnswerThatStaysAFailure(t *testing.T) {
	wait := newReadinessDialogWait(func(time.Duration) error { return failedAnswer("a file is missing") })

	err := waitForToolReadinessWithDeps(context.Background(), t.TempDir(), readinessDialogTestTimeout, wait.deps())

	var unavailable DynamicCodeUnavailableError
	if !errors.As(err, &unavailable) || !strings.Contains(err.Error(), "a file is missing") {
		t.Fatalf("err = %v, want DynamicCodeUnavailableError with the answer", err)
	}
	if waited := wait.clock.Sub(wait.startedAt); waited < dynamicCodeFailurePatience || waited > dynamicCodeFailurePatience+2*time.Second {
		t.Fatalf("the wait took %s, want about %s", waited, dynamicCodeFailurePatience)
	}
}

// Verifies that the minute starts again whenever Unity answers something else or not at all: each of these is a sign that
// it is still starting.
func TestWaitForToolReadinessKeepsWaitingWhileTheFailuresChange(t *testing.T) {
	cases := map[string]error{
		"no answer":      context.DeadlineExceeded,
		"other answer":   failedAnswer("the runtime restarts"),
		"server is gone": serverGoneProbe(0),
	}
	for name, interruption := range cases {
		t.Run(name, func(t *testing.T) {
			wait := newReadinessDialogWait(func(elapsed time.Duration) error {
				switch {
				case elapsed >= 2*dynamicCodeFailurePatience-5*time.Second:
					return nil
				case elapsed == dynamicCodeFailurePatience-3*time.Second:
					return interruption
				default:
					return failedAnswer("a file is missing")
				}
			})

			if err := waitForToolReadinessWithDeps(context.Background(), t.TempDir(), readinessDialogTestTimeout, wait.deps()); err != nil {
				t.Fatalf("err = %v, want readiness", err)
			}
		})
	}
}

// Verifies what of Unity's answer the error tells: the message, and the one line that says why.
func TestReadDynamicCodeAnswer(t *testing.T) {
	cases := map[string]struct {
		answer string
		want   string
	}{
		"success":         {answer: `{"Success":true}`},
		"exception":       {answer: `{"Success":false,"ErrorMessage":"Unexpected","Logs":["FileNotFoundException: a.dll\n  at A.B()","Exception: a.dll"]}`, want: "Unexpected: FileNotFoundException: a.dll"},
		"compiler error":  {answer: `{"Success":false,"ErrorMessage":"Compilation error","Logs":["a hint"],"CompilationErrors":[{"Message":"CS0012: no mscorlib"}]}`, want: "Compilation error: CS0012: no mscorlib"},
		"nothing to add":  {answer: `{"Success":false,"ErrorMessage":"Restarting","Logs":["Restarting"]}`, want: "Restarting"},
		"without a log":   {answer: `{"Success":false,"ErrorMessage":"Cancelled"}`, want: "Cancelled"},
		"without message": {answer: `{"Success":false}`, want: "no reason given"},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			err := readDynamicCodeAnswer([]byte(testCase.answer))
			if testCase.want == "" {
				if err != nil {
					t.Fatalf("err = %v, want none", err)
				}
				return
			}
			var failed dynamicCodeFailedAnswer
			if !errors.As(err, &failed) || !strings.HasSuffix(err.Error(), ": "+testCase.want) {
				t.Fatalf("err = %v, want %q", err, testCase.want)
			}
		})
	}
	if err := readDynamicCodeAnswer([]byte("no JSON")); err == nil || errors.As(err, new(dynamicCodeFailedAnswer)) {
		t.Fatalf("an answer that cannot be read: %v", err)
	}
}

// Verifies that the error a command prints has a code of its own, repeats Unity's answer, and does not invite a retry:
// after execute-dynamic-code, the snippet has run already.
func TestDynamicCodeUnavailableErrorAsACommandPrintsIt(t *testing.T) {
	err := DynamicCodeUnavailableError{ProjectRoot: "<PROJECT_ROOT>", Answer: failedAnswer("a file is missing")}

	cliErr := clierrors.ClassifyError(err, clierrors.ErrorContext{Command: "launch"})

	if cliErr.ErrorCode != clierrors.ErrorCodeDynamicCodeUnavailable || cliErr.Retryable || cliErr.SafeToRetry ||
		cliErr.ProjectRoot != "<PROJECT_ROOT>" || cliErr.Command != "launch" || len(cliErr.NextActions) == 0 {
		t.Fatalf("got %+v", cliErr)
	}
	if cause, _ := cliErr.Details["Cause"].(string); !strings.Contains(cause, "a file is missing") {
		t.Fatalf("Details = %v", cliErr.Details)
	}
}
