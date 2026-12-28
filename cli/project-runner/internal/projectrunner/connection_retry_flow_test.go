package projectrunner

import (
	"context"
	"errors"
	"io"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"testing"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
	"github.com/hatayama/unity-cli-loop/common/vibelog"
)

// Verifies only execute-dynamic-code gets main-thread stall tolerance: other commands'
// stalls must keep failing as a genuine freeze signal.
func TestCommandNeedsSelfInducedStallToleranceOnlyForExecuteDynamicCode(t *testing.T) {
	if !commandNeedsSelfInducedStallTolerance(clicore.ExecuteDynamicCodeCommandName) {
		t.Fatal("expected execute-dynamic-code to need self-induced stall tolerance")
	}
	if commandNeedsSelfInducedStallTolerance("compile") {
		t.Fatal("expected compile to not need self-induced stall tolerance")
	}
	if commandNeedsSelfInducedStallTolerance("run-tests") {
		t.Fatal("expected run-tests to not need self-induced stall tolerance")
	}
}

func refusedDialAttempt() sendAttempt {
	return sendAttempt{
		outcome: unityipc.UnitySendOutcome{},
		err: &unityipc.ConnectionAttemptError{
			ProjectRoot: "/projects/sample",
			Endpoint:    "/tmp/uloop/sample.sock",
			Cause:       errors.New("dial unix /tmp/uloop/sample.sock: connect: connection refused"),
		},
	}
}

// Verifies a failed process probe never upgrades the diagnosis to "Unity is running": the probe
// observed nothing, so the dial error must be reported exactly as it is on the no-process path.
func TestFinishUndispatchedRetryProbeDoesNotClaimUnityIsRunningWhenTheProbeFailed(t *testing.T) {
	currentAttempt := refusedDialAttempt()

	finished, _, err := finishUndispatchedRetryProbe(
		context.Background(),
		unityipc.Connection{ProjectRoot: t.TempDir()},
		currentAttempt,
		errors.New("sysctl kern.proc.all: operation not permitted"),
		nil,
		nil,
	)

	if !finished {
		t.Fatal("expected the retry loop to finish after a failed probe with an expired window")
	}
	var notResponding clierrors.UnityServerNotRespondingError
	if errors.As(err, &notResponding) {
		t.Fatalf("a failed probe must not report Unity as running: %v", err)
	}
	if err != currentAttempt.err {
		t.Fatalf("expected the dial error verbatim, got: %v", err)
	}
}

// Verifies the same fallback applies while the retry window is still alive: the probe failure
// alone would hide the dial error, which is the fact the caller acts on.
func TestFinishUndispatchedRetryProbeReportsTheDialErrorWhileTheWindowIsAlive(t *testing.T) {
	currentAttempt := refusedDialAttempt()
	probeErr := errors.New("listing Unity processes timed out")

	finished, _, err := finishUndispatchedRetryProbe(
		context.Background(),
		unityipc.Connection{ProjectRoot: t.TempDir()},
		currentAttempt,
		probeErr,
		nil,
		nil,
	)

	if !finished {
		t.Fatal("expected the retry loop to finish after a failed probe")
	}
	if err != currentAttempt.err {
		t.Fatalf("expected the dial error verbatim, got: %v", err)
	}
}

// Verifies a probe that found a running process still lets the retry loop continue.
func TestFinishUndispatchedRetryProbeContinuesWhenUnityIsRunning(t *testing.T) {
	finished, _, err := finishUndispatchedRetryProbe(
		context.Background(),
		unityipc.Connection{ProjectRoot: t.TempDir()},
		refusedDialAttempt(),
		nil,
		&unityprocess.UnityProcess{Pid: 4321},
		nil,
	)

	if finished {
		t.Fatalf("expected the retry loop to continue while Unity is running, got: %v", err)
	}
	if err != nil {
		t.Fatalf("expected no error while continuing, got: %v", err)
	}
}

// Verifies a probe that answered without a process ends the retry loop with UnityNotRunningError
// instead of the dial error, whose guidance tells the caller to wait for an Editor that is not there.
func TestFinishUndispatchedRetryProbeReportsUnityNotRunningWhenNoProcessIsFound(t *testing.T) {
	connection := unityipc.Connection{
		ProjectRoot: t.TempDir(),
		Endpoint:    unityipc.Endpoint{Address: "/tmp/uloop/sample.sock"},
	}
	currentAttempt := refusedDialAttempt()

	finished, _, err := finishUndispatchedRetryProbe(
		context.Background(),
		connection,
		currentAttempt,
		nil,
		nil,
		nil,
	)

	if !finished {
		t.Fatal("expected the retry loop to finish when no Unity process is running")
	}
	var notRunning clierrors.UnityNotRunningError
	if !errors.As(err, &notRunning) {
		t.Fatalf("expected UnityNotRunningError, got %v", err)
	}
	if notRunning.ExitedDuringCommand {
		t.Fatal("an undispatched request never reached Unity, so it cannot have exited during it")
	}
	if notRunning.Cause != currentAttempt.err || notRunning.Endpoint != connection.Endpoint.Address {
		t.Fatalf("expected the dial error and endpoint to be kept, got %#v", notRunning)
	}
}

