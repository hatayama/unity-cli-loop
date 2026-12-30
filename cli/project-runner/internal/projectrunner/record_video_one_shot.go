package projectrunner

import (
	"context"
	"encoding/json"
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

	recordVideoOneShotStopTimeout = 10 * time.Second

	recordVideoMarkWarning = "The recording did not accept the mark (it may have stopped before the trigger returned, " +
		"or the Unity package predates --action mark); the burst sheet is anchored on the largest change instead."
	recordVideoFocusedNote = "Unity updated too slowly behind other windows to keep the frame rate, so uloop brought it " +
		"to the front while recording."
	recordVideoFocusFailedNote = "Unity updated too slowly behind other windows to keep the frame rate, and uloop could " +
		"not bring it to the front, so frames are missing from this clip."
	recordVideoStopBlockedSentence = "uloop record-video could not stop the recording it started; the recording goes on " +
		"in Unity."
	recordVideoStopDialogClosedNextAction = "After the dialog is closed, run uloop record-video --action stop to stop " +
		"the recording and get its files."
	recordVideoPausingAwaitWarning = "The pause point paused Play Mode; frames after the hit are identical. " +
		"Use --mode trace when recording."
)

// recordVideoStartedWork is what a one-shot did before its stop request.
var recordVideoStartedWork = earlierWork{
	done:       "The recording was started and goes on in Unity; only its stop did not run.",
	nextAction: "Run `uloop record-video --action stop` to stop the recording and get its files.",
}

// waitForRecordVideoLead is an injection point so tests need not wait.
var waitForRecordVideoLead = waitContextDuration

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
	ctx, savedEdits := withSavedEditsNotes(ctx)
	report := recordVideoOneShotReport{Seconds: options.seconds}
	// Why before start: resolving reads the tool catalog, which takes long enough to put the mark well
	// after the trigger returned, and a stop that cannot be resolved must fail before anything records.
	requests, ok := resolveRecordVideoOneShotRequests(connection, options.hasTrigger, startPath)
	if !ok {
		clierrors.WriteClassifiedError(stderr, errOneShotRequestRejected, recordVideoErrorContext(connection))
		return 1
	}
	startResult := sendOneShotStart(ctx, connection, tooldocs.RecordVideoCommandName, recordVideoStartArgs(rest), startPath, stderr)
	if startResult.exitCode != 0 {
		// Nothing is recording, so neither the trigger nor a stop is sent.
		if len(startResult.result) > 0 {
			clicore.WriteJSON(stdout, startResult.result)
		}
		return startResult.exitCode
	}

	savedEdits.add(startResult.result)
	report.SizeNote = recordVideoStartSizeNote(startResult.result)
	focusNote, giveFrontBack := focusThrottledOneShot(ctx, connection, tooldocs.RecordVideoCommandName, startResult.result,
		oneShotFocusNotes{focused: recordVideoFocusedNote, failed: recordVideoFocusFailedNote})
	report.FocusWindowNote = focusNote
	defer giveFrontBack()

	spinner := clicore.NewToolSpinner(stderr, recordVideoOneShotSpinnerName)
	outcome := runRecordVideoOneShotBetweenStartAndStop(ctx, connection, options, requests, startPath, &report)
	stopResult, stopErr := stopOneShot(ctx, connection, oneShotStop{
		request: requests.stop,
		timeout: recordVideoOneShotStopTimeout,
		started: recordVideoStartedWork,
		whenBlocked: oneShotStopBlockedText{
			stillRunning:     recordVideoStopBlockedSentence,
			closedNextAction: recordVideoStopDialogClosedNextAction,
		},
	})
	spinner.Stop()
	stopResult.result = savedEdits.complete(stopResult.result)

	return writeRecordVideoOneShotResult(connection, report, outcome, stopResult, stopErr, stdout, stderr)
}

func runRecordVideoOneShotBetweenStartAndStop(
	ctx context.Context,
	connection unityipc.Connection,
	options recordVideoOneShotOptions,
	requests recordVideoOneShotRequests,
	startPath string,
	report *recordVideoOneShotReport,
) oneShotOutcome {
	triggerFailed := false
	if options.hasTrigger {
		if waitForRecordVideoLead(ctx, time.Duration(options.leadSeconds*float64(time.Second))) != nil {
			return oneShotOutcome{cancelled: true}
		}
		triggerFailed = runRecordVideoOneShotTrigger(ctx, connection, options, requests.mark, startPath, report)
	}

	return waitOutOneShot(ctx, options.seconds, triggerFailed)
}

// runRecordVideoOneShotTrigger runs the trigger and, when it succeeded, marks the recording: the
// moment the trigger returns is the moment worth seeing, and Unity cannot know it on its own.
// It reports whether the trigger failed; a cancellation is not a trigger failure.
func runRecordVideoOneShotTrigger(
	ctx context.Context,
	connection unityipc.Connection,
	options recordVideoOneShotOptions,
	markRequest oneShotRequest,
	startPath string,
	report *recordVideoOneShotReport,
) bool {
	commandString, result, failed := runOneShotTrigger(ctx, connection, options.trigger, startPath)
	report.TriggerCommand = commandString
	report.TriggerResult = result
	if ctx.Err() != nil || failed {
		return failed
	}

	// A mark that is not accepted only loses the anchor; the recording itself is still worth returning.
	accepted := false
	if markRequest.action != "" {
		markResult, markErr := sendOneShotRequest(ctx, connection, markRequest)
		noteSavedEdits(ctx, markResult.result)
		accepted = markErr == nil && markResult.exitCode == 0
	}
	report.MarkAccepted = &accepted
	report.Warning = recordVideoOneShotWarning(accepted, options.trigger.command, result)
	return false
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
	outcome oneShotOutcome,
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
	payload, err := attachToResponse(stopResult.result, "OneShot", report)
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
	return append(append([]string{}, rest...), oneShotActionArgs(oneShotStartAction)...)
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

// recordVideoOneShotRequests are the requests a one-shot sends after start.
type recordVideoOneShotRequests struct {
	mark oneShotRequest
	stop oneShotRequest
}

// resolveRecordVideoOneShotRequests resolves stop, and mark when there is a trigger. It fails only when stop
// cannot be resolved: a mark an older catalog does not know only loses the burst anchor.
func resolveRecordVideoOneShotRequests(
	connection unityipc.Connection, hasTrigger bool, startPath string,
) (recordVideoOneShotRequests, bool) {
	requests := recordVideoOneShotRequests{}
	if hasTrigger {
		if mark, ok := resolveOneShotRequest(connection, tooldocs.RecordVideoCommandName, "mark", startPath); ok {
			requests.mark = mark
		}
	}
	stop, ok := resolveOneShotRequest(connection, tooldocs.RecordVideoCommandName, oneShotStopAction, startPath)
	if !ok {
		return recordVideoOneShotRequests{}, false
	}
	requests.stop = stop
	return requests, true
}
