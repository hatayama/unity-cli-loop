package projectrunner

import (
	"context"
	"encoding/json"
	"fmt"
	"io"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// %s is the running tool's name, %d the whole seconds this command waited.
const hotReloadBusyWaitNoteFormat = "The Editor was busy running '%s' when this request arrived, so this command waited %ds for it to finish; every other field describes the answer that followed."

// sendHotReloadNotingBusyWait sends the request like every other command and, when it had to wait for a
// running command, adds that wait to the answer. sent is false when stderr already carries the failure.
// It never writes stdout.
// Why hot reload says so in its answer: its Timing accounts for the time the command took.
func sendHotReloadNotingBusyWait(
	ctx context.Context,
	connection unityipc.Connection,
	params map[string]any,
	stderr io.Writer,
) (result toolExecutionResult, sent bool) {
	var wait *endedBusyWait
	deps := defaultConnectionRetryDeps()
	deps.onBusyWaitEnd = func(ended endedBusyWait) { wait = &ended }
	answer, outcome, err := sendPlainTool(ctx, connection, hotReloadCommandName, params, stderr, deps)
	if err != nil {
		clierrors.WriteToolFailure(stderr, err, outcome, clierrors.ErrorContext{
			ProjectRoot: connection.ProjectRoot,
			Command:     hotReloadCommandName,
		})
		return toolExecutionResult{}, false
	}
	if wait == nil {
		return answer, true
	}
	noted, err := addHotReloadBusyWait(answer.result, *wait)
	if err != nil {
		writeHotReloadClassifiedError(stderr, connection, err)
		return toolExecutionResult{}, false
	}
	answer.result = noted
	return answer, true
}

func addHotReloadBusyWait(answer []byte, wait endedBusyWait) ([]byte, error) {
	noted, err := injectHotReloadEditorReadyNote(
		answer, fmt.Sprintf(hotReloadBusyWaitNoteFormat, wait.runningToolName, wholeSeconds(wait.waited)))
	// Why the check: Timing exists on apply answers alone; --status and --revert-all stay without it.
	if err != nil || !hasHotReloadTiming(noted) {
		return noted, err
	}
	return addHotReloadTimingMs(noted, hotReloadEditorReadyWaitMsField, wait.waited)
}

// hasHotReloadTiming is true when the answer carries a Timing object, which only apply answers do.
func hasHotReloadTiming(raw []byte) bool {
	fields := map[string]json.RawMessage{}
	if json.Unmarshal(raw, &fields) != nil {
		return false
	}
	existing := fields[hotReloadTimingField]
	return len(existing) > 0 && existing[0] == '{'
}
