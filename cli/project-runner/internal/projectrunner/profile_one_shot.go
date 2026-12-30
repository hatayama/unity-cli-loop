package projectrunner

import (
	"context"
	"encoding/json"
	"fmt"
	"io"
	"strings"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/tooldocs"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	profileTriggerFailedErrorCode = "PROFILE_TRIGGER_FAILED"
	profileCancelledErrorCode     = "PROFILE_CANCELLED"
	profileSpinnerName            = "profile"
	profileDefaultSeconds         = 5
	profileMinSeconds             = 1
	// profileMaxSeconds is where Unity ends a measurement by itself.
	profileMaxSeconds = 60

	// profileLinesFlagName measures one method instead of the frames, also where it runs between two of them.
	profileLinesFlagName = "lines"

	// profileInterruptedParam tells Unity that the measurement was cut short, so that a later --compare does not read it.
	profileInterruptedParam = "Interrupted"

	// The stop evaluates every measured frame, which takes several seconds for a big game.
	profileStopTimeout = 60 * time.Second

	profileFocusedNote = "Unity updated too slowly behind other windows, so uloop brought it to the front while " +
		"measuring."
	profileFocusFailedNote = "Unity updated too slowly behind other windows, and uloop could not bring it to the front, " +
		"so there are fewer frames than in the game."
	profileTriggerBetweenFramesNote = "The trigger ran game code between two frames, so the time that code took at " +
		"once is not in the numbers; simulate-mouse-input and simulate-keyboard act inside a frame."
	profileStopBlockedSentence = "uloop profile could not end the measurement it started; it ends by itself after 60 s."
	profileStopDialogClosed    = "After the dialog is closed, run uloop profile --action stop to get the measurement."
)

// profileStartedWork is what a one-shot did before its stop request.
var profileStartedWork = earlierWork{
	done:       "The measurement was started and goes on in Unity; only its stop did not run.",
	nextAction: "Run `uloop profile --action stop` to end the measurement and get its numbers.",
}

var validateProfileTrigger = oneShotTriggerValidator("its own measurement", "no frame runs while it is paused")

// profileOptions is what the CLI-only flags ask for.
type profileOptions struct {
	seconds int
	trigger *oneShotTrigger
}

// profileTriggerReport is added to the answer as Trigger, so the caller sees what the trigger returned.
type profileTriggerReport struct {
	Command string                   `json:"Command"`
	Result  *pausePointTriggerResult `json:"Result,omitempty"`
}

// runProfileCommand runs profile. With --action it is the plain tool call; without it the command measures, waits,
// and answers in one call.
func runProfileCommand(
	ctx context.Context,
	connection unityipc.Connection,
	commandArgs []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	options, rest, err := parseProfileOptions(commandArgs)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, profileErrorContext(connection))
		return 1
	}
	if options == nil {
		return runDynamicProjectTool(ctx, connection, tooldocs.ProfileCommandName, commandArgs, startPath, stdout, stderr)
	}
	return runProfileOneShot(ctx, connection, *options, rest, startPath, stdout, stderr)
}

// parseProfileOptions takes the CLI-only flags out of args and returns the rest for Unity, or no options when
// --action drives the measurement by hand.
func parseProfileOptions(args []string) (*profileOptions, []string, error) {
	rest, values, err := extractOneShotFlags(args, tooldocs.ProfileSecondsFlagName, tooldocs.ProfileTriggerFlagName)
	if err != nil {
		return nil, nil, err
	}
	if hasFlag(rest, oneShotActionFlagName) {
		for _, name := range []string{tooldocs.ProfileSecondsFlagName, tooldocs.ProfileTriggerFlagName} {
			if values[name] != "" {
				return nil, nil, oneShotArgumentError(tooldocs.ProfileCommandName, "--"+name,
					fmt.Sprintf("--%s measures and answers in one command; with --action you decide yourself when it ends.", name),
					fmt.Sprintf("Drop --action, or drop --%s and run your commands between --action start and --action stop.", name))
			}
		}
		return nil, args, nil
	}

	options := profileOptions{seconds: profileDefaultSeconds}
	if value := values[tooldocs.ProfileSecondsFlagName]; value != "" {
		options.seconds, err = parseOneShotSeconds(tooldocs.ProfileCommandName, tooldocs.ProfileSecondsFlagName, value,
			[2]int{profileMinSeconds, profileMaxSeconds})
		if err != nil {
			return nil, nil, err
		}
	}
	if value := values[tooldocs.ProfileTriggerFlagName]; value != "" {
		command, triggerArgs, err := parseTriggerCommandValue(tooldocs.ProfileCommandName, value, validateProfileTrigger)
		if err != nil {
			return nil, nil, err
		}
		options.trigger = &oneShotTrigger{command: command, args: triggerArgs}
	}
	return &options, rest, nil
}

func hasFlag(args []string, name string) bool {
	for _, arg := range args {
		if isPausePointFlag(arg, name) {
			return true
		}
	}
	return false
}

