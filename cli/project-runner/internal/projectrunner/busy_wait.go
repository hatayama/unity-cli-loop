package projectrunner

import (
	"context"
	"errors"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/vibelog"
)

const busyWaitUnknownToolName = "another uloop command"

// busyWaitOptions are the times of the wait for the command that holds the Editor.
type busyWaitOptions struct {
	pollInterval time.Duration
	// budget is how long a command waits before it answers UNITY_SERVER_BUSY.
	budget       time.Duration
	probeTimeout time.Duration
	// resendInterval is how often the request is sent again while execute-dynamic-code holds the Editor.
	resendInterval time.Duration
	// stuckLimit is how long the wait goes on while the Editor reports a state that only another command
	// can end.
	stuckLimit time.Duration
}

// Why a package variable: whole-command tests reach the wait through the default dependencies. The
// tests of this package are not parallel.
var busyWaitDefaults = busyWaitOptions{
	pollInterval: time.Second,
	budget:       compileWaitTimeout,
	probeTimeout: 5 * time.Second,
	// The Editor's grace period before it takes back a cancelled request's slot.
	resendInterval: 5 * time.Second,
	stuckLimit:     10 * time.Second,
}

// endedBusyWait is what one finished wait tells the command that waited.
type endedBusyWait struct {
	runningToolName string
	waited          time.Duration
}

// busyWait sends one refused request again once the command that holds the Editor has finished.
type busyWait struct {
	connection unityipc.Connection
	method     string
	progress   unityipc.ProgressFunc
	deps       connectionRetryDeps
	// send sends the request once. A refusal means Unity did not run it, so sending it again cannot run
	// it twice.
	send func() (unityipc.UnitySendOutcome, error)

	correlationID string
	startedAt     time.Time
	lastSendAt    time.Time
	stuckSince    time.Time
	// takenAt is when the request that got in was sent, and zero while none did.
	takenAt         time.Time
	outcome         unityipc.UnitySendOutcome
	refusal         error
	runningToolName string
	resends         int
}

// isRefusedByRunningCommand reports whether err says that Unity did not run method because something
// else holds the Editor. Why the requested name counts: a custom tool that calls another tool can fail
// with that inner tool's busy answer after it already ran, and sending it again would run it twice.
func isRefusedByRunningCommand(err error, method string) bool {
	holder, ok := decodeServerBusyHolder(err)
	return ok && (holder.RequestedToolName == "" || holder.RequestedToolName == method)
}

// run waits for the running command and returns the answer of the request sent after it. The wait ends
// early when the Editor exits, a modal dialog holds it, or ctx ends.
func (wait *busyWait) run(ctx context.Context, outcome unityipc.UnitySendOutcome, refusal error) (unityipc.UnitySendOutcome, error) {
	wait.startedAt = time.Now()
	// The refused request counts: its arrival started the Editor's grace period for a cancelled holder.
	wait.lastSendAt = wait.startedAt
	wait.outcome, wait.refusal = outcome, refusal
	wait.runningToolName = busyRunningToolName(refusal)
	wait.logStarted()
	holder, _ := decodeServerBusyHolder(refusal)
	announceBusyWait(ctx, wait.method, wait.runningToolName, holder.IsCompileHeldUntilPlayModeEnds, wait.progress)
	signal := busyWaitSignalFrom(ctx)
	signal.waitFor(wait.runningToolName)

	outcome, err := wait.poll(ctx, signal)
	waited := wait.waitedUntilTaken()
	wait.logComplete(waited, err)
	if wait.deps.onBusyWaitEnd != nil {
		wait.deps.onBusyWaitEnd(endedBusyWait{runningToolName: wait.runningToolName, waited: waited})
	}
	return outcome, err
}

