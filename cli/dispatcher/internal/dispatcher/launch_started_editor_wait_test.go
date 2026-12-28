package dispatcher

import (
	"context"
	"errors"
	"reflect"
	"syscall"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// exitWatchedReadinessWait stands in for the readiness wait of a server that refuses connections: it runs the real exit
// watch on the lookup launch hands it, one poll every two seconds of a fake clock, and becomes ready after readyAfter
// polls. polls counts the polls it made.
func exitWatchedReadinessWait(readyAfter int, polls *int) func(
	context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup,
) error {
	return func(
		ctx context.Context, projectRoot string, _ time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule,
		findEditor clicore.EditorLookup,
	) error {
		clock := time.Unix(1_700_000_000, 0)
		exitWatch := clicore.NewUnityExitWatch(projectRoot, "", findEditor, func() time.Time { return clock })
		for *polls < readyAfter {
			*polls++
			clock = clock.Add(2 * time.Second)
			if err := exitWatch.Observe(ctx, &unityipc.ConnectionAttemptError{Cause: syscall.ECONNREFUSED}); err != nil {
				return err
			}
		}
		return nil
	}
}

// Verifies launch takes the Editor it waits for as exited only when the process it started is gone too: while that
// process is alive but not listed yet, launch waits for the server, and once it is gone, launch fails on the second
// empty lookup, as it does for an Editor that was running before.
func TestLaunchWaitCountsAStartedProcessThatIsNotListedYet(t *testing.T) {
	const readyAfter = 10
	cases := []struct {
		name        string
		startedHere bool
		// aliveChecks is how many times the started process still reads as alive.
		aliveChecks int
		wantExit    bool
		wantPolls   int
	}{
		{name: "alive until the server answers", startedHere: true, aliveChecks: readyAfter, wantPolls: readyAfter},
		{name: "gone from the start", startedHere: true, wantExit: true, wantPolls: 2},
		{name: "dies later", startedHere: true, aliveChecks: 4, wantExit: true, wantPolls: 6},
		{name: "Editor launch did not start", aliveChecks: readyAfter, wantExit: true, wantPolls: 2},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			deps := isolatedLaunchTestDeps(t)
			deps.findAwaitedEditor = func(context.Context, string) (*clicore.UnityProcess, error) { return nil, nil }
			aliveChecks := 0
			deps.isProcessAlive = func(pid int) bool {
				if pid != 4321 {
					t.Fatalf("asked about process %d, want the started one", pid)
				}
				aliveChecks++
				return aliveChecks <= testCase.aliveChecks
			}
			polls := 0
			deps.waitForToolReadiness = exitWatchedReadinessWait(readyAfter, &polls)

			_, err := waitForLaunchReadinessWatchingStall(context.Background(), t.TempDir(), false, true,
				launchWatchedEditor{pid: 4321, startedHere: testCase.startedHere}, func(string) {}, deps)

			var notRunning clierrors.UnityNotRunningError
			if errors.As(err, &notRunning) != testCase.wantExit || (err != nil && !testCase.wantExit) {
				t.Fatalf("err = %v, want an exit: %v", err, testCase.wantExit)
			}
			if polls != testCase.wantPolls {
				t.Fatalf("polls = %d, want %d", polls, testCase.wantPolls)
			}
		})
	}
}

// Verifies which lookup launch uses where. What it may reuse, restart or quit comes from the lookups that refuse a batch
// Editor of another tool; the wait for readiness concludes from "none" that the Editor has exited, so it needs the one
// that answers "none" only when that is certain.
func TestDefaultLaunchLookups(t *testing.T) {
	deps := defaultLaunchDeps()
	for name, lookup := range map[string]struct{ got, want clicore.EditorLookup }{
		"findRunningUnityProcess":             {deps.findRunningUnityProcess, unityprocess.FindRunningUnityProcess},
		"findRunningUnityProcessDefinitively": {deps.findRunningUnityProcessDefinitively, unityprocess.FindRunningUnityProcessDefinitively},
		"findAwaitedEditor":                   {deps.findAwaitedEditor, unityprocess.FindAnyRunningUnityProcessDefinitively},
	} {
		if reflect.ValueOf(lookup.got).Pointer() != reflect.ValueOf(lookup.want).Pointer() {
			t.Errorf("%s is not the lookup its purpose needs", name)
		}
	}
}
