package projectrunner

import (
	"context"
	"encoding/json"
	"io"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicontract"
	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const cancelRunningToolBridgeCommandName = "cancel-running-tool"

// cancelTiming holds how long each step of a cancel takes at most.
type cancelTiming struct {
	// One answer of the Editor.
	answer time.Duration
	// The whole look at whether the command ended, and the pause between two readings.
	watch         time.Duration
	watchInterval time.Duration
}

func defaultCancelTiming() cancelTiming {
	return cancelTiming{
		// Long enough for an Editor that answers off its main thread, which cancel-running-tool always
		// does, and short enough that a caller stuck behind BUSY learns quickly that cancel did not land.
		answer: 5 * time.Second,
		// Long enough for a command that reacts to the cancel, which ends within a few turns of Unity's
		// main loop, and short enough that a command that ignores it costs the caller little.
		watch:         1 * time.Second,
		watchInterval: 100 * time.Millisecond,
	}
}

func runCancelCommand(
	ctx context.Context,
	connection unityipc.Connection,
	args []string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	return runCancelCommandWithTiming(ctx, connection, args, stdout, stderr, defaultCancelTiming())
}

// runCancelCommandWithTiming sends cancel-running-tool once and prints the Editor's answer, with
// whether a cancelled command has ended. It exits 0 for Cancelled and NothingRunning and 1 for
// NotCancellable, following the answer's Success. It never retries: a second send could cancel a tool
// that started after the first.
func runCancelCommandWithTiming(
	ctx context.Context,
	connection unityipc.Connection,
	args []string,
	stdout io.Writer,
	stderr io.Writer,
	timing cancelTiming,
) int {
	errorContext := clierrors.ErrorContext{ProjectRoot: connection.ProjectRoot, Command: clicore.CancelCommandName}
	if len(args) > 0 {
		clierrors.WriteClassifiedError(stderr, &clierrors.ArgumentError{
			Message:     "cancel takes no options: " + args[0],
			Option:      args[0],
			NextActions: []string{"Run `uloop cancel` with no options other than --project-path."},
		}, errorContext)
		return 1
	}

	result, err := sendCancelRunningTool(ctx, connection, timing.answer)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, errorContext)
		return 1
	}
	result = withCancelledCommandEnd(ctx, connection, result, timing)
	clicore.WriteJSON(stdout, result)
	return toolEnvelopeExitCode(result)
}

func sendCancelRunningTool(
	ctx context.Context,
	connection unityipc.Connection,
	timeout time.Duration,
) (json.RawMessage, error) {
	sendCtx, cancel := context.WithTimeout(ctx, timeout)
	defer cancel()
	return unityipc.NewClient(connection, clicontract.ProjectRunnerVersion()).Send(
		sendCtx,
		cancelRunningToolBridgeCommandName,
		map[string]any{})
}
