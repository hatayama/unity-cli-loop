package projectrunner

import (
	"context"
	"encoding/json"
	"errors"
	"io"
	"strings"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/tooldocs"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	recordVideoStopFailedErrorCode    = "RECORD_VIDEO_STOP_FAILED"
	recordVideoTriggerFailedErrorCode = "RECORD_VIDEO_TRIGGER_FAILED"
	recordVideoCancelledErrorCode     = "RECORD_VIDEO_CANCELLED"
	recordVideoOneShotSpinnerName     = "record-video one-shot"

	// The stop must outlive the caller's context so a cancelled one-shot never leaves the recording
	// running; this bounds how long that last request may take on its own.
	recordVideoOneShotStopTimeout = 10 * time.Second

	recordVideoMarkWarning = "The recording did not accept the mark (it may have stopped before the trigger returned, " +
		"or the Unity package predates --action mark); the burst sheet is anchored on the largest change instead."
	recordVideoPausingAwaitWarning = "The pause point paused Play Mode; frames after the hit are identical. " +
		"Use --mode trace when recording."
)

// recordVideoStartedWork is what a one-shot did before its stop request.
var recordVideoStartedWork = earlierWork{
	done:       "The recording was started and goes on in Unity; only its stop did not run.",
	nextAction: "Run `uloop record-video --action stop` to stop the recording and get its files.",
}

// Injection points so tests can drive the one-shot's request sequence without a Unity connection.
var (
	sendRecordVideoStart      = sendRecordVideoStartDefault
	resolveRecordVideoRequest = resolveRecordVideoRequestDefault
	sendRecordVideoRequest    = sendRecordVideoRequestDefault
	waitForRecordVideo        = waitContextDuration
	waitForRecordVideoLead    = waitContextDuration
)

// errRecordVideoRequestRejected reports that a one-shot's own mark or stop request did not get past
// argument building; its envelope was discarded because the one-shot reports the outcome itself.
var errRecordVideoRequestRejected = errors.New("the record-video request was rejected before it reached Unity")

// recordVideoOneShotReport is added to the stop response as OneShot so the caller sees what the
// one-shot did around the recording.
type recordVideoOneShotReport struct {
	Seconds int `json:"Seconds"`
	// SizeNote is the start response's note on an odd-sized source padded to an even size.
	SizeNote string `json:"SizeNote,omitempty"`
	// FocusWindowNote is set only when Unity was too slow behind other windows, and says what was done about it.
	FocusWindowNote string                   `json:"FocusWindowNote,omitempty"`
	TriggerCommand  string                   `json:"TriggerCommand,omitempty"`
	TriggerResult   *pausePointTriggerResult `json:"TriggerResult,omitempty"`
	MarkAccepted    *bool                    `json:"MarkAccepted,omitempty"`
	Warning         string                   `json:"Warning,omitempty"`
}

// recordVideoOneShotOutcome is how the steps between start and stop ended.
type recordVideoOneShotOutcome struct {
	triggerFailed bool
	cancelled     bool
}

// runRecordVideoCommand runs record-video. Without --seconds or --trigger it is the plain tool call;
// with either it records one clip in a single command: start, the trigger, a mark, a wait, and stop.
func runRecordVideoCommand(
	ctx context.Context,
	connection unityipc.Connection,
	commandArgs []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	extract, err := parseRecordVideoExtractOptions(commandArgs)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, recordVideoErrorContext(connection))
		return 1
	}
	if extract.requested {
		return runRecordVideoExtract(ctx, connection, extract, startPath, stdout, stderr)
	}

	options, rest, err := parseRecordVideoOneShotOptions(commandArgs)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, recordVideoErrorContext(connection))
		return 1
	}
	if !options.oneShot {
		return runDynamicProjectTool(ctx, connection, tooldocs.RecordVideoCommandName, commandArgs, startPath, stdout, stderr)
	}
	return runRecordVideoOneShot(ctx, connection, options, rest, startPath, stdout, stderr)
}

