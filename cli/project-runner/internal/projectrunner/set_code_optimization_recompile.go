package projectrunner

import (
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"io"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	setCodeOptimizationWaitingLine            = "set-code-optimization: Unity recompiles every script after the switch; waiting for it to finish..."
	setCodeOptimizationRecompiledMessage      = "Unity recompiled the scripts in Debug and can take the next command."
	setCodeOptimizationAlreadyDebugMessage    = "Code Optimization was already Debug, so Unity did not recompile."
	setCodeOptimizationHeldMessage            = "Code Optimization is set to Debug, but Unity holds the recompile until Play Mode ends, so the scripts still run as compiled before the switch."
	setCodeOptimizationRecompileFailedMessage = "Unity did not finish recompiling the scripts in Debug, so Debug is not in effect; after compile errors Unity goes back to Release."
	setCodeOptimizationRevertedMessage        = "Unity went back to Release twice. The last recompile has finished, but this command did not check whether it stayed in Debug."
)

// Unity refuses the switch in Play Mode when its 'Script Changes While Playing' setting would hold the
// recompile until Play ends or stop Play for it, so nothing changes and Play Mode keeps running.
const (
	setCodeOptimizationRefusedInPlayModeErrorCode  = "CODE_OPTIMIZATION_SWITCH_BLOCKED_BY_PLAY_MODE"
	setCodeOptimizationRefusedInPlayModeMessage    = "Code Optimization is still Release: switching to Debug needs a recompile that Unity's 'Script Changes While Playing' setting holds until Play Mode ends or stops Play Mode for, so nothing was switched and Play Mode is unchanged."
	setCodeOptimizationRefusedInPlayModeNextAction = "Run `uloop control-play-mode --action Stop`, run `uloop set-code-optimization debug` again, then enter Play Mode again."
)

const (
	setCodeOptimizationHeldNextAction   = "Run `uloop control-play-mode --action Stop` to leave Play Mode; Unity then recompiles the scripts in Debug and reloads the domain."
	setCodeOptimizationFailedNextAction = "Once `uloop compile` succeeds, run `uloop set-code-optimization debug` again."
)

// Why a second check is worth it: the first recompile compiles the scripts Unity knows, so it fails, and
// Unity goes back to Release, when an edited script needs a new file Unity has not imported yet. The
// wait imports that file, and the switch after it can work. A third would only repeat the second.
const setCodeOptimizationMaxChecks = 2

// debugSwitchAnswer is Unity's answer to one Debug switch. Previous and Current differ exactly when the
// switch changed the mode, and then Unity owes a recompile.
type debugSwitchAnswer struct {
	fields            map[string]json.RawMessage
	previous          string
	current           string
	refusedInPlayMode bool
}

func (answer debugSwitchAnswer) changedMode() bool {
	return answer.previous != answer.current
}

func decodeDebugSwitchAnswer(raw json.RawMessage) (debugSwitchAnswer, error) {
	answer := debugSwitchAnswer{}
	if err := json.Unmarshal(raw, &answer.fields); err != nil {
		return debugSwitchAnswer{}, fmt.Errorf("read the Debug switch answer: %w", err)
	}
	modes := struct {
		Previous          string `json:"Previous"`
		Current           string `json:"Current"`
		RefusedInPlayMode bool   `json:"RefusedInPlayMode"`
	}{}
	if err := json.Unmarshal(raw, &modes); err != nil {
		return debugSwitchAnswer{}, fmt.Errorf("read the Debug switch answer: %w", err)
	}
	if modes.Previous == "" || modes.Current == "" {
		return debugSwitchAnswer{}, fmt.Errorf("the Debug switch answer names no previous or current mode: %s", raw)
	}
	answer.previous = modes.Previous
	answer.current = modes.Current
	answer.refusedInPlayMode = modes.RefusedInPlayMode
	delete(answer.fields, "RefusedInPlayMode")
	return answer, nil
}

func sendDebugSwitch(
	ctx context.Context,
	connection unityipc.Connection,
	bridgeCommand string,
	dependencies setCodeOptimizationCommandDependencies,
) (debugSwitchAnswer, error) {
	raw, err := dependencies.send(ctx, connection, bridgeCommand)
	if err != nil {
		return debugSwitchAnswer{}, err
	}
	return decodeDebugSwitchAnswer(raw)
}

// finishDebugSwitch waits until the scripts run as compiled in Debug and writes the command's answer.
// A recompile Unity holds until Play Mode ends is reported instead of waited for.
func finishDebugSwitch(
	ctx context.Context,
	connection unityipc.Connection,
	first debugSwitchAnswer,
	stdout io.Writer,
	stderr io.Writer,
	dependencies setCodeOptimizationCommandDependencies,
) (int, error) {
	if first.refusedInPlayMode {
		return writeRefusedDebugSwitch(stdout, first)
	}
	if !first.changedMode() && !isRecompilePending(ctx, connection, dependencies) {
		return writeDebugSwitchAnswer(stdout, first.fields, setCodeOptimizationAlreadyDebugMessage)
	}

	_, _ = fmt.Fprintln(stderr, setCodeOptimizationWaitingLine)
	for checks := 0; ; checks++ {
		var compileOutput bytes.Buffer
		if code := dependencies.recompile(ctx, connection, map[string]any{}, &compileOutput, stderr); code != 0 {
			return writeUnfinishedRecompile(stdout, first, compileOutput.Bytes(), code)
		}
		// Why only after the wait: the last check found Release, so its switch started one more recompile,
		// and an answer before that ends would leave Unity busy.
		if checks == setCodeOptimizationMaxChecks {
			return writeFailedDebugSwitch(stdout, first, map[string]json.RawMessage{}, setCodeOptimizationRevertedMessage, 1)
		}
		// Why send the switch to read the mode: in Debug it changes nothing, and when Unity went back to
		// Release it is the next attempt. Why the session command after --startup too: the preference
		// is already saved.
		confirmed, err := sendDebugSwitch(ctx, connection, setCodeOptimizationDebugCommandName, dependencies)
		if err != nil {
			return 1, err
		}
		if !confirmed.changedMode() {
			return writeDebugSwitchAnswer(stdout, first.fields, setCodeOptimizationRecompiledMessage)
		}
	}
}

