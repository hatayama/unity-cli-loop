package projectrunner

import (
	"context"
	"errors"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicontract"
	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
	"github.com/hatayama/unity-cli-loop/common/vibelog"
)

func newConnectionRetryClient(
	connection unityipc.Connection,
	method string,
	responseTimeout time.Duration,
	mainThreadStallHandler func(float64),
	heartbeatHandler func(unityipc.Heartbeat),
) *unityipc.Client {
	client := unityipc.NewClient(connection, clicontract.ProjectRunnerVersion())
	if responseTimeout > 0 {
		client = client.WithResponseTimeout(responseTimeout)
	}
	client = client.WithMainThreadStallHandler(mainThreadStallHandler)
	client = client.WithHeartbeatHandler(heartbeatHandler)
	if commandNeedsSelfInducedStallTolerance(method) {
		client = client.WithSelfInducedMainThreadStallTolerance()
	}
	return client
}

// Why only execute-dynamic-code: a long synchronous snippet blocks Unity's main thread
// from pumping update ticks by design, which looks identical to a frozen editor on the
// stall counter alone. Other commands' stalls stay a genuine freeze signal.
func commandNeedsSelfInducedStallTolerance(method string) bool {
	return method == clicore.ExecuteDynamicCodeCommandName
}

func finishBusyRetry(
	ctx context.Context,
	retryContext context.Context,
	startedAt time.Time,
	retryTicker *time.Ticker,
	lastOutcome unityipc.UnitySendOutcome,
	lastErr error,
	deps connectionRetryDeps,
) (bool, unityipc.UnitySendOutcome, error) {
	if time.Since(startedAt) >= deps.retryTimeout {
		if ctx.Err() != nil {
			return true, lastOutcome, ctx.Err()
		}
		return true, lastOutcome, lastErr
	}
	select {
	case <-retryContext.Done():
		if ctx.Err() != nil {
			return true, lastOutcome, ctx.Err()
		}
		return true, lastOutcome, lastErr
	case <-retryTicker.C:
		return false, lastOutcome, nil
	}
}

func finishNonRetryableConnectionAttempt(
	ctx context.Context,
	connection unityipc.Connection,
	currentAttempt sendAttempt,
	lastAttempt sendAttempt,
	responseTimeout time.Duration,
	focusController *connectionRetryFocusController,
) (unityipc.UnitySendOutcome, error) {
	// A busy answer earlier in this window wins only over an attempt whose request never reached
	// Unity, such as a failed connect or write: nothing ran, so busy is the truer diagnosis. A
	// request that reached Unity may already be running, so that attempt's own error and outcome
	// take the same path as a first attempt's, and the caller recovers from them (compile, for
	// one, asks Unity for its compile status). An RPC error is a real Unity answer, not a
	// transport artifact, and must surface as-is.
	if currentAttempt.err != nil && !isRPCError(currentAttempt.err) && isUnityServerBusyRPCError(lastAttempt.err) {
		// A caller that cancelled gets the cancellation back, whichever attempt failed.
		if ctx.Err() != nil {
			return currentAttempt.outcome, ctx.Err()
		}
		if !currentAttempt.outcome.RequestDispatched {
			return lastAttempt.outcome, lastAttempt.err
		}
	}
	reason, ok := connectionRetryFocusReasonForError(currentAttempt.err, currentAttempt.outcome, responseTimeout)
	if ok {
		focusController.tryFocus(ctx, reason, currentAttempt.err)
		focusController.keepUnityFocusedAfterReturn()
	}
	if ok && reason == focusReasonPreAcceptTimeout {
		// Why wrap here: the dial and the write succeeded, so a server was listening; what failed is
		// its acknowledgement. The tool-failure writer maps this error, with a dispatched-but-unaccepted
		// outcome, to UNITY_NOT_REACHABLE with Retryable true, where the raw timeout would read as an
		// internal error that tells the caller to fix the environment.
		return currentAttempt.outcome, clicore.NewUnityServerNotRespondingError(
			connection.ProjectRoot, connection.Endpoint.Address, currentAttempt.err, focusController.runningProcess)
	}
	return currentAttempt.outcome, currentAttempt.err
}

// reportUnityExitDuringRequest turns a connection that dropped after the request reached Unity into
// UnityNotRunningError when a process lookup finds no Editor, and returns err unchanged otherwise.
// Why one lookup and no wait: an Editor still listed while it tears down keeps the disconnect, and the
// caller's next command then fails before dispatch, where the same lookup reports the exit.
func reportUnityExitDuringRequest(
	ctx context.Context,
	connection unityipc.Connection,
	outcome unityipc.UnitySendOutcome,
	err error,
	deps connectionRetryDeps,
) error {
	if ctx.Err() != nil || !outcome.RequestDispatched || !clierrors.IsTransportDisconnectError(err) {
		return err
	}
	runningProcess, processErr := deps.findRunningUnityProcess(ctx, connection.ProjectRoot)
	if processErr != nil {
		logUnityProcessProbeFailure(connection, err, processErr)
		return err
	}
	if runningProcess != nil {
		return err
	}
	return clicore.NewUnityNotRunningError(connection.ProjectRoot, connection.Endpoint.Address, err, true)
}