// runRecordVideoOneShot keeps two invariants on every exit after a successful start, with contexts the
// caller's cancellation cannot cut short: the recording is stopped by this command, and an Editor it
// brought to the front gives the front back.
func runRecordVideoOneShot(
	ctx context.Context,
	connection unityipc.Connection,
	options recordVideoOneShotOptions,
	rest []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	report := recordVideoOneShotReport{Seconds: options.seconds}
	// Why before start: resolving reads the tool catalog, which takes long enough to put the mark well
	// after the trigger returned, and a stop that cannot be resolved must fail before anything records.
	requests, ok := resolveRecordVideoOneShotRequests(connection, options.hasTrigger, startPath)
	if !ok {
		clierrors.WriteClassifiedError(stderr, errRecordVideoRequestRejected, recordVideoErrorContext(connection))
		return 1
	}
	startResult := sendRecordVideoStart(ctx, connection, recordVideoStartArgs(rest), startPath, stderr)
	if startResult.exitCode != 0 {
		// Nothing is recording, so neither the trigger nor a stop is sent.
		if len(startResult.result) > 0 {
			clicore.WriteJSON(stdout, startResult.result)
		}
		return startResult.exitCode
	}

	report.SizeNote = recordVideoStartSizeNote(startResult.result)
	giveFrontBack := focusThrottledRecording(ctx, connection, startResult.result, &report)
	defer giveFrontBack()

	spinner := clicore.NewToolSpinner(stderr, recordVideoOneShotSpinnerName)
	outcome := runRecordVideoOneShotBetweenStartAndStop(ctx, connection, options, requests, startPath, &report)
	stopCtx, cancel := recordVideoStopContext(ctx)
	defer cancel()
	stopResult, stopErr := sendRecordVideoRequest(withEarlierWork(stopCtx, recordVideoStartedWork), connection, requests.stop)
	stopErr = recordingStopBlockedByDialog(stopErr)
	spinner.Stop()

	return writeRecordVideoOneShotResult(connection, report, outcome, stopResult, stopErr, stdout, stderr)
}

// recordVideoStopContext outlives an interrupt by recordVideoOneShotStopTimeout, so an interrupted
// one-shot still stops its recording. Why no limit before an interrupt: a command that got in between
// may hold the Editor, and a stop that gave up on it would leave the recording running.
func recordVideoStopContext(ctx context.Context) (context.Context, context.CancelFunc) {
	stopCtx, cancel := context.WithCancel(context.WithoutCancel(ctx))
	stopWatching := context.AfterFunc(ctx, func() {
		time.AfterFunc(recordVideoOneShotStopTimeout, cancel)
	})
	return stopCtx, func() {
		stopWatching()
		cancel()
	}
}

func runRecordVideoOneShotBetweenStartAndStop(
	ctx context.Context,
	connection unityipc.Connection,
	options recordVideoOneShotOptions,
	requests recordVideoOneShotRequests,
	startPath string,
	report *recordVideoOneShotReport,
) recordVideoOneShotOutcome {
	triggerFailed := false
	if options.hasTrigger {
		if waitForRecordVideoLead(ctx, time.Duration(options.leadSeconds*float64(time.Second))) != nil {
			return recordVideoOneShotOutcome{cancelled: true}
		}
		triggerFailed = runRecordVideoOneShotTrigger(ctx, connection, options, requests.mark, startPath, report)
	}

	var waitErr error
	// A failed trigger means nothing happened worth waiting for; stop at once.
	if ctx.Err() == nil && !triggerFailed {
		waitErr = waitForRecordVideo(ctx, time.Duration(options.seconds)*time.Second)
	}
	return recordVideoOneShotOutcome{
		triggerFailed: triggerFailed,
		cancelled:     ctx.Err() != nil || waitErr != nil,
	}
}

// runRecordVideoOneShotTrigger runs the trigger and, when it succeeded, marks the recording: the
// moment the trigger returns is the moment worth seeing, and Unity cannot know it on its own.
// It reports whether the trigger failed; a cancellation is not a trigger failure.
func runRecordVideoOneShotTrigger(
	ctx context.Context,
	connection unityipc.Connection,
	options recordVideoOneShotOptions,
	markRequest recordVideoRequest,
	startPath string,
	report *recordVideoOneShotReport,
) bool {
	commandString := pausePointTriggerCommandString(options.triggerCommand, options.triggerArgs)
	report.TriggerCommand = commandString
	result := runPausePointTriggerSync(ctx, connection, startPath, options.triggerCommand, options.triggerArgs, commandString)
	report.TriggerResult = result
	if ctx.Err() != nil {
		return false
	}
	if recordVideoTriggerFailed(result) {
		return true
	}

	// A mark that is not accepted only loses the anchor; the recording itself is still worth returning.
	accepted := false
	if markRequest.action != "" {
		markResult, markErr := sendRecordVideoRequest(ctx, connection, markRequest)
		accepted = markErr == nil && markResult.exitCode == 0
	}
	report.MarkAccepted = &accepted
	report.Warning = recordVideoOneShotWarning(accepted, options.triggerCommand, result)
	return false
}

