package projectrunner

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"maps"
	"strconv"
	"strings"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/tooldocs"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// A one-shot is a command that starts something in Unity, runs a trigger, waits, and stops it again, all in one
// call. This file holds what record-video and profile share: the flags, the requests, the steps between start and
// stop, and the stop that outlives an interrupt.

const (
	oneShotActionFlagName     = "action"
	oneShotStartAction        = "start"
	oneShotStopAction         = "stop"
	pausePointModeFlagName    = "mode"
	pausePointTraceMode       = "trace"
	pausePointEnableAwaitFlag = "--" + tooldocs.PausePointEnableAwaitFlagName
)

// Injection points so tests can drive a one-shot's request sequence without a Unity connection.
var (
	sendOneShotStart      = sendOneShotStartDefault
	resolveOneShotRequest = resolveOneShotRequestDefault
	sendOneShotRequest    = sendOneShotRequestDefault
	waitForOneShot        = waitContextDuration
)

// errOneShotRequestRejected reports that a request the one-shot sends on its own did not get past argument
// building; its envelope was discarded because the one-shot reports the outcome itself.
var errOneShotRequestRejected = errors.New("the one-shot's own request was rejected before it reached Unity")

// oneShotRequest is a request whose parameters were resolved ahead of time. A zero value is a request the catalog
// could not resolve.
type oneShotRequest struct {
	command string
	action  string
	params  map[string]any
}

// withParam returns the request with one more parameter: one that only a one-shot sends and no help shows.
func (request oneShotRequest) withParam(name string, value any) oneShotRequest {
	params := map[string]any{name: value}
	maps.Copy(params, request.params)
	request.params = params
	return request
}

// oneShotTrigger is the command a one-shot runs after start.
type oneShotTrigger struct {
	command string
	args    []string
}

// oneShotOutcome is how the steps between start and stop ended.
type oneShotOutcome struct {
	triggerFailed bool
	cancelled     bool
}

// runOneShotTrigger runs the trigger and returns it as one line, with its result and whether it failed. A
// cancellation is not a trigger failure.
func runOneShotTrigger(
	ctx context.Context, connection unityipc.Connection, trigger oneShotTrigger, startPath string,
) (string, *pausePointTriggerResult, bool) {
	commandString := pausePointTriggerCommandString(trigger.command, trigger.args)
	result := runPausePointTriggerSync(ctx, connection, startPath, trigger.command, trigger.args, commandString)
	return commandString, result, ctx.Err() == nil && oneShotTriggerFailed(result)
}

// waitOutOneShot waits after the trigger. A failed trigger means nothing happened worth waiting for.
func waitOutOneShot(ctx context.Context, seconds int, triggerFailed bool) oneShotOutcome {
	var waitErr error
	if ctx.Err() == nil && !triggerFailed {
		waitErr = waitForOneShot(ctx, time.Duration(seconds)*time.Second)
	}
	return oneShotOutcome{
		triggerFailed: triggerFailed,
		cancelled:     ctx.Err() != nil || waitErr != nil,
	}
}

// oneShotStop is how a one-shot ends what it started.
type oneShotStop struct {
	request oneShotRequest
	// timeout bounds how long the stop may still take after an interrupt.
	timeout time.Duration
	// started is what goes on in Unity when the stop did not get to run.
	started     earlierWork
	whenBlocked oneShotStopBlockedText
}

// stopOneShot sends the stop, also after an interrupt: a cancelled one-shot never leaves anything running in Unity.
func stopOneShot(ctx context.Context, connection unityipc.Connection, stop oneShotStop) (toolExecutionResult, error) {
	stopCtx, cancel := oneShotStopContext(ctx, stop.timeout)
	defer cancel()
	result, err := sendOneShotRequest(withEarlierWork(stopCtx, stop.started), connection, stop.request)
	return result, oneShotStopBlockedByDialog(err, stop.request.command, stop.whenBlocked)
}

// oneShotStopContext outlives an interrupt by timeout. Why no limit before an interrupt: a command that got in
// between may hold the Editor, and a stop that gave up on it would leave running what the one-shot started.
func oneShotStopContext(ctx context.Context, timeout time.Duration) (context.Context, context.CancelFunc) {
	stopCtx, cancel := context.WithCancel(context.WithoutCancel(ctx))
	stopWatching := context.AfterFunc(ctx, func() {
		time.AfterFunc(timeout, cancel)
	})
	return stopCtx, func() {
		stopWatching()
		cancel()
	}
}

// oneShotTriggerFailed treats every Success:false as a failure, unlike the pause-point wait (which only gives up on
// a pre-execution rejection): a one-shot shows the result of the action, so an action that reported failure leaves
// nothing to look at.
func oneShotTriggerFailed(result *pausePointTriggerResult) bool {
	if pausePointTriggerRejectedBeforeExecution(result) {
		return true
	}
	if result == nil || !result.Completed || result.Error != "" {
		return true
	}
	response, ok := decodePausePointTriggerResponse(result)
	return ok && response.Success != nil && !*response.Success
}

// extractOneShotFlags takes the flags of names out of args and returns the rest for Unity with the value of each
// flag found, keyed by flag name.
func extractOneShotFlags(args []string, names ...string) ([]string, map[string]string, error) {
	rest := make([]string, 0, len(args))
	values := map[string]string{}
	for index := 0; index < len(args); index++ {
		arg := args[index]
		if !isAnyFlag(arg, names) {
			rest = append(rest, arg)
			continue
		}
		name, value, consumedNext, err := clicore.ParseFlagValue(arg, args, index)
		if err != nil {
			return nil, nil, err
		}
		// An empty value usually comes from an unset shell variable. Reading it as an absent flag
		// would silently drop the trigger or pass the flag on to Unity as an unknown option.
		if value == "" {
			return nil, nil, clierrors.MissingValueArgumentError("--" + name)
		}
		values[name] = value
		if consumedNext {
			index++
		}
	}
	return rest, values, nil
}