// Verifies the swallowed probe failure is still recorded: dropping the diagnosis from the error
// must not drop it from the diagnostics too.
func TestFinishUndispatchedRetryProbeRecordsTheProbeFailureInTheVibeLog(t *testing.T) {
	projectRoot := t.TempDir()
	t.Setenv(vibelog.CLIVibeLogEnvName, "1")

	_, _, _ = finishUndispatchedRetryProbe(
		context.Background(),
		unityipc.Connection{ProjectRoot: projectRoot},
		refusedDialAttempt(),
		errors.New("sysctl kern.proc.all: operation not permitted"),
		nil,
		nil,
	)

	entries, globErr := filepath.Glob(filepath.Join(projectRoot, vibelog.CLIVibeLogDirectory, "*.json"))
	if globErr != nil {
		t.Fatalf("reading the vibe log directory failed: %v", globErr)
	}
	if len(entries) == 0 {
		t.Fatal("expected the failed process probe to be written to the CLI vibe log")
	}
	contents, readErr := os.ReadFile(entries[0])
	if readErr != nil {
		t.Fatalf("reading the vibe log failed: %v", readErr)
	}
	if !strings.Contains(string(contents), "operation not permitted") {
		t.Fatalf("the probe failure was not recorded: %s", contents)
	}
}

func cancelledContext() context.Context {
	ctx, cancel := context.WithCancel(context.Background())
	cancel()
	return ctx
}

// Verifies a request that reached Unity but timed out before Unity accepted it comes back as
// UnityServerNotRespondingError carrying the timeout and the connection it was sent on, whether or
// not a Unity process was found and whether or not the caller has cancelled since.
func TestFinishNonRetryableConnectionAttemptWrapsAPreAcceptTimeoutAsUnityNotResponding(t *testing.T) {
	cases := []struct {
		name string
		ctx  context.Context
	}{
		{name: "live context", ctx: context.Background()},
		{name: "cancelled context", ctx: cancelledContext()},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			connection := unityipc.Connection{
				Endpoint:    unityipc.Endpoint{Network: "unix", Address: "/tmp/uloop/sample.sock"},
				ProjectRoot: t.TempDir(),
			}
			current := sendAttempt{outcome: unityipc.UnitySendOutcome{RequestDispatched: true}, err: os.ErrDeadlineExceeded}

			outcome, err := finishNonRetryableConnectionAttempt(testCase.ctx, connection, current, 0, nilProbeFocusController(t))

			var notResponding clierrors.UnityServerNotRespondingError
			if !errors.As(err, &notResponding) {
				t.Fatalf("err = %v, want UnityServerNotRespondingError", err)
			}
			if notResponding.ProjectRoot != connection.ProjectRoot || notResponding.Endpoint != connection.Endpoint.Address {
				t.Errorf("error = %+v, want project root %q and endpoint %q", notResponding, connection.ProjectRoot, connection.Endpoint.Address)
			}
			if !errors.Is(err, os.ErrDeadlineExceeded) {
				t.Errorf("err = %v, want it to carry the pre-accept timeout", err)
			}
			if !clierrors.IsFinalResponseTimeoutError(err) {
				t.Errorf("err = %v, want it to still read as a timeout", err)
			}
			if !reflect.DeepEqual(outcome, current.outcome) {
				t.Errorf("outcome = %+v, want the attempt's outcome %+v", outcome, current.outcome)
			}
		})
	}
}

