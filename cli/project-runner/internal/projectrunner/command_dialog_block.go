package projectrunner

import (
	"context"
	"errors"
	"fmt"
	"strings"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	commandDialogClosedNextAction = "After the dialog is closed, run the command again."
	// startedCommandDialogClosedNextAction is the last step of a command that had already started,
	// for the commands that have no step of their own.
	startedCommandDialogClosedNextAction = "After the dialog is closed, run uloop status; when it reports Ready, " +
		"check whether the command took effect before running it again."
	compileDialogClosedNextAction = "After the dialog is closed, run uloop compile again; " +
		"it reattaches to the compile that is still running."
	executeDynamicCodeDialogClosedNextAction = "After the dialog is closed, the snippet finishes in Unity but its " +
		"result is not returned; run uloop status, then check the effect before running it again."
	controlPlayModeDialogClosedNextAction = "After the dialog is closed, run uloop control-play-mode --action Status " +
		"to see the state it reached."
	// commandNotRunDetailKey is true in Details when the command is known not to have run: Unity gave up
	// waiting for its main thread before running it, or uloop never sent it. Absent otherwise, including
	// when it is unknown whether the command started.
	commandNotRunDetailKey = "CommandNotRun"
	// The pause-point wait ends in uloop only; the marker stays armed in Unity, and a repeated --trigger
	// would send the trigger again.
	// pausePointDialogIDDetailKey holds the awaited marker's id in the pause-point wait's Details.
	pausePointDialogIDDetailKey            = "PausePointId"
	pausePointDialogClosedNextActionFormat = "After the dialog is closed, run uloop pause-point-status --id %[1]s to see " +
		"whether the marker was hit; if it is still waiting, run uloop await-pause-point --id %[1]s again without --trigger."
	startedCommandStoppedFormat = "uloop %s stopped waiting; the command had already started and continues in " +
		"Unity once the dialog is closed."
	// The heartbeat wait gives up on the response itself, so it cannot promise the command goes on.
	heartbeatStoppedFormat = "uloop %s stopped waiting; the command had already started, and uloop no longer " +
		"waits for its result. Closing the dialog lets Unity go on, and the command may still finish there."
	neutralStoppedFormat = "uloop %s stopped waiting."
)

// blockedByDialogError reports that a modal dialog keeps a command from going on: the dialog holds
// Unity's main thread until someone answers it, and the agent cannot answer it while uloop waits.
type blockedByDialogError struct {
	command string
	// dialogs is what the Editor or Unity's windows reported, frontmost first; never empty.
	dialogs []statusDialog
	// canPress is whether uloop press-dialog-button works on this operating system.
	canPress bool
	// notRun is Unity's main_thread_blocked answer when Unity gave up waiting for its main thread
	// before the command ran. The other fields below are unused then.
	notRun error
	// notSent is true when uloop found the dialog before sending the command, so Unity never saw it.
	notSent bool
	// stopped is the sentence after the dialog sentence: what uloop stopped and what became of the
	// command.
	stopped          string
	closedNextAction string
	// afterClosedNextActions follow the closed step, for a wait that has more to say about it.
	afterClosedNextActions []string
	phase                  string
	safeToRetry            bool
	// details are the replaced error's details, kept beside Dialogs.
	details map[string]any
}

// hotReloadWaitBlockedByDialog is the error of hot-reload's waits before it applies.
func hotReloadWaitBlockedByDialog(dialogs []statusDialog, canPress bool) blockedByDialogError {
	return blockedByDialogError{
		command:          hotReloadCommandName,
		dialogs:          dialogs,
		canPress:         canPress,
		stopped:          "uloop hot-reload stopped waiting, and nothing was applied.",
		closedNextAction: "After the dialog is closed, run uloop hot-reload again.",
		phase:            clierrors.ErrorPhaseExecution,
		safeToRetry:      true,
	}
}

// notSentBlockedByDialog is the error of a command uloop did not send because the check before
// sending found a dialog. Why phase connection: it is the phase of the failures that never reached
// Unity, which is what makes the command safe to run again once the dialog is closed.
func notSentBlockedByDialog(command string, dialogs []statusDialog, canPress bool) blockedByDialogError {
	return blockedByDialogError{
		command:          command,
		dialogs:          dialogs,
		canPress:         canPress,
		notSent:          true,
		closedNextAction: commandDialogClosedNextAction,
		phase:            clierrors.ErrorPhaseConnection,
		safeToRetry:      true,
	}
}