type sendAttempt struct {
	outcome unityipc.UnitySendOutcome
	err     error
	// runningProcess is the Editor the lookup after the attempt found, nil when there was no such lookup.
	runningProcess *unityprocess.UnityProcess
}

// finishUndispatchedRetryProbe decides whether the retry loop keeps waiting after a dial that
// never reached Unity. A probe that found the process keeps the loop waiting for its server, and a
// probe that answered without one reports that no Editor is running. A probe that failed observed
// nothing, so it can claim neither: it reports the dial error the caller can act on, and the probe
// failure goes to the CLI vibe log instead of replacing that error. The exception is a probe the end of
// the window cut short, as happens when a probe takes longer than the poll interval: the Editor an
// earlier probe found was running moments ago, so the error names that one.
func finishUndispatchedRetryProbe(
	retryContext context.Context,
	connection unityipc.Connection,
	currentAttempt sendAttempt,
	processErr error,
	runningProcess *unityprocess.UnityProcess,
	lastAttempt sendAttempt,
) (bool, unityipc.UnitySendOutcome, error) {
	if processErr != nil {
		logUnityProcessProbeFailure(connection, currentAttempt.err, processErr)
	}
	if runningProcess != nil {
		return false, currentAttempt.outcome, nil
	}
	if processErr == nil {
		return true, currentAttempt.outcome, clicore.NewUnityNotRunningError(
			connection.ProjectRoot,
			connection.Endpoint.Address,
			currentAttempt.err,
			false,
		)
	}
	// A busy response seen during the window proves a server answered moments ago, so it is a
	// truer diagnosis than a final dial cut short by the expiring retry context.
	if retryContext.Err() != nil && isUnityServerBusyRPCError(lastAttempt.err) {
		return true, lastAttempt.outcome, lastAttempt.err
	}
	// Why only the deadline: a cancelled command must not be told that Unity does not respond.
	if errors.Is(retryContext.Err(), context.DeadlineExceeded) && lastAttempt.runningProcess != nil {
		return true, currentAttempt.outcome, clicore.NewUnityServerNotRespondingError(
			connection.ProjectRoot, connection.Endpoint.Address, currentAttempt.err, *lastAttempt.runningProcess)
	}
	return true, currentAttempt.outcome, currentAttempt.err
}

// Records a process probe that could not answer whether Unity is running. Why log it at all: the
// probe failure no longer shows up in the returned error, and it is the only clue that the
// diagnosis was decided without a process reading — a sysctl refusal on macOS, or a PowerShell
// launch failure or process-list timeout on Windows.
func logUnityProcessProbeFailure(connection unityipc.Connection, dialErr error, probeErr error) {
	_ = vibelog.WriteCLIVibeLog(connection.ProjectRoot, vibelog.CLIVibeLogEntry{
		Level:     "WARNING",
		Operation: "cli_unity_process_probe_failed",
		Message:   "Could not determine whether Unity is running after a request failed to reach it or lost its connection.",
		Context: map[string]any{
			"endpoint":   connection.Endpoint.Address,
			"dial_cause": clicore.ErrorMessage(dialErr),
			"cause":      clicore.ErrorMessage(probeErr),
		},
		CorrelationID: vibelog.NewCLIVibeCorrelationID(),
	})
}

func finishUnityAliveRetryWait(
	ctx context.Context,
	retryContext context.Context,
	startedAt time.Time,
	retryTicker *time.Ticker,
	connection unityipc.Connection,
	runningProcess unityprocess.UnityProcess,
	lastOutcome unityipc.UnitySendOutcome,
	lastErr error,
	deps connectionRetryDeps,
) (bool, unityipc.UnitySendOutcome, error) {
	if time.Since(startedAt) >= unityAliveRetryWindow(deps) {
		finalOutcome, finalErr := finishUnityAliveRetry(ctx, connection, runningProcess, lastOutcome, lastErr)
		return true, finalOutcome, finalErr
	}
	select {
	case <-retryContext.Done():
		finalOutcome, finalErr := finishUnityAliveRetry(ctx, connection, runningProcess, lastOutcome, lastErr)
		return true, finalOutcome, finalErr
	case <-retryTicker.C:
		return false, lastOutcome, nil
	}
}

func finishUnityAliveRetry(
	ctx context.Context,
	connection unityipc.Connection,
	runningProcess unityprocess.UnityProcess,
	lastOutcome unityipc.UnitySendOutcome,
	lastErr error,
) (unityipc.UnitySendOutcome, error) {
	if ctx.Err() != nil {
		return lastOutcome, ctx.Err()
	}
	return lastOutcome, clicore.NewUnityServerNotRespondingError(
		connection.ProjectRoot, connection.Endpoint.Address, lastErr, runningProcess)
}