// isRecompilePending tells whether an earlier switch still waits for its recompile, because Unity
// reports Debug from the moment of the switch. Why an unanswered status counts as pending: the domain
// reload after a compile takes the server down, and the wait reports an Editor that is really gone.
func isRecompilePending(
	ctx context.Context,
	connection unityipc.Connection,
	dependencies setCodeOptimizationCommandDependencies,
) bool {
	status, err := dependencies.probeStatus(ctx, connection)
	return err != nil || !status.HasEditorState || status.IsCompiling
}

func probeSetCodeOptimizationEditorStatus(ctx context.Context, connection unityipc.Connection) (editorStatusResponse, error) {
	return probeHotReloadEditorStatus(ctx, connection, hotReloadEditorReadyWaitDefaults.probeTimeout)
}

// writeUnfinishedRecompile answers for a recompile that did not end in Debug. Output that is not a JSON
// object, including none because the error is already on stderr, passes through unchanged.
func writeUnfinishedRecompile(stdout io.Writer, first debugSwitchAnswer, compileOutput []byte, code int) (int, error) {
	compile := map[string]json.RawMessage{}
	if json.Unmarshal(compileOutput, &compile) != nil || compile == nil {
		relayCapturedOutput(stdout, compileOutput)
		return code, nil
	}
	guidance := struct {
		ErrorCode   string   `json:"ErrorCode"`
		Message     string   `json:"Message"`
		NextActions []string `json:"NextActions"`
	}{}
	if err := json.Unmarshal(compileOutput, &guidance); err != nil {
		return 1, fmt.Errorf("read the compile response: %w", err)
	}
	if guidance.ErrorCode == compileBlockedByPlayModeErrorCode {
		return writeDebugSwitchAnswer(stdout, first.fields, setCodeOptimizationHeldMessage, setCodeOptimizationHeldNextAction)
	}
	message := setCodeOptimizationRecompileFailedMessage
	if guidance.Message != "" {
		message += " " + guidance.Message
	}
	return writeFailedDebugSwitch(stdout, first, compile, message, code, guidance.NextActions...)
}

// writeFailedDebugSwitch writes the compile's fields over the switch's, so the compile errors and the
// startup preference both stay readable. Why no Current: Unity answered Debug before the recompile
// failed, and that no longer holds.
func writeFailedDebugSwitch(
	stdout io.Writer,
	first debugSwitchAnswer,
	compile map[string]json.RawMessage,
	message string,
	code int,
	compileNextActions ...string,
) (int, error) {
	fields := make(map[string]json.RawMessage, len(first.fields)+len(compile))
	for name, value := range first.fields {
		fields[name] = value
	}
	for name, value := range compile {
		fields[name] = value
	}
	delete(fields, "Current")
	fields["Success"] = json.RawMessage("false")
	nextActions := append(append([]string{}, compileNextActions...), setCodeOptimizationFailedNextAction)
	if _, err := writeDebugSwitchAnswer(stdout, fields, message, nextActions...); err != nil {
		return 1, err
	}
	return code, nil
}

// writeRefusedDebugSwitch reports a switch Unity refused in Play Mode as a failure that changed nothing.
func writeRefusedDebugSwitch(stdout io.Writer, first debugSwitchAnswer) (int, error) {
	fields := make(map[string]json.RawMessage, len(first.fields)+2)
	for name, value := range first.fields {
		fields[name] = value
	}
	fields["Success"] = json.RawMessage("false")
	fields["ErrorCode"] = json.RawMessage(`"` + setCodeOptimizationRefusedInPlayModeErrorCode + `"`)
	return writeDebugSwitchAnswer(
		stdout, fields, setCodeOptimizationRefusedInPlayModeMessage, setCodeOptimizationRefusedInPlayModeNextAction)
}

// writeDebugSwitchAnswer writes the fields with a message, and next actions when there are any, and
// returns the exit code their Success asks for.
func writeDebugSwitchAnswer(
	stdout io.Writer,
	fields map[string]json.RawMessage,
	message string,
	nextActions ...string,
) (int, error) {
	answer := make(map[string]any, len(fields)+2)
	for name, value := range fields {
		answer[name] = value
	}
	answer["Message"] = message
	if len(nextActions) > 0 {
		answer["NextActions"] = nextActions
	}
	encoded, err := json.Marshal(answer)
	if err != nil {
		return 1, err
	}
	clicore.WriteJSON(stdout, encoded)
	return toolEnvelopeExitCode(encoded), nil
}

func writeSetCodeOptimizationError(stderr io.Writer, connection unityipc.Connection, err error) int {
	clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{
		ProjectRoot: connection.ProjectRoot,
		Command:     clicore.SetCodeOptimizationCommandName,
	})
	return 1
}
