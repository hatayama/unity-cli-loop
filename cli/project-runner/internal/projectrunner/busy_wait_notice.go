package projectrunner

import (
	"context"
	"fmt"
	"io"
	"sync"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/progress"
	"github.com/hatayama/unity-cli-loop/common/ui"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

type busyWaitNoticeWriterKey struct{}

// withBusyWaitNotice makes every send under ctx write its waiting line to stderr. Why a context value:
// a trigger runs through the ordinary dispatch with a captured stderr that must hold only its error,
// while the line has to reach the reader as the wait begins.
func withBusyWaitNotice(ctx context.Context, stderr io.Writer) context.Context {
	return context.WithValue(ctx, busyWaitNoticeWriterKey{}, stderr)
}

// announceBusyWait writes the one line that says what the command waits for and how to end that.
func announceBusyWait(
	ctx context.Context, method string, runningToolName string, heldUntilPlayModeEnds bool, report unityipc.ProgressFunc,
) {
	if report != nil && ui.IsTerminalWriter(busyWaitNoticeWriter(ctx)) {
		// The spinner would otherwise say that the command runs.
		report(progress.Event{Stage: progress.StageMessage, Message: fmt.Sprintf("Waiting for '%s' to finish...", runningToolName)})
	}
	// Why the name too: an asset import that runs beside a held compile carries the same flag, and it does
	// end by itself.
	if heldUntilPlayModeEnds && runningToolName == editorCompileOperationName {
		ui.WriteLineOverSpinner(busyWaitNoticeWriter(ctx), fmt.Sprintf(busyWaitHeldCompileNoticeFormat, method))
		return
	}
	ui.WriteLineOverSpinner(busyWaitNoticeWriter(ctx), fmt.Sprintf(
		"uloop: '%s' is running in this Editor; '%s' waits for it to finish and then runs. %s",
		runningToolName, method, busyWaitStopHint(runningToolName)))
}

// busyWaitHeldCompileNoticeFormat is the line for a compile that waiting alone does not end. %s is the
// waiting command.
const busyWaitHeldCompileNoticeFormat = "uloop: Unity holds a script compile that starts only when Play Mode ends; '%s' waits for that compile. " +
	"To end Play Mode, run `uloop control-play-mode --action Stop`."

func busyWaitNoticeWriter(ctx context.Context) io.Writer {
	if writer, ok := ctx.Value(busyWaitNoticeWriterKey{}).(io.Writer); ok {
		return writer
	}
	return io.Discard
}

// busyWaitStopHint says how to stop the running command, with the one variant of each command that
// uloop cancel refuses.
func busyWaitStopHint(runningToolName string) string {
	switch runningToolName {
	case clicore.CompileCommandName:
		return "`uloop cancel` stops it only when it was started with --no-wait-for-domain-reload."
	case clicore.RunTestsCommandName:
		return "To stop it, run `uloop cancel` (not possible for a PlayMode run with --respect-enter-play-mode-settings)."
	case editorCompileOperationName, editorAssetUpdateOperationName:
		return "It is Unity's own work and ends by itself."
	default:
		return "To stop it, run `uloop cancel`."
	}
}

const (
	// The names the Editor-state guard reports when Unity itself is busy; no command holds the slot then.
	editorCompileOperationName     = "unity-compile"
	editorAssetUpdateOperationName = "unity-asset-database-update"
)

// busyWaitSignal lets the command that started another one learn that it still waits for the Editor, and
// call it off before it is sent. All methods accept a nil signal, which is a command nobody watches.
type busyWaitSignal struct {
	mu         sync.Mutex
	waitingFor string
	calledOff  bool
	// taken is whether Unity took a request of the command. What it started may need the rest of the
	// command, such as the stop of a recording.
	taken bool
}

type busyWaitSignalKey struct{}

func withBusyWaitSignal(ctx context.Context, signal *busyWaitSignal) context.Context {
	return context.WithValue(ctx, busyWaitSignalKey{}, signal)
}

func busyWaitSignalFrom(ctx context.Context) *busyWaitSignal {
	signal, _ := ctx.Value(busyWaitSignalKey{}).(*busyWaitSignal)
	return signal
}

func (signal *busyWaitSignal) waitFor(runningToolName string) {
	if signal == nil {
		return
	}
	signal.mu.Lock()
	defer signal.mu.Unlock()
	signal.waitingFor = runningToolName
}

// claimSend ends the waiting state for one send. It reports false when the command was called off.
func (signal *busyWaitSignal) claimSend() bool {
	if signal == nil {
		return true
	}
	signal.mu.Lock()
	defer signal.mu.Unlock()
	if signal.calledOff {
		return false
	}
	signal.waitingFor = ""
	return true
}

// markTaken records that Unity took a request of the command, so the command can no longer be called off.
func (signal *busyWaitSignal) markTaken() {
	if signal == nil {
		return
	}
	signal.mu.Lock()
	defer signal.mu.Unlock()
	signal.taken = true
}

// callOff stops a command that still waits from ever being sent, and names what it waited for. It
// reports false when the command is not waiting, or when Unity already took a request of it.
func (signal *busyWaitSignal) callOff() (string, bool) {
	if signal == nil {
		return "", false
	}
	signal.mu.Lock()
	defer signal.mu.Unlock()
	if signal.waitingFor == "" || signal.taken {
		return "", false
	}
	signal.calledOff = true
	return signal.waitingFor, true
}