// recordVideoTriggerFailed treats every Success:false as a failure, unlike the pause-point wait
// (which only gives up on a pre-execution rejection): a recording shows the result of the action,
// so an action that reported failure leaves nothing to look at.
func recordVideoTriggerFailed(result *pausePointTriggerResult) bool {
	if pausePointTriggerRejectedBeforeExecution(result) {
		return true
	}
	if result == nil || !result.Completed || result.Error != "" {
		return true
	}
	response, ok := decodePausePointTriggerResponse(result)
	return ok && response.Success != nil && !*response.Success
}

func recordVideoOneShotWarning(markAccepted bool, triggerCommand string, result *pausePointTriggerResult) string {
	warnings := make([]string, 0, 2)
	if !markAccepted {
		warnings = append(warnings, recordVideoMarkWarning)
	}
	if triggerCommand == clicore.PausePointAwaitCommandName && recordVideoAwaitTriggerPaused(result) {
		warnings = append(warnings, recordVideoPausingAwaitWarning)
	}
	return strings.Join(warnings, " ")
}

// recordVideoAwaitTriggerPaused reports whether an await-pause-point trigger waited on a pause point
// whose mode pauses Play Mode. An unknown mode is not reported: guessing would be worse than silence.
func recordVideoAwaitTriggerPaused(result *pausePointTriggerResult) bool {
	if result == nil || len(result.Response) == 0 {
		return false
	}
	view := struct {
		Mode string `json:"Mode"`
	}{}
	if err := json.Unmarshal(result.Response, &view); err != nil {
		return false
	}
	return view.Mode != "" && !strings.EqualFold(view.Mode, pausePointTraceMode)
}

func writeRecordVideoOneShotResult(
	connection unityipc.Connection,
	report recordVideoOneShotReport,
	outcome recordVideoOneShotOutcome,
	stopResult toolExecutionResult,
	stopErr error,
	stdout io.Writer,
	stderr io.Writer,
) int {
	errorContext := recordVideoErrorContext(connection)
	if stopErr != nil {
		clierrors.WriteClassifiedError(stderr, stopErr, errorContext)
		return 1
	}
	payload, err := attachRecordVideoOneShotReport(stopResult.result, report)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, errorContext)
		return 1
	}

	// Checked first: a stop that did not stop anything (for example another caller stopped the
	// recording during the wait) must not read as "recorded and stopped" under any other outcome.
	if stopResult.exitCode != 0 {
		clierrors.WriteErrorEnvelope(stderr, recordVideoOneShotError(connection, recordVideoStopFailedErrorCode,
			"The one-shot recording was not stopped by this command; see Recording.",
			"Read Recording for the stop response, then check record-video --action status.", payload))
		return 1
	}
	if outcome.cancelled {
		clierrors.WriteErrorEnvelope(stderr, recordVideoOneShotError(connection, recordVideoCancelledErrorCode,
			"The one-shot was cancelled; the recording was stopped and is attached.",
			"Re-run the one-shot if the recording does not cover the moment you need.", payload))
		return 1
	}
	if outcome.triggerFailed {
		clierrors.WriteErrorEnvelope(stderr, recordVideoOneShotError(connection, recordVideoTriggerFailedErrorCode,
			"The trigger command failed; the recording was stopped and is attached.",
			"Read Recording.OneShot.TriggerResult for the reason, fix the trigger, and re-run.", payload))
		return 1
	}
	clicore.WriteJSON(stdout, payload)
	return 0
}

func attachRecordVideoOneShotReport(stopResponse json.RawMessage, report recordVideoOneShotReport) (json.RawMessage, error) {
	fields := map[string]json.RawMessage{}
	if err := json.Unmarshal(stopResponse, &fields); err != nil {
		return nil, err
	}
	if fields == nil {
		return nil, errors.New("record-video stop response must be a JSON object")
	}
	encoded, err := json.Marshal(report)
	if err != nil {
		return nil, err
	}
	fields["OneShot"] = encoded
	return json.Marshal(fields)
}