// Verifies every attempt other than a pre-accept timeout comes back unwrapped, as its own error.
func TestFinishNonRetryableConnectionAttemptLeavesOtherFailuresUnwrapped(t *testing.T) {
	permanentConnectFailure := &unityipc.ConnectionAttemptError{Cause: os.ErrPermission}
	cases := []struct {
		name            string
		ctx             context.Context
		current         sendAttempt
		responseTimeout time.Duration
		// needsFocus marks an attempt the focus handling sees, which needs a real focus controller.
		needsFocus bool
		wantErr    error
	}{
		{
			name:    "accepted then timed out",
			current: sendAttempt{outcome: unityipc.UnitySendOutcome{RequestDispatched: true, RequestAccepted: true}, err: os.ErrDeadlineExceeded},
		},
		{
			name:    "dropped before the accept",
			current: sendAttempt{outcome: unityipc.UnitySendOutcome{RequestDispatched: true}, err: io.EOF},
		},
		{
			name:    "dropped after the accept",
			current: sendAttempt{outcome: unityipc.UnitySendOutcome{RequestDispatched: true, RequestAccepted: true}, err: io.ErrUnexpectedEOF},
		},
		{
			name:       "editor unresponsive after the accept",
			current:    sendAttempt{outcome: unityipc.UnitySendOutcome{RequestDispatched: true, RequestAccepted: true}, err: &unityipc.EditorUnresponsiveError{StallSeconds: 30}},
			needsFocus: true,
		},
		{
			// A write that timed out; a dial that timed out is a ConnectionAttemptError and is retried
			// before it gets here.
			name:    "undispatched timeout",
			current: sendAttempt{outcome: unityipc.UnitySendOutcome{}, err: os.ErrDeadlineExceeded},
		},
		{
			name:            "accepted then timed out, no response timeout",
			current:         sendAttempt{outcome: unityipc.UnitySendOutcome{RequestDispatched: true, RequestAccepted: true}, err: os.ErrDeadlineExceeded},
			responseTimeout: 0,
			needsFocus:      true,
		},
		{
			name:    "succeeded",
			current: sendAttempt{outcome: unityipc.UnitySendOutcome{RequestDispatched: true, RequestAccepted: true}},
		},
		{
			name:    "malformed frame before the accept",
			current: sendAttempt{outcome: unityipc.UnitySendOutcome{RequestDispatched: true}, err: errors.New("invalid frame")},
		},
		{
			name:    "undispatched disconnect",
			current: sendAttempt{outcome: unityipc.UnitySendOutcome{}, err: io.EOF},
		},
		{
			name:    "cancelled after the accept",
			current: sendAttempt{outcome: unityipc.UnitySendOutcome{RequestDispatched: true, RequestAccepted: true}, err: context.Canceled},
		},
		{
			name:    "permanent connect failure",
			current: sendAttempt{outcome: unityipc.UnitySendOutcome{}, err: permanentConnectFailure},
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			ctx := testCase.ctx
			if ctx == nil {
				ctx = context.Background()
			}
			responseTimeout := testCase.responseTimeout
			if !testCase.needsFocus {
				// A positive response timeout keeps the accepted timeout out of the focus handling.
				responseTimeout = time.Second
			}
			var focusController *connectionRetryFocusController
			if testCase.needsFocus {
				focusController = nilProbeFocusController(t)
			}
			wantErr := testCase.wantErr
			if wantErr == nil {
				wantErr = testCase.current.err
			}

			_, err := finishNonRetryableConnectionAttempt(ctx, unityipc.Connection{ProjectRoot: t.TempDir()}, testCase.current, responseTimeout, focusController)

			var notResponding clierrors.UnityServerNotRespondingError
			if errors.As(err, &notResponding) {
				t.Fatalf("err = %v, want it left unwrapped", err)
			}
			if wantErr == nil {
				if err != nil {
					t.Fatalf("err = %v, want nil", err)
				}
				return
			}
			if !errors.Is(err, wantErr) {
				t.Fatalf("err = %v, want %v", err, wantErr)
			}
		})
	}
}

// nilProbeFocusController builds a focus controller whose Unity process lookup finds nothing, so an
// attempt that enters the focus handling never focuses a real window.
func nilProbeFocusController(t *testing.T) *connectionRetryFocusController {
	t.Helper()
	deps := defaultConnectionRetryDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return nil, nil
	}
	return newConnectionRetryFocusController(unityipc.Connection{ProjectRoot: t.TempDir()}, "get-logs", deps)
}

// Verifies the unity-alive retry reports the caller's cancellation when its retry context ends
// because the caller cancelled, and Unity-not-responding otherwise.
func TestFinishUnityAliveRetryWaitWhenRetryContextEnds(t *testing.T) {
	ticker := time.NewTicker(time.Hour)
	defer ticker.Stop()
	deps := connectionRetryDeps{retryTimeout: time.Hour}
	connection := unityipc.Connection{ProjectRoot: t.TempDir()}
	dialErr := errors.New("dial refused")
	foreignEditor := unityprocess.UnityProcess{Pid: 77, Batch: true, ForeignBatch: true}

	finished, _, err := finishUnityAliveRetryWait(cancelledContext(), cancelledContext(), time.Now(), ticker, connection, foreignEditor, unityipc.UnitySendOutcome{}, dialErr, deps)
	if !finished || !errors.Is(err, context.Canceled) {
		t.Fatalf("finished=%v err=%v, want context.Canceled", finished, err)
	}

	finished, _, err = finishUnityAliveRetryWait(context.Background(), cancelledContext(), time.Now(), ticker, connection, foreignEditor, unityipc.UnitySendOutcome{}, dialErr, deps)
	var notResponding clierrors.UnityServerNotRespondingError
	if !finished || !errors.As(err, &notResponding) {
		t.Fatalf("finished=%v err=%v, want UnityServerNotRespondingError", finished, err)
	}
	if notResponding.ForeignBatchPid != 77 {
		t.Fatalf("ForeignBatchPid = %d, want the batch Editor another tool started", notResponding.ForeignBatchPid)
	}
}