func (wait *busyWait) poll(ctx context.Context, signal *busyWaitSignal) (unityipc.UnitySendOutcome, error) {
	options := wait.deps.busyWait
	exitWatch := clicore.NewUnityExitWatch(
		wait.connection.ProjectRoot, wait.connection.Endpoint.Address, wait.deps.findRunningUnityProcess, nil)
	dialogWatch := newDialogBlockWatch(wait.connection, wait.deps.dialogWatch, dialogWatchInterval, dialogWatchStallThresholdSeconds)
	for {
		status, probeErr := probeEditorStatusOnce(ctx, wait.connection, options.probeTimeout)
		if ctx.Err() != nil {
			return wait.outcome, endedBeforeItRan(ctx.Err())
		}
		if exitErr := exitWatch.Observe(ctx, probeErr); exitErr != nil {
			return wait.outcome, asNeverSent(exitErr)
		}
		answered := probeErr == nil
		// Why before sending: a request sent while a dialog holds the Editor cannot run either.
		if dialogs := dialogWatch.observeEditorStatus(ctx, status, answered); dialogs != nil {
			return wait.outcome, notSentBlockedByDialog(wait.method, dialogs, wait.deps.dialogWatch.canPressDialogs)
		}
		// Why one more request at the end: its answer describes the Editor now, and it may get in.
		last := wait.isOver(status, answered)
		if last || wait.canSend(status, answered) {
			// The command that started this one has stopped waiting for it, so it must not run any more.
			if !signal.claimSend() {
				return wait.outcome, context.Canceled
			}
			outcome, err := wait.resend()
			if !isRefusedByRunningCommand(err, wait.method) {
				wait.takenAt = wait.lastSendAt
				return outcome, preferCancellation(ctx, err)
			}
			wait.outcome, wait.refusal = outcome, err
			signal.waitFor(busyRunningToolName(err))
		}
		if last {
			return wait.outcome, wait.gaveUp()
		}
		if waitContextDuration(ctx, options.pollInterval) != nil {
			return wait.outcome, endedBeforeItRan(ctx.Err())
		}
	}
}

// waitedUntilTaken is how long the command waited. Why not the time until the answer: that holds the
// command's own run too, which is not waiting.
func (wait *busyWait) waitedUntilTaken() time.Duration {
	if wait.takenAt.IsZero() {
		return time.Since(wait.startedAt)
	}
	return wait.takenAt.Sub(wait.startedAt)
}

func (wait *busyWait) resend() (unityipc.UnitySendOutcome, error) {
	wait.resends++
	wait.lastSendAt = time.Now()
	return wait.send()
}

// canSend reports whether the request can get in now. Why a compiling or importing Editor counts as
// held: a domain reload that follows would drop the request after Unity took it. Why the request is
// also sent while execute-dynamic-code runs: the Editor takes a cancelled snippet's slot back only when a
// tool request arrives, never on a status answer.
func (wait *busyWait) canSend(status editorStatusResponse, answered bool) bool {
	if !answered {
		return false
	}
	if status.IsBusy {
		return status.RunningToolName == clicore.ExecuteDynamicCodeCommandName &&
			time.Since(wait.lastSendAt) >= wait.deps.busyWait.resendInterval
	}
	return status.HasEditorState && !status.IsUpdating &&
		(!status.IsCompiling || status.IsCompileHeldUntilPlayModeEnds)
}

// isOver reports whether the budget is used up, or the Editor has been stuck for stuckLimit.
func (wait *busyWait) isOver(status editorStatusResponse, answered bool) bool {
	now := time.Now()
	if now.Sub(wait.startedAt) >= wait.deps.busyWait.budget {
		return true
	}
	if !answered || !wait.isStuck(status) {
		wait.stuckSince = time.Time{}
		return false
	}
	if wait.stuckSince.IsZero() {
		wait.stuckSince = now
	}
	return now.Sub(wait.stuckSince) >= wait.deps.busyWait.stuckLimit
}

// isStuck reports a state that waiting does not end: a paused Play Mode keeps a command that waits for a
// frame from finishing, and a compile Unity holds until Play Mode ends does not start. Why not wait the
// whole budget: the caller has to send the command that ends the state, and it cannot while it waits
// for this one.
func (wait *busyWait) isStuck(status editorStatusResponse) bool {
	if status.IsBusy {
		return status.IsPlaying && status.IsPaused
	}
	return status.IsCompileHeldUntilPlayModeEnds
}

func (wait *busyWait) gaveUp() error {
	return busyWaitEndedError{refusal: wait.refusal, waited: time.Since(wait.startedAt)}
}