// runProfileOneShot ends the measurement and gives the front back on every exit after a successful start, also after
// an interrupt: the Profiler belongs to the user, and Unity gives its settings back when the measurement ends.
func runProfileOneShot(
	ctx context.Context,
	connection unityipc.Connection,
	options profileOptions,
	rest []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	// Before start, because a stop that cannot be resolved must fail before anything is measured.
	stopRequest, ok := resolveOneShotRequest(connection, tooldocs.ProfileCommandName, oneShotStopAction, startPath)
	if !ok {
		clierrors.WriteClassifiedError(stderr, errOneShotRequestRejected, profileErrorContext(connection))
		return 1
	}
	startArgs := append(append([]string{}, rest...), oneShotActionArgs(oneShotStartAction)...)
	startResult := sendOneShotStart(ctx, connection, tooldocs.ProfileCommandName, startArgs, startPath, stderr)
	if startResult.exitCode != 0 {
		// Nothing is measured, so neither the trigger nor a stop is sent.
		return writeProfileAnswer(startResult, stdout)
	}

	savedEdits := &savedEditsNotes{}
	savedEdits.add(startResult.result)
	focusNote, giveFrontBack := focusThrottledOneShot(ctx, connection, tooldocs.ProfileCommandName, startResult.result,
		oneShotFocusNotes{focused: profileFocusedNote, failed: profileFocusFailedNote})
	defer giveFrontBack()

	spinner := clicore.NewToolSpinner(stderr, profileSpinnerName)
	var trigger *profileTriggerReport
	triggerFailed := false
	if options.trigger != nil {
		trigger = &profileTriggerReport{}
		trigger.Command, trigger.Result, triggerFailed = runOneShotTrigger(ctx, connection, *options.trigger, startPath)
	}
	outcome := waitOutOneShot(ctx, options.seconds, triggerFailed)
	if outcome.cancelled || outcome.triggerFailed {
		stopRequest = stopRequest.withParam(profileInterruptedParam, true)
	}
	stopResult, err := stopOneShot(ctx, connection, oneShotStop{
		request: stopRequest,
		timeout: profileStopTimeout,
		started: profileStartedWork,
		whenBlocked: oneShotStopBlockedText{
			stillRunning:     profileStopBlockedSentence,
			closedNextAction: profileStopDialogClosed,
		},
	})
	spinner.Stop()
	stopResult.result = savedEdits.complete(stopResult.result)
	if err == nil {
		isPartUnmeasured := trigger != nil && !triggerFailed && !hasFlag(rest, profileLinesFlagName) &&
			runsBetweenFrames(trigger.Command)
		stopResult.result, err = attachProfileReport(stopResult.result, trigger, isPartUnmeasured, focusNote)
	}
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, profileErrorContext(connection))
		return 1
	}
	return writeProfileOutcome(connection, outcome, stopResult, stdout, stderr)
}

func attachProfileReport(
	response json.RawMessage, trigger *profileTriggerReport, isPartUnmeasured bool, focusNote string,
) (json.RawMessage, error) {
	payload := response
	var err error
	if trigger != nil {
		payload, err = attachToResponse(payload, "Trigger", trigger)
	}
	if err == nil && isPartUnmeasured {
		payload, err = appendToMessage(payload, profileTriggerBetweenFramesNote)
	}
	if err == nil && focusNote != "" {
		payload, err = attachToResponse(payload, "FocusWindowNote", focusNote)
	}
	return payload, err
}

// runsBetweenFrames reports whether the command calls game code itself, from the Editor's own update, and not through
// the input the game reads in its next frame.
func runsBetweenFrames(commandLine string) bool {
	command, _, _ := strings.Cut(commandLine, " ")
	return command == "simulate-mouse-ui" || command == "execute-dynamic-code"
}

// appendToMessage puts the sentence on its own line, because the message can end with a command to copy.
func appendToMessage(response json.RawMessage, sentence string) (json.RawMessage, error) {
	view := struct{ Message string }{}
	if err := json.Unmarshal(response, &view); err != nil {
		return nil, err
	}
	return attachToResponse(response, "Message", view.Message+"\n"+sentence)
}

func writeProfileOutcome(
	connection unityipc.Connection,
	outcome oneShotOutcome,
	stopResult toolExecutionResult,
	stdout io.Writer,
	stderr io.Writer,
) int {
	if outcome.cancelled {
		clierrors.WriteErrorEnvelope(stderr, profileError(connection, profileCancelledErrorCode,
			"The command was cancelled; the measurement was ended and is attached.",
			"Run it again if the measurement does not cover the moment you need.", stopResult.result))
		return 1
	}
	if outcome.triggerFailed {
		clierrors.WriteErrorEnvelope(stderr, profileError(connection, profileTriggerFailedErrorCode,
			"The trigger command failed; the measurement was ended and is attached.",
			"Read Measurement.Trigger.Result for the reason, fix the trigger, and run it again.", stopResult.result))
		return 1
	}
	return writeProfileAnswer(stopResult, stdout)
}

func writeProfileAnswer(answer toolExecutionResult, stdout io.Writer) int {
	if len(answer.result) > 0 {
		clicore.WriteJSON(stdout, answer.result)
	}
	return answer.exitCode
}

func profileError(
	connection unityipc.Connection, code string, message string, nextAction string, measurement json.RawMessage,
) clierrors.CLIError {
	return clierrors.CLIError{
		ErrorCode:   code,
		Phase:       clierrors.ErrorPhaseExecution,
		Message:     message,
		ProjectRoot: connection.ProjectRoot,
		Command:     tooldocs.ProfileCommandName,
		NextActions: []string{nextAction},
		Details:     map[string]any{"Measurement": measurement},
	}
}

func profileErrorContext(connection unityipc.Connection) clierrors.ErrorContext {
	return clierrors.ErrorContext{ProjectRoot: connection.ProjectRoot, Command: tooldocs.ProfileCommandName}
}