// Verifies a connection that dropped after the request reached Unity becomes UnityNotRunningError only
// when a lookup that answered finds no Editor, and stays the disconnect in every other case, so a domain
// reload still reaches the callers that wait it out.
func TestReportUnityExitDuringRequest(t *testing.T) {
	dispatched := unityipc.UnitySendOutcome{RequestDispatched: true}
	accepted := unityipc.UnitySendOutcome{RequestDispatched: true, RequestAccepted: true}
	failedLookup := func(context.Context, string) (*unityprocess.UnityProcess, error) {
		return nil, errors.New("sysctl kern.proc.all: operation not permitted")
	}
	cases := []struct {
		name        string
		ctx         context.Context
		outcome     unityipc.UnitySendOutcome
		err         error
		lookup      func(context.Context, string) (*unityprocess.UnityProcess, error)
		wantExitErr bool
	}{
		{name: "dropped before the accept, no Editor", outcome: dispatched, err: io.EOF, lookup: noUnityProcessLookup, wantExitErr: true},
		{name: "dropped after the accept, no Editor", outcome: accepted, err: io.ErrUnexpectedEOF, lookup: noUnityProcessLookup, wantExitErr: true},
		{name: "dropped, Editor running", outcome: accepted, err: io.EOF, lookup: runningUnityProcessLookup},
		{name: "dropped, lookup failed", outcome: accepted, err: io.EOF, lookup: failedLookup},
		{name: "dropped before dispatch", outcome: unityipc.UnitySendOutcome{}, err: io.EOF, lookup: noUnityProcessLookup},
		{name: "caller cancelled", ctx: cancelledContext(), outcome: accepted, err: io.EOF, lookup: noUnityProcessLookup},
		{name: "not a disconnect", outcome: accepted, err: os.ErrDeadlineExceeded, lookup: noUnityProcessLookup},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			ctx := testCase.ctx
			if ctx == nil {
				ctx = context.Background()
			}
			deps := defaultConnectionRetryDeps()
			deps.findRunningUnityProcess = testCase.lookup
			connection := unityipc.Connection{
				ProjectRoot: t.TempDir(),
				Endpoint:    unityipc.Endpoint{Address: "/tmp/uloop/sample.sock"},
			}

			err := reportUnityExitDuringRequest(ctx, connection, testCase.outcome, testCase.err, deps)

			var notRunning clierrors.UnityNotRunningError
			if !testCase.wantExitErr {
				if err != testCase.err {
					t.Fatalf("err = %v, want the original error %v", err, testCase.err)
				}
				return
			}
			if !errors.As(err, &notRunning) {
				t.Fatalf("err = %v, want UnityNotRunningError", err)
			}
			if !notRunning.ExitedDuringCommand || notRunning.Cause != testCase.err {
				t.Fatalf("expected an exit during the command caused by the disconnect, got %#v", notRunning)
			}
		})
	}
}

// Verifies a process lookup that failed after a dispatched disconnect leaves a trace in the CLI vibe log,
// as the same failure before dispatch does, since the command output keeps only the disconnect.
func TestReportUnityExitDuringRequestLogsAFailedLookup(t *testing.T) {
	enableCliVibeLog(t)
	deps := defaultConnectionRetryDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*unityprocess.UnityProcess, error) {
		return nil, errors.New("sysctl kern.proc.all: operation not permitted")
	}
	connection := unityipc.Connection{
		ProjectRoot: t.TempDir(),
		Endpoint:    unityipc.Endpoint{Address: "/tmp/uloop/sample.sock"},
	}

	_ = reportUnityExitDuringRequest(
		context.Background(),
		connection,
		unityipc.UnitySendOutcome{RequestDispatched: true, RequestAccepted: true},
		io.EOF,
		deps,
	)

	logContent := readOnlyCliVibeLog(t, connection.ProjectRoot)
	if entries := cliVibeEntriesForOperation(t, logContent, "cli_unity_process_probe_failed"); len(entries) != 1 {
		t.Fatalf("probe failure entries = %d, want 1\n%s", len(entries), logContent)
	}
}
