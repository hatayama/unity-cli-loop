package projectrunner

import (
	"context"
	"io"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const debugSwitchCompileBusyRetryInterval = 2 * time.Second

var waitDebugSwitchBusyRetry = waitContextDuration

var runDebugSwitchRecompile = runDebugSwitchRecompileDefault

func waitContextDuration(ctx context.Context, duration time.Duration) error {
	timer := time.NewTimer(duration)
	defer timer.Stop()
	select {
	case <-ctx.Done():
		return ctx.Err()
	case <-timer.C:
		return nil
	}
}

// Why a dedicated retry instead of the existing 10s busy window: assignment to
// CodeOptimization.Debug schedules a recompile, so the compile send that follows
// stays busy until that build finishes. The budget matches compile wait timeout
// so a large-project rebuild can complete; non-busy errors fail immediately.
func sendCompileWithBusyRetry(
	ctx context.Context,
	connection unityipc.Connection,
	send compileSendFunc,
	method string,
	params map[string]any,
	progress unityipc.ProgressFunc,
	responseTimeout time.Duration,
	budget time.Duration,
) (unityipc.UnitySendOutcome, error) {
	deadline := time.Now().Add(budget)
	for {
		outcome, err := send(ctx, connection, method, params, progress, responseTimeout)
		if err == nil || !isUnityServerBusyRPCError(err) {
			return outcome, err
		}
		remaining := time.Until(deadline)
		if remaining <= 0 {
			return outcome, err
		}
		wait := debugSwitchCompileBusyRetryInterval
		if wait > remaining {
			wait = remaining
		}
		if waitErr := waitDebugSwitchBusyRetry(ctx, wait); waitErr != nil {
			return outcome, waitErr
		}
	}
}

func runDebugSwitchRecompileDefault(
	ctx context.Context,
	connection unityipc.Connection,
	params map[string]any,
	stdout io.Writer,
	stderr io.Writer,
) int {
	return runDebugSwitchRecompileWithDeps(ctx, connection, params, stdout, stderr, defaultCompileWaitDeps())
}

// runDebugSwitchRecompileWithDeps compiles after Code Optimization was switched to Debug and returns
// once the domain runs the result. The compile the Debug switch scheduled keeps Unity busy, so a send rejected as server_busy is sent again for as
// long as the wait allows; a request Unity lost or rejected as busy is sent again the way
// 'uloop compile' sends it again, under a new request ID.
func runDebugSwitchRecompileWithDeps(
	ctx context.Context,
	connection unityipc.Connection,
	params map[string]any,
	stdout io.Writer,
	stderr io.Writer,
	deps compileWaitDeps,
) int {
	// Why read the wait first: it is also the budget for sending a server_busy send again.
	waitTimeout, err := compileWaitTimeoutFromParams(params)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{
			ProjectRoot: connection.ProjectRoot,
			Command:     clicore.CompileCommandName,
		})
		return 1
	}
	deadline := time.Now().Add(waitTimeout)
	// Why take the send out first: reading it after deps.sendCompile is replaced would wrap the wrapper.
	inner := compileSendOrDefault(deps)
	deps.sendCompile = func(
		sendCtx context.Context,
		sendConnection unityipc.Connection,
		method string,
		sendParams map[string]any,
		progress unityipc.ProgressFunc,
		responseTimeout time.Duration,
	) (unityipc.UnitySendOutcome, error) {
		return sendCompileWithBusyRetry(
			sendCtx, sendConnection, inner, method, sendParams, progress, responseTimeout, time.Until(deadline))
	}
	result := runFreshCompileRecoveringWithDeps(ctx, connection, params, stderr, deps)
	// Why nothing on success: the caller's own response is the command's output, and the compile result
	// matters only when the compile failed.
	if result.exitCode == 0 {
		return 0
	}
	return writeCompileExecutionResult(stdout, result)
}
