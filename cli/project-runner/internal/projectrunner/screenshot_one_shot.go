package projectrunner

import (
	"context"
	"encoding/json"
	"errors"
	"io"
	"math"
	"strconv"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/tooldocs"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	screenshotTriggerFailedErrorCode = "SCREENSHOT_TRIGGER_FAILED"
	screenshotCancelledErrorCode     = "SCREENSHOT_CANCELLED"
	screenshotMaxDelaySeconds        = 60.0
)

// Injection points so tests can drive the one-shot without a Unity connection.
var (
	resolveScreenshotParams = resolveScreenshotParamsDefault
	sendScreenshotCapture   = sendScreenshotCaptureDefault
	waitForScreenshotDelay  = waitContextDuration
)

// screenshotOneShotOptions are the CLI-only flags of screenshot.
type screenshotOneShotOptions struct {
	requested      bool
	hasTrigger     bool
	triggerCommand string
	triggerArgs    []string
	delaySeconds   float64
}

// screenshotTriggerReport is added to the capture response as Trigger so the caller sees what ran
// before the capture.
type screenshotTriggerReport struct {
	Command      string                   `json:"Command,omitempty"`
	DelaySeconds float64                  `json:"DelaySeconds"`
	Result       *pausePointTriggerResult `json:"Result,omitempty"`
}

// screenshotTriggerRanWork is what a screenshot with --trigger did before its capture.
var screenshotTriggerRanWork = earlierWork{
	done: "The trigger had already run; no screenshot was taken.",
	nextAction: "Run `uloop screenshot` without --trigger to capture what Unity shows now; running the same command again " +
		"runs the trigger a second time.",
}

// runScreenshotCommand runs screenshot. Without --trigger or --delay-seconds it is the plain tool call;
// with either it runs the trigger, waits the delay, and then captures, all in this one process, so the
// capture follows the trigger without the start-up time of another uloop command.
func runScreenshotCommand(
	ctx context.Context,
	connection unityipc.Connection,
	commandArgs []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	errorContext := clierrors.ErrorContext{ProjectRoot: connection.ProjectRoot, Command: tooldocs.ScreenshotCommandName}
	options, rest, err := parseScreenshotOneShotOptions(commandArgs)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, errorContext)
		return 1
	}
	if !options.requested {
		params, ok := resolveScreenshotParams(connection, commandArgs, startPath, stderr)
		if !ok {
			return 1
		}
		return writeScreenshotCapture(sendScreenshotCapture(ctx, connection, params, stderr), stdout)
	}
	// Why before the trigger: resolving reads the tool catalog, which can take a noticeable share of a
	// second, and after the delay it would push the capture past the moment asked for.
	params, ok := resolveScreenshotParams(connection, rest, startPath, stderr)
	if !ok {
		return 1
	}

	report := screenshotTriggerReport{DelaySeconds: options.delaySeconds}
	if options.hasTrigger {
		report.Command = pausePointTriggerCommandString(options.triggerCommand, options.triggerArgs)
		report.Result = runPausePointTriggerSync(ctx, connection, startPath, options.triggerCommand, options.triggerArgs, report.Command)
		if ctx.Err() == nil && recordVideoTriggerFailed(report.Result) {
			clierrors.WriteErrorEnvelope(stderr, screenshotOneShotError(connection, screenshotTriggerFailedErrorCode,
				"The trigger command failed, so no screenshot was taken.",
				"Read Details.Trigger.Result for the reason, fix the trigger, and re-run.", report))
			return 1
		}
	}
	if ctx.Err() != nil || waitForScreenshotDelay(ctx, screenshotDelayDuration(options.delaySeconds)) != nil {
		clierrors.WriteErrorEnvelope(stderr, screenshotOneShotError(connection, screenshotCancelledErrorCode,
			"The screenshot was cancelled before the capture.", "Re-run the screenshot.", report))
		return 1
	}

	captureCtx := ctx
	if options.hasTrigger {
		captureCtx = withEarlierWork(ctx, screenshotTriggerRanWork)
	}
	capture := sendScreenshotCapture(captureCtx, connection, params, stderr)
	if capture.exitCode == 0 && len(capture.result) > 0 {
		payload, err := attachScreenshotTriggerReport(capture.result, report)
		if err != nil {
			clierrors.WriteClassifiedError(stderr, err, errorContext)
			return 1
		}
		capture.result = payload
	}
	return writeScreenshotCapture(capture, stdout)
}

func writeScreenshotCapture(capture toolExecutionResult, stdout io.Writer) int {
	if len(capture.result) > 0 {
		clicore.WriteJSON(stdout, capture.result)
	}
	return capture.exitCode
}

func screenshotDelayDuration(seconds float64) time.Duration {
	return time.Duration(math.Round(seconds * float64(time.Second)))
}