// busyWaitEndedError is the busy answer of a command that waited and still could not run.
type busyWaitEndedError struct {
	refusal error
	waited  time.Duration
}

func (err busyWaitEndedError) Error() string {
	return err.refusal.Error()
}

func (err busyWaitEndedError) Unwrap() error {
	return err.refusal
}

func (err busyWaitEndedError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	return clierrors.BusyAfterWaitError(clierrors.ClassifyError(err.refusal, context), wholeSeconds(err.waited))
}

// interruptedWaitError is the interrupt of a command that Unity had not taken yet.
type interruptedWaitError struct {
	cause error
}

func (err interruptedWaitError) Error() string {
	return err.cause.Error()
}

func (err interruptedWaitError) Unwrap() error {
	return err.cause
}

func (err interruptedWaitError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	return clierrors.InterruptedWhileWaitingError(context)
}

// endedBeforeItRan makes the interrupt of a waiting command say that the command never ran. A deadline of
// the caller stays as it is, because the caller words that failure itself.
func endedBeforeItRan(contextErr error) error {
	if errors.Is(contextErr, context.Canceled) {
		return interruptedWaitError{cause: contextErr}
	}
	return contextErr
}

// preferCancellation hands a caller that cancelled its cancellation instead of the transport failure the
// cancellation caused. An answer from Unity stays as it is.
func preferCancellation(ctx context.Context, err error) error {
	if err != nil && !isRPCError(err) && ctx.Err() != nil {
		return ctx.Err()
	}
	return err
}

// asNeverSent corrects the exit watch's error, which assumes that the command had reached Unity.
func asNeverSent(exitErr error) error {
	var notRunning clierrors.UnityNotRunningError
	if !errors.As(exitErr, &notRunning) {
		return exitErr
	}
	notRunning.ExitedDuringCommand = false
	return notRunning
}

// busyRunningToolName names the command that held the Editor, from the busy answer's data.
func busyRunningToolName(err error) string {
	name, ok := serverBusyRunningToolName(err)
	if !ok {
		return busyWaitUnknownToolName
	}
	return name
}

const (
	busyWaitStartedOperation  = "cli_busy_wait_started"
	busyWaitCompleteOperation = "cli_busy_wait_complete"
)

func (wait *busyWait) logStarted() {
	writePlainToolVibeLog(wait.connection.ProjectRoot, func() vibelog.CLIVibeLogEntry {
		holder, _ := decodeServerBusyHolder(wait.refusal)
		var elapsedSeconds any
		if holder.RunningToolElapsedSeconds != nil {
			elapsedSeconds = *holder.RunningToolElapsedSeconds
		}
		return vibelog.CLIVibeLogEntry{
			Level:     "INFO",
			Operation: busyWaitStartedOperation,
			Message:   "The Editor is busy; the command waits for the running one.",
			Context: map[string]any{
				"command":                      wait.method,
				"correlation_id":               wait.correlationID,
				"running_tool_name":            holder.RunningToolName,
				"running_tool_phase":           holder.RunningToolPhase,
				"running_tool_elapsed_seconds": elapsedSeconds,
				"budget_ms":                    wait.deps.busyWait.budget.Milliseconds(),
			},
			CorrelationID: wait.correlationID,
		}
	})
}

// Written once on every way out of a wait. result says how it ended without any error text.
func (wait *busyWait) logComplete(waited time.Duration, err error) {
	writePlainToolVibeLog(wait.connection.ProjectRoot, func() vibelog.CLIVibeLogEntry {
		level, result := "INFO", "answered"
		if err != nil {
			level, result = "WARN", classifyPlainToolError(err)
		}
		if errors.Is(err, context.Canceled) {
			result = "cancelled"
		}
		return vibelog.CLIVibeLogEntry{
			Level:     level,
			Operation: busyWaitCompleteOperation,
			Message:   "The wait for the running command ended.",
			Context: map[string]any{
				"command":        wait.method,
				"correlation_id": wait.correlationID,
				"waited_ms":      waited.Milliseconds(),
				"resends":        wait.resends,
				"result":         result,
			},
			CorrelationID: wait.correlationID,
		}
	})
}