// startedCommandBlockedByDialog is the error of a wait that polls Unity after the command started.
// Stopping the poll leaves Unity's work alone, so the command goes on once the dialog closes.
func startedCommandBlockedByDialog(
	command string,
	dialogs []statusDialog,
	canPress bool,
	safeToRetry bool,
) blockedByDialogError {
	return blockedByDialogError{
		command:          command,
		dialogs:          dialogs,
		canPress:         canPress,
		stopped:          fmt.Sprintf(startedCommandStoppedFormat, command),
		closedNextAction: startedCommandDialogClosedNextActionFor(command),
		phase:            clierrors.ErrorPhaseResponseWaiting,
		safeToRetry:      safeToRetry,
	}
}

// pausePointDialogClosedNextAction names the marker, because both commands need it to find it. Why
// only a plain id goes into the step: the step is pasted into whatever shell the agent uses, and no
// one quoting rule is safe in POSIX shells, PowerShell, and Git Bash alike; any other id is read from
// Details instead.
func pausePointDialogClosedNextAction(id string) string {
	return fmt.Sprintf(pausePointDialogClosedNextActionFormat, shellSafePausePointID(id))
}

// shellSafePausePointID is id when it can be pasted into a step as-is, and a pointer to Details otherwise.
func shellSafePausePointID(id string) string {
	if !isShellSafeArgument(id) {
		return "<Details." + pausePointDialogIDDetailKey + ">"
	}
	return id
}

// isShellSafeArgument reports whether value is non-empty and made only of characters no common shell
// treats specially.
func isShellSafeArgument(value string) bool {
	if value == "" {
		return false
	}
	for _, r := range value {
		safe := (r >= 'a' && r <= 'z') || (r >= 'A' && r <= 'Z') || (r >= '0' && r <= '9') ||
			strings.ContainsRune("_-.:/", r)
		if !safe {
			return false
		}
	}
	return true
}

func heartbeatStoppedSentence(command string) string {
	return fmt.Sprintf(heartbeatStoppedFormat, command)
}

func startedCommandDialogClosedNextActionFor(command string) string {
	switch command {
	case clicore.CompileCommandName:
		return compileDialogClosedNextAction
	case clicore.ExecuteDynamicCodeCommandName:
		return executeDynamicCodeDialogClosedNextAction
	case controlPlayModeCommandName:
		return controlPlayModeDialogClosedNextAction
	default:
		return startedCommandDialogClosedNextAction
	}
}

// Error leaves out the dialog's text on purpose: the transport checks read words such as "EOF" in
// error text, so a dialog title would make this error read as a lost connection, hide the dialog, and
// send the waiting paths into their disconnect waits. The dialog's text goes into the envelope only.
func (err blockedByDialogError) Error() string {
	if err.notRun != nil {
		return err.notRun.Error()
	}
	if err.notSent {
		return fmt.Sprintf("a modal dialog is open in Unity; uloop did not send %s", err.command)
	}
	return fmt.Sprintf("a modal dialog is open in Unity; uloop %s stopped waiting", err.command)
}

func (err blockedByDialogError) message() string {
	if err.notRun != nil || err.notSent {
		return fmt.Sprintf("'%s' was not run: %s", err.command, blockedByDialogMessage(err.dialogs))
	}
	return blockedByDialogMessage(err.dialogs) + " " + err.stopped
}

// Unwrap returns Unity's answer, so callers that recover by the error's type see it unchanged. Why
// nothing for the other forms: they replace a cancelled send or a timed-out wait, and handing that
// back would make the callers read a lost connection and start their disconnect waits.
func (err blockedByDialogError) Unwrap() error {
	return err.notRun
}

// ToCLIError reports the dialogs the way uloop status does, with the last step pointing back at the
// command.
func (err blockedByDialogError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	phase := err.phase
	closedNextAction := err.closedNextAction
	safeToRetry := err.safeToRetry
	details := map[string]any{}
	for key, value := range err.details {
		details[key] = value
	}
	if err.notRun != nil {
		notRunError := clierrors.ClassifyError(err.notRun, context)
		phase = notRunError.Phase
		closedNextAction = commandDialogClosedNextAction
		// Safe to retry: the command's code never started.
		safeToRetry = true
		for key, value := range notRunError.Details {
			details[key] = value
		}
	}
	// Why a key and not only the Message: a caller that reads this error from another command's output,
	// such as a pause-point wait reading its trigger's result, must not match on prose.
	if err.notRun != nil || err.notSent {
		details[commandNotRunDetailKey] = true
	}
	details["Dialogs"] = err.dialogs
	return clierrors.CLIError{
		ErrorCode:   clierrors.ErrorCodeBlockedByDialog,
		Phase:       phase,
		Message:     err.message(),
		Retryable:   true,
		SafeToRetry: safeToRetry,
		ProjectRoot: context.ProjectRoot,
		Command:     context.Command,
		NextActions: append(clicore.DialogAnswerNextActions(err.dialogs, err.canPress, closedNextAction), err.afterClosedNextActions...),
		Details:     details,
	}
}

