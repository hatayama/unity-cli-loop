package clicore

import (
	"context"
	"errors"
	"fmt"
	"strings"
	"testing"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityprocess/unitydialog"
)

func failedAnswer(message string) error {
	return dynamicCodeFailedAnswer{message: message}
}

// Verifies that a wait ends with the failed answer that comes 60 seconds after the first one with the same message, no
// sooner, although each answer names another file, and that the printed error has the message and the last reason.
func TestWaitForToolReadinessStopsAtAnAnswerThatStaysAFailure(t *testing.T) {
	wait := newReadinessDialogWait(func(elapsed time.Duration) error {
		return runReadinessProbes(func() error {
			return readDynamicCodeAnswer([]byte(fmt.Sprintf(
				`{"Success":false,"ErrorMessage":"Unexpected","Logs":["FileNotFoundException: %d.dll"]}`, int(elapsed.Seconds()))))
		})
	})

	err := waitForToolReadinessWithDeps(context.Background(), t.TempDir(), readinessDialogTestTimeout, wait.deps())

	// The first answer comes one second after the start.
	if waited := wait.clock.Sub(wait.startedAt); waited != 61*time.Second {
		t.Fatalf("the wait took %s, want 61s: %v", waited, err)
	}
	cliErr := clierrors.ClassifyError(err, clierrors.ErrorContext{Command: "launch"})
	if cause, _ := cliErr.Details["Cause"].(string); cliErr.ErrorCode != clierrors.ErrorCodeDynamicCodeUnavailable ||
		!strings.Contains(cause, "Unexpected: FileNotFoundException: 60.dll") {
		t.Fatalf("got %+v", cliErr)
	}
}

// Verifies that C# that ran once starts the 60 seconds again with the failure right after it, also in the round in which
// they would have been over.
func TestWaitForToolReadinessCountsAgainFromTheFailureAfterASuccess(t *testing.T) {
	wait := newReadinessDialogWait(func(elapsed time.Duration) error {
		probes := 0
		return runReadinessProbes(func() error {
			probes++
			if elapsed == 60*time.Second && probes == 1 {
				return nil
			}
			return failedAnswer("a file is missing")
		})
	})

	err := waitForToolReadinessWithDeps(context.Background(), t.TempDir(), readinessDialogTestTimeout, wait.deps())

	if waited := wait.clock.Sub(wait.startedAt); waited != 121*time.Second || !errors.As(err, new(DynamicCodeUnavailableError)) {
		t.Fatalf("the wait took %s, want 121s: %v", waited, err)
	}
}

// Verifies that the time a look for dialogs takes does not count: only answers show that Unity still fails.
func TestWaitForToolReadinessDoesNotCountTheLookAsAFailure(t *testing.T) {
	wait := newReadinessDialogWait(func(elapsed time.Duration) error {
		if elapsed >= 61*time.Second {
			return nil
		}
		return failedAnswer("a file is missing")
	})
	// The last look starts with the answer that comes 60 seconds after the start, 59 after the first answer.
	wait.schedule = DialogLookSchedule{FirstLookDelay: 60 * time.Second, LookGap: time.Hour}
	wait.lookTakes = 30 * time.Second

	if err := waitForToolReadinessWithDeps(context.Background(), t.TempDir(), readinessDialogTestTimeout, wait.deps()); err != nil {
		t.Fatalf("err = %v, want readiness", err)
	}
	if len(wait.lookElapsed) != 1 || wait.lookElapsed[0] != 60*time.Second {
		t.Fatalf("looks ran at %v, want one at 60s", wait.lookElapsed)
	}
}

// Verifies that what the look finds in the same round comes first: an open dialog, and a caller that gave up during it.
func TestWaitForToolReadinessPutsTheLookBeforeTheLastingFailure(t *testing.T) {
	cases := map[string]struct {
		dialogs []unitydialog.Dialog
		cancels bool
		want    func(error) bool
	}{
		"dialog": {
			dialogs: []unitydialog.Dialog{readinessTestDialog()},
			want:    func(err error) bool { return errors.As(err, new(ToolReadinessBlockedByDialogError)) },
		},
		"cancelled": {cancels: true, want: func(err error) bool { return errors.Is(err, context.Canceled) }},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			ctx, cancel := context.WithCancel(context.Background())
			defer cancel()
			wait := newReadinessDialogWait(func(time.Duration) error { return failedAnswer("a file is missing") }, testCase.dialogs...)
			wait.schedule = DialogLookSchedule{FirstLookDelay: 61 * time.Second, LookGap: time.Hour}
			deps := wait.deps()
			look := deps.findDialogs
			deps.findDialogs = func(lookContext context.Context) ([]unitydialog.Dialog, error) {
				if testCase.cancels {
					cancel()
				}
				return look(lookContext)
			}

			err := waitForToolReadinessWithDeps(ctx, t.TempDir(), readinessDialogTestTimeout, deps)

			if !testCase.want(err) || len(wait.lookElapsed) != 1 {
				t.Fatalf("err = %v after looks at %v", err, wait.lookElapsed)
			}
		})
	}
}

// Verifies that the 60 seconds start again whenever Unity ran the C# once, answers something else, or does not answer: each
// of these is a sign that it is still starting.
func TestWaitForToolReadinessKeepsWaitingWhileTheFailuresChange(t *testing.T) {
	cases := map[string]error{
		"no answer":      context.DeadlineExceeded,
		"other answer":   failedAnswer("the runtime restarts"),
		"server is gone": serverGoneProbe(0),
		"ran once":       dynamicCodeFailedAnswer{message: "a file is missing", ranBefore: true},
	}
	for name, interruption := range cases {
		t.Run(name, func(t *testing.T) {
			wait := newReadinessDialogWait(func(elapsed time.Duration) error {
				switch {
				case elapsed >= 115*time.Second:
					return nil
				case elapsed == 57*time.Second:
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

// Verifies that a failed answer says whether an earlier probe of the same sequence ran its C#.
func TestProbeSequenceTellsAFailureAfterASuccess(t *testing.T) {
	for failing := 0; failing < toolReadinessProbeCount; failing++ {
		probes := 0
		err := runReadinessProbes(func() error {
			probes++
			if probes == failing+1 {
				return failedAnswer("a file is missing")
			}
			return nil
		})

		var answer dynamicCodeFailedAnswer
		if !errors.As(err, &answer) || answer.ranBefore != (failing > 0) || probes != failing+1 {
			t.Fatalf("probe %d failed: got %+v after %d probes", failing, err, probes)
		}
	}
	if err := runReadinessProbes(func() error { return nil }); err != nil {
		t.Fatalf("no probe failed: %v", err)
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
	if strings.Contains(strings.Join(cliErr.NextActions, " "), "may have run") {
		t.Fatalf("launch sent no snippet of the caller: %v", cliErr.NextActions)
	}

	cliErr = clierrors.ClassifyError(err, clierrors.ErrorContext{Command: ExecuteDynamicCodeCommandName})

	if !strings.Contains(cliErr.NextActions[0], "may have run") {
		t.Fatalf("nothing says that the snippet may have run: %v", cliErr.NextActions)
	}
}