func attachScreenshotTriggerReport(response json.RawMessage, report screenshotTriggerReport) (json.RawMessage, error) {
	fields := map[string]json.RawMessage{}
	if err := json.Unmarshal(response, &fields); err != nil {
		return nil, err
	}
	if fields == nil {
		return nil, errors.New("screenshot response must be a JSON object")
	}
	encoded, err := json.Marshal(report)
	if err != nil {
		return nil, err
	}
	fields["Trigger"] = encoded
	return json.Marshal(fields)
}

func screenshotOneShotError(
	connection unityipc.Connection, code string, message string, nextAction string, report screenshotTriggerReport,
) clierrors.CLIError {
	return clierrors.CLIError{
		ErrorCode:   code,
		Phase:       clierrors.ErrorPhaseExecution,
		Message:     message,
		ProjectRoot: connection.ProjectRoot,
		Command:     tooldocs.ScreenshotCommandName,
		NextActions: []string{nextAction},
		Details:     map[string]any{"Trigger": report},
	}
}

// resolveScreenshotParams turns the screenshot arguments into request parameters, writing argument errors
// to stderr the way the plain call does.
func resolveScreenshotParamsDefault(
	connection unityipc.Connection, commandArgs []string, startPath string, stderr io.Writer,
) (map[string]any, bool) {
	return resolveDynamicToolParams(connection, tooldocs.ScreenshotCommandName, commandArgs, startPath, stderr)
}

// sendScreenshotCaptureDefault sends the screenshot request and returns its response unwritten.
func sendScreenshotCaptureDefault(
	ctx context.Context, connection unityipc.Connection, params map[string]any, stderr io.Writer,
) toolExecutionResult {
	return runPlainTool(ctx, connection, tooldocs.ScreenshotCommandName, params, stderr)
}

// parseScreenshotOneShotOptions takes the CLI-only flags out of args and returns the rest for Unity.
func parseScreenshotOneShotOptions(args []string) (screenshotOneShotOptions, []string, error) {
	rest := make([]string, 0, len(args))
	options := screenshotOneShotOptions{}
	for index := 0; index < len(args); index++ {
		arg := args[index]
		if !isPausePointFlag(arg, tooldocs.ScreenshotTriggerFlagName) &&
			!isPausePointFlag(arg, tooldocs.ScreenshotDelaySecondsFlagName) {
			rest = append(rest, arg)
			continue
		}
		name, value, consumedNext, err := clicore.ParseFlagValue(arg, args, index)
		if err != nil {
			return screenshotOneShotOptions{}, nil, err
		}
		if consumedNext {
			index++
		}
		// An empty value usually comes from an unset shell variable; reading it as an absent flag
		// would silently take the screenshot at the wrong moment.
		if value == "" {
			return screenshotOneShotOptions{}, nil, clierrors.MissingValueArgumentError("--" + name)
		}
		options.requested = true
		if err := applyScreenshotOneShotFlag(&options, name, value); err != nil {
			return screenshotOneShotOptions{}, nil, err
		}
	}
	return options, rest, nil
}

func applyScreenshotOneShotFlag(options *screenshotOneShotOptions, name string, value string) error {
	if name == tooldocs.ScreenshotDelaySecondsFlagName {
		seconds, err := strconv.ParseFloat(value, 64)
		if err != nil || math.IsNaN(seconds) || seconds < 0 || seconds > screenshotMaxDelaySeconds {
			return screenshotArgumentError("--"+name, "--delay-seconds must be a number from 0 to 60.",
				"Pass the seconds to wait, for example --delay-seconds 0.5.")
		}
		options.delaySeconds = seconds
		return nil
	}
	triggerCommand, triggerArgs, err := parseTriggerCommandValue(tooldocs.ScreenshotCommandName, value, validateScreenshotTrigger)
	if err != nil {
		return err
	}
	options.hasTrigger = true
	options.triggerCommand = triggerCommand
	options.triggerArgs = triggerArgs
	return nil
}

// validateScreenshotTrigger rejects a screenshot trigger, which would capture before the capture.
func validateScreenshotTrigger(_ string, triggerCommand string, _ []string) error {
	if triggerCommand != tooldocs.ScreenshotCommandName {
		return nil
	}
	return screenshotArgumentError("--"+tooldocs.ScreenshotTriggerFlagName,
		"--trigger cannot run screenshot.",
		"Pass a command that performs an action, for example simulate-keyboard.")
}

func screenshotArgumentError(option string, message string, nextAction string) error {
	return &clierrors.ArgumentError{
		Message:     message,
		Option:      option,
		Command:     tooldocs.ScreenshotCommandName,
		NextActions: []string{nextAction},
	}
}