// explainBlockedByDialog turns a failure of the retrying send into blockedByDialogError when the
// Editor status shows a dialog, and returns err unchanged otherwise. It explains two failures:
//   - Unity's main_thread_blocked answer: the command was not run.
//   - EditorUnresponsiveError after the five-minute stall: whether the command started is unknown,
//     so the message does not say, and SafeToRetry stays what UNITY_EDITOR_UNRESPONSIVE says.
//
// Why only these: other failures, such as the busy answers hot-reload resends through, are not
// explained by a dialog, and looking for one can run osascript each time.
// Why the uloop status probe: it already switches between the Editor's own report (Unity 6000.7 and
// later) and a look at Unity's windows. Its requests do not go through the retrying send, so this
// lookup cannot run again from inside itself.
// reported is what the early dialog report of the last attempt told Unity about, handed back only
// when its look started at most earlyDialogFoundFreshness before the answer. It names Unity's
// main_thread_blocked answer without a look. Why: Unity fails a request for a report only while its
// main thread has not run since the report, so the dialog that look saw usually still holds it.
// Contract: within those 3 seconds the dialog may close, be replaced by another, or give way to the
// rest of the code that opened it, all without the main thread running, and the error then names a
// dialog that is gone. The answer still means the command was not run, and uloop get-dialogs shows
// what is open now. Why not for EditorUnresponsiveError: Unity did not end that wait for a report.
func explainBlockedByDialog(
	ctx context.Context,
	connection unityipc.Connection,
	command string,
	err error,
	reported []statusDialog,
	deps dialogWatchDeps,
) error {
	notRun := isMainThreadBlockedRPCError(err)
	var unresponsiveErr *unityipc.EditorUnresponsiveError
	if !notRun && !errors.As(err, &unresponsiveErr) {
		return err
	}
	if notRun && len(reported) > 0 {
		return blockedByDialogError{command: command, dialogs: reported, canPress: deps.canPressDialogs, notRun: err}
	}
	dialogs := findBlockingDialogs(ctx, connection, deps)
	if len(dialogs) == 0 {
		return err
	}
	if notRun {
		return blockedByDialogError{command: command, dialogs: dialogs, canPress: deps.canPressDialogs, notRun: err}
	}
	original := clierrors.ClassifyError(err, clierrors.ErrorContext{ProjectRoot: connection.ProjectRoot, Command: command})
	return neutralBlockedByDialog(command, dialogs, deps.canPressDialogs, original)
}

// neutralBlockedByDialog replaces a failed wait whose command may or may not still be running: its
// Message does not say, and it keeps the replaced error's phase, SafeToRetry, and details.
func neutralBlockedByDialog(command string, dialogs []statusDialog, canPress bool, original clierrors.CLIError) blockedByDialogError {
	return blockedByDialogError{
		command:          command,
		dialogs:          dialogs,
		canPress:         canPress,
		stopped:          fmt.Sprintf(neutralStoppedFormat, command),
		closedNextAction: startedCommandDialogClosedNextAction,
		phase:            original.Phase,
		safeToRetry:      original.SafeToRetry,
		details:          original.Details,
	}
}

// findBlockingDialogs reads the Editor once and returns the dialogs holding its main thread; nil
// when there are none, the read failed, or the dependencies turn the look off.
func findBlockingDialogs(ctx context.Context, connection unityipc.Connection, deps dialogWatchDeps) []statusDialog {
	report, found := findBlockingDialogReport(ctx, connection, deps)
	if !found {
		return nil
	}
	return report.Dialogs
}

// findBlockingDialogReport is findBlockingDialogs with the whole report the dialogs came in, which
// also names the command holding Unity's command slot; found is false whenever findBlockingDialogs
// returns nil.
func findBlockingDialogReport(ctx context.Context, connection unityipc.Connection, deps dialogWatchDeps) (statusReport, bool) {
	if deps.probeEditorStatus == nil {
		return statusReport{}, false
	}
	report, err := deps.probeEditorStatus(ctx, connection)
	if err != nil || report.State != statusStateBlockedByDialog || len(report.Dialogs) == 0 {
		return statusReport{}, false
	}
	return report, true
}

func probeEditorStatusForDialogs(ctx context.Context, connection unityipc.Connection) (statusReport, error) {
	return probeEditorStatus(ctx, connection, dialogWatchStatusDeps())
}

// dialogWatchStatusDeps are the status deps the dialog watches probe with. Why a shorter Busy look
// threshold than status's: a watch asks only once its own stall threshold has passed, and the heartbeat
// wait asks about a started command from startedCommandDialogStallThresholdSeconds. Status's own
// threshold, kept equal to the BUSY guidance's, would answer that early look Busy without looking.
func dialogWatchStatusDeps() statusCommandDeps {
	deps := defaultStatusCommandDeps()
	deps.busyDialogLookStallSeconds = startedCommandDialogStallThresholdSeconds
	return deps
}