func recordVideoOneShotError(
	connection unityipc.Connection,
	code string,
	message string,
	nextAction string,
	payload json.RawMessage,
) clierrors.CLIError {
	return clierrors.CLIError{
		ErrorCode:   code,
		Phase:       clierrors.ErrorPhaseExecution,
		Message:     message,
		ProjectRoot: connection.ProjectRoot,
		Command:     tooldocs.RecordVideoCommandName,
		NextActions: []string{nextAction},
		Details:     map[string]any{"Recording": payload},
	}
}

func recordVideoErrorContext(connection unityipc.Connection) clierrors.ErrorContext {
	return clierrors.ErrorContext{ProjectRoot: connection.ProjectRoot, Command: tooldocs.RecordVideoCommandName}
}

// recordVideoStartArgs adds --action start unless the caller already passed it; parsing already
// rejected any other action for a one-shot.
func recordVideoStartArgs(rest []string) []string {
	action, _, err := findRecordVideoActionAndMaxDuration(rest)
	if err == nil && action != "" {
		return rest
	}
	return append(append([]string{}, rest...), recordVideoActionArgs(recordVideoStartAction)...)
}

func recordVideoActionArgs(action string) []string {
	return []string{"--" + recordVideoActionFlagName, action}
}

// sendRecordVideoStartDefault sends start as a plain record-video call does and writes failures to
// stderr the same way. The response is returned unwritten: on success the one-shot prints the stop
// response instead, and on failure the caller prints it exactly as the plain call would.
func sendRecordVideoStartDefault(
	ctx context.Context,
	connection unityipc.Connection,
	commandArgs []string,
	startPath string,
	stderr io.Writer,
) toolExecutionResult {
	params, ok := resolveDynamicToolParams(connection, tooldocs.RecordVideoCommandName, commandArgs, startPath, stderr)
	if !ok {
		return toolExecutionResult{exitCode: 1}
	}
	return runPlainTool(ctx, connection, tooldocs.RecordVideoCommandName, params, stderr)
}

func recordVideoStartSizeNote(startResponse json.RawMessage) string {
	view := struct {
		SizeNote string `json:"SizeNote"`
	}{}
	if json.Unmarshal(startResponse, &view) != nil {
		return ""
	}
	return view.SizeNote
}

// recordVideoRequest is a mark or stop whose parameters were resolved ahead of time. A zero value is a
// request the catalog could not resolve.
type recordVideoRequest struct {
	action string
	params map[string]any
}

// recordVideoOneShotRequests are the requests a one-shot sends after start.
type recordVideoOneShotRequests struct {
	mark recordVideoRequest
	stop recordVideoRequest
}

// resolveRecordVideoOneShotRequests resolves stop, and mark when there is a trigger. It fails only when stop
// cannot be resolved: a mark an older catalog does not know only loses the burst anchor.
func resolveRecordVideoOneShotRequests(
	connection unityipc.Connection, hasTrigger bool, startPath string,
) (recordVideoOneShotRequests, bool) {
	requests := recordVideoOneShotRequests{}
	if hasTrigger {
		if mark, ok := resolveRecordVideoRequest(connection, "mark", startPath); ok {
			requests.mark = mark
		}
	}
	stop, ok := resolveRecordVideoRequest(connection, "stop", startPath)
	if !ok {
		return recordVideoOneShotRequests{}, false
	}
	requests.stop = stop
	return requests, true
}

// resolveRecordVideoRequestDefault resolves a mark or stop the way a plain call would, writing nothing. An
// older catalog that does not know the action is rejected here, before Unity.
func resolveRecordVideoRequestDefault(connection unityipc.Connection, action string, startPath string) (recordVideoRequest, bool) {
	params, ok := resolveDynamicToolParams(connection, tooldocs.RecordVideoCommandName, recordVideoActionArgs(action), startPath, io.Discard)
	if !ok {
		return recordVideoRequest{}, false
	}
	return recordVideoRequest{action: action, params: params}, true
}

// sendRecordVideoRequestDefault sends a resolved mark or stop and writes nothing: the one-shot decides what
// the caller sees.
func sendRecordVideoRequestDefault(
	ctx context.Context,
	connection unityipc.Connection,
	request recordVideoRequest,
) (toolExecutionResult, error) {
	result, _, err := sendPlainTool(ctx, connection, tooldocs.RecordVideoCommandName, request.params, io.Discard, defaultConnectionRetryDeps())
	return result, err
}
