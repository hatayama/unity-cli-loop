package projectrunner

import (
	"context"
	"io"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// debugSwitchedWork is what a command did before the recompile that follows a switch to Debug.
var debugSwitchedWork = earlierWork{
	done:       "Code Optimization was already set to Debug; the wait for its recompile did not finish.",
	nextAction: "Run `uloop compile` to wait until the scripts are compiled in Debug.",
	repeatable: true,
}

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
// once the domain runs the result. A request Unity lost, or rejected because the compile the Debug switch
// scheduled still ran, is sent again the way 'uloop compile' sends it again, under a new request ID.
func runDebugSwitchRecompileWithDeps(
	ctx context.Context,
	connection unityipc.Connection,
	params map[string]any,
	stdout io.Writer,
	stderr io.Writer,
	deps compileWaitDeps,
) int {
	result := runFreshCompileRecoveringWithDeps(withEarlierWork(ctx, debugSwitchedWork), connection, params, stderr, deps)
	// Why nothing on success: the caller's own response is the command's output, and the compile result
	// matters only when the compile failed.
	if result.exitCode == 0 {
		return 0
	}
	return writeCompileExecutionResult(stdout, result)
}
