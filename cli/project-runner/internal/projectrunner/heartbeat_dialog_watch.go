package projectrunner

import (
	"context"
	"errors"
	"sync"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// heartbeatDialogStallThresholdSeconds is how long the main thread must have stalled before the
// heartbeat wait looks for a dialog when the heartbeats do not say the tool code has started. Why
// above 30: Unity answers a request that has not started with main_thread_blocked once the stall
// reaches 30 seconds (MainThreadEntryWatchdog.BlockedStallSeconds in the Unity package, which this
// value pairs with), so a request still waiting past that has started, and stopping it then cannot be
// mistaken for one that never ran. Heartbeats that say the tool code has started need no such proof
// and are looked behind from startedCommandDialogStallThresholdSeconds.
const heartbeatDialogStallThresholdSeconds = 35

// startedCommandDialogStallThresholdSeconds is the stall from which the heartbeat wait looks for a
// dialog when the heartbeats say the tool code has started. It pairs with
// RequestHeartbeat.EarlyFrameStallSeconds in the Unity package, which sends a heartbeat as soon as a
// started request's stall reaches it, so the look comes seconds after a dialog opens.
const startedCommandDialogStallThresholdSeconds = 2

// internalBridgeMethods are the requests Unity runs without a command slot, so its 30-second answer
// never comes for them and a long stall does not mean they started. Pairs with
// InternalBridgeCommandRouter.IsInternalCommand in the Unity package.
var internalBridgeMethods = map[string]bool{
	"get-version":                              true,
	compileStatusCommandName:                   true,
	runTestsStatusCommandName:                  true,
	pausePointStatusCommandName:                true,
	pausePointClearStatusCommandName:           true,
	pausePointExtendStatusCommandName:          true,
	setCodeOptimizationDebugCommandName:        true,
	setCodeOptimizationDebugStartupCommandName: true,
	"get-tool-details":                         true,
	getScriptAssembliesCommandName:             true,
	"quit-editor":                              true,
}

type heartbeatDialogIntervalKey struct{}

// withHeartbeatDialogInterval sets how often the heartbeat wait of the commands sent with ctx may
// look for a dialog. Why a context value: the pause-point trigger sends an ordinary command through
// the whole command dispatch, and only its look must slow to the pause-point interval, because a
// pause point holds the main thread on purpose and most looks find nothing.
func withHeartbeatDialogInterval(ctx context.Context, interval time.Duration) context.Context {
	return context.WithValue(ctx, heartbeatDialogIntervalKey{}, interval)
}

func heartbeatDialogInterval(ctx context.Context) time.Duration {
	if interval, ok := ctx.Value(heartbeatDialogIntervalKey{}).(time.Duration); ok {
		return interval
	}
	return dialogWatchInterval
}

// heartbeatDialogWatch ends a sent request's wait for its response when the heartbeats show a long
// stall and a modal dialog is found: it cancels the send and reports the dialog instead.
type heartbeatDialogWatch struct {
	sendCtx    context.Context
	cancelSend context.CancelFunc
	// lookCtx is what a look runs under; release cancels it so no look outlives the wait.
	lookCtx    context.Context
	cancelLook context.CancelFunc
	looks      sync.WaitGroup
	watch      *dialogBlockWatch
	method     string
	deps       dialogWatchDeps
	// mu guards looking and dialogs, which the look's goroutine and the wait both read and write.
	mu      sync.Mutex
	looking bool
	dialogs []statusDialog
}

// newHeartbeatDialogWatch returns nil for a method the watch does not cover, and every method on
// the nil watch then does nothing.
func newHeartbeatDialogWatch(
	ctx context.Context,
	connection unityipc.Connection,
	method string,
	deps dialogWatchDeps,
) *heartbeatDialogWatch {
	if deps.probeEditorStatus == nil || internalBridgeMethods[method] {
		return nil
	}
	sendCtx, cancelSend := context.WithCancel(ctx)
	lookCtx, cancelLook := context.WithCancel(ctx)
	return &heartbeatDialogWatch{
		sendCtx:    sendCtx,
		cancelSend: cancelSend,
		lookCtx:    lookCtx,
		cancelLook: cancelLook,
		watch:      newHeartbeatStallWatch(connection, deps, heartbeatDialogInterval(ctx)),
		method:     method,
		deps:       deps,
	}
}

// newHeartbeatStallWatch returns the dialog watch for heartbeat stalls, which are the time since the main
// thread last ran, so a new stall may be looked behind within the interval.
func newHeartbeatStallWatch(connection unityipc.Connection, deps dialogWatchDeps, interval time.Duration) *dialogBlockWatch {
	watch := newDialogBlockWatch(connection, deps, interval, startedCommandDialogStallThresholdSeconds)
	watch.newStallLiftsInterval = true
	return watch
}

// sendContext is the context to send with: cancelling it is how the watch ends the wait.
func (watch *heartbeatDialogWatch) sendContext(ctx context.Context) context.Context {
	if watch == nil {
		return ctx
	}
	return watch.sendCtx
}

// observeHeartbeat takes each heartbeat of the request and starts a look when the stall calls for one
// and no look is running. Why the look runs apart from the client's read loop: a look takes about a
// second on macOS, and an answer that arrives meanwhile must not wait for it. A look that finds a
// dialog cancels the send context, which cuts the client's read short at once.
// Why a request whose tool code has started is looked behind from a short stall: Unity never fails
// such a request for a blocked main thread, so without this look a dialog that its own code opened,
// or that opened while it ran, holds it until the 35-second look. One that has not started is left to
// Unity's 30-second not-run answer, and to the early report before that.
func (watch *heartbeatDialogWatch) observeHeartbeat(heartbeat unityipc.Heartbeat) {
	if watch == nil {
		return
	}
	if !heartbeat.ToolCodeStarted && heartbeat.MainThreadStallSeconds < heartbeatDialogStallThresholdSeconds {
		return
	}
	watch.mu.Lock()
	defer watch.mu.Unlock()
	// Why drop the heartbeat while a look runs: the look running already answers this stall, and the
	// dialog watch it uses is not safe for two looks at once.
	if watch.dialogs != nil || watch.looking || watch.lookCtx.Err() != nil {
		return
	}
	watch.looking = true
	watch.looks.Add(1)
	go watch.look(heartbeat.MainThreadStallSeconds)
}

func (watch *heartbeatDialogWatch) look(stallSeconds float64) {
	defer watch.looks.Done()
	dialogs := watch.watch.observeStall(watch.lookCtx, stallSeconds)
	watch.mu.Lock()
	defer watch.mu.Unlock()
	watch.looking = false
	// A look cut short by release belongs to a wait that has already ended.
	if dialogs == nil || watch.lookCtx.Err() != nil {
		return
	}
	watch.dialogs = dialogs
	watch.cancelSend()
}

// explainWaitEnd returns the dialog error when a dialog the watch found explains why the send ended
// with err, and nil otherwise.
// Why Unity's answer first, a result or an error: it can arrive while the watch looks, and a command
// that finished must report how it ended rather than a dialog that no longer stops it.
func (watch *heartbeatDialogWatch) explainWaitEnd(err error) error {
	if err == nil || isUnityAnswerError(err) {
		return nil
	}
	return watch.blockedError()
}

// blockedError returns the dialog error when the watch ended the wait, and nil otherwise. It first
// waits for a look still running: a send that ended without Unity's answer, such as a dropped
// connection, may be explained by what that look is about to find. Why the watch's own record and not
// the send's error: the cancelled send reports a context or connection error that must not reach the
// callers, which would read it as a lost connection.
func (watch *heartbeatDialogWatch) blockedError() error {
	if watch == nil {
		return nil
	}
	// Why no look can start during this wait: looks start only from heartbeats the send reads, and the
	// send has returned.
	watch.looks.Wait()
	watch.mu.Lock()
	dialogs := watch.dialogs
	watch.mu.Unlock()
	if dialogs == nil {
		return nil
	}
	safeToRetry := clierrors.ClassifyError(&unityipc.EditorUnresponsiveError{}, clierrors.ErrorContext{Command: watch.method}).SafeToRetry
	err := startedCommandBlockedByDialog(watch.method, dialogs, watch.deps.canPressDialogs, safeToRetry)
	err.stopped = heartbeatStoppedSentence(watch.method)
	return err
}

// isUnityAnswerError reports whether err is Unity's own answer to the request rather than the send
// giving up on it.
func isUnityAnswerError(err error) bool {
	var rpcErr *unityipc.RPCError
	return errors.As(err, &rpcErr)
}

// release ends the watch: it cancels the send and any look still running, and returns once that look
// has stopped, so a look never outlives the wait it belongs to.
func (watch *heartbeatDialogWatch) release() {
	if watch == nil {
		return
	}
	watch.cancelSend()
	// Why under the lock: observeHeartbeat starts a look only while lookCtx is live, under the same
	// lock, so no look can start after this and be missed by the wait below.
	watch.mu.Lock()
	watch.cancelLook()
	watch.mu.Unlock()
	watch.looks.Wait()
}