func isAnyFlag(arg string, names []string) bool {
	for _, name := range names {
		if isPausePointFlag(arg, name) {
			return true
		}
	}
	return false
}

func parseOneShotSeconds(command string, flagName string, value string, limits [2]int) (int, error) {
	seconds, err := strconv.Atoi(value)
	if err != nil || seconds < limits[0] || seconds > limits[1] {
		return 0, oneShotArgumentError(command, "--"+flagName,
			fmt.Sprintf("--%s must be an integer from %d to %d, got %q.", flagName, limits[0], limits[1], value),
			fmt.Sprintf("Pass whole seconds, for example --%s 3.", flagName))
	}
	return seconds, nil
}

// oneShotTriggerValidator rejects triggers that leave nothing to observe. Unlike pause-point, a pause-point wait is
// a legitimate trigger here: Unity observes on Editor updates, independent of the wait. pausedText says what a
// paused Play Mode does to what the command observes.
func oneShotTriggerValidator(nestedText string, pausedText string) triggerCommandValidator {
	return func(command string, triggerCommand string, triggerArgs []string) error {
		option := "--" + tooldocs.PausePointTriggerFlagName
		if triggerCommand == command {
			return oneShotArgumentError(command, option,
				fmt.Sprintf("--trigger cannot run %s inside %s.", command, nestedText),
				"Pass a command that performs an action, for example simulate-keyboard.")
		}
		if triggerCommand != pausePointEnableCommandName {
			return nil
		}
		if !containsToken(triggerArgs, pausePointEnableAwaitFlag) {
			return oneShotArgumentError(command, option,
				"--trigger with enable-pause-point must include --await; without it the command returns before anything happens.",
				"Add --await to the enable-pause-point trigger.")
		}
		if !strings.EqualFold(findTokenFlagValue(triggerArgs, pausePointModeFlagName), pausePointTraceMode) {
			return oneShotArgumentError(command, option,
				"--trigger with enable-pause-point --await must use --mode trace; other modes pause Play Mode and "+
					pausedText+". Add --mode trace.",
				"Add --mode trace to the enable-pause-point trigger.")
		}
		return nil
	}
}

func containsToken(tokens []string, want string) bool {
	for _, token := range tokens {
		if token == want {
			return true
		}
	}
	return false
}

// findTokenFlagValue reads `--name value` or `--name=value` from trigger tokens, or "" when absent.
func findTokenFlagValue(tokens []string, name string) string {
	flag := "--" + name
	for index, token := range tokens {
		if strings.HasPrefix(token, flag+"=") {
			return strings.TrimPrefix(token, flag+"=")
		}
		if token == flag && index+1 < len(tokens) {
			return tokens[index+1]
		}
	}
	return ""
}

func oneShotArgumentError(command string, option string, message string, nextAction string) *clierrors.ArgumentError {
	return &clierrors.ArgumentError{
		Message:     message,
		Option:      option,
		Command:     command,
		NextActions: []string{nextAction},
	}
}

// attachToResponse adds value to a JSON response of Unity under name.
func attachToResponse(response json.RawMessage, name string, value any) (json.RawMessage, error) {
	fields := map[string]json.RawMessage{}
	if err := json.Unmarshal(response, &fields); err != nil {
		return nil, err
	}
	if fields == nil {
		return nil, errors.New("the response of Unity must be a JSON object")
	}
	encoded, err := json.Marshal(value)
	if err != nil {
		return nil, err
	}
	fields[name] = encoded
	return json.Marshal(fields)
}

func oneShotActionArgs(action string) []string {
	return []string{"--" + oneShotActionFlagName, action}
}

// sendOneShotStartDefault sends start as a plain call does and writes failures to stderr the same way. The response
// is returned unwritten: on success the one-shot prints the stop response instead, and on failure the caller prints
// it exactly as the plain call would.
func sendOneShotStartDefault(
	ctx context.Context,
	connection unityipc.Connection,
	command string,
	commandArgs []string,
	startPath string,
	stderr io.Writer,
) toolExecutionResult {
	params, ok := resolveDynamicToolParams(connection, command, commandArgs, startPath, stderr)
	if !ok {
		return toolExecutionResult{exitCode: 1}
	}
	return runPlainTool(ctx, connection, command, params, stderr)
}

// resolveOneShotRequestDefault resolves an action the way a plain call would, writing nothing. An older catalog that
// does not know the action is rejected here, before Unity.
func resolveOneShotRequestDefault(
	connection unityipc.Connection, command string, action string, startPath string,
) (oneShotRequest, bool) {
	params, ok := resolveDynamicToolParams(connection, command, oneShotActionArgs(action), startPath, io.Discard)
	if !ok {
		return oneShotRequest{}, false
	}
	return oneShotRequest{command: command, action: action, params: params}, true
}

// sendOneShotRequestDefault sends a resolved request and writes nothing: the one-shot decides what the caller sees.
func sendOneShotRequestDefault(
	ctx context.Context,
	connection unityipc.Connection,
	request oneShotRequest,
) (toolExecutionResult, error) {
	result, _, err := sendPlainTool(ctx, connection, request.command, request.params, io.Discard, defaultConnectionRetryDeps())
	return result, err
}
