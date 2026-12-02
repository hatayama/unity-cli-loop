package unityipc

import (
	"context"
	"fmt"
	"net"
	"time"

	cliprogress "github.com/hatayama/unity-cli-loop/common/progress"
)

// Heartbeat is what one heartbeat frame says about the request it belongs to.
type Heartbeat struct {
	MainThreadStallSeconds float64
	// ToolCodeStarted reports that the request's tool code has started, so Unity no longer fails it
	// for a blocked main thread. False when it has not, and from a Unity package that does not say.
	ToolCodeStarted bool
}

func (client *Client) handleHeartbeatResponse(
	ctx context.Context,
	conn net.Conn,
	response rpcResponse,
	progress ProgressFunc,
	heartbeatSilence time.Duration,
	absoluteDeadline time.Time,
	acceptedAt time.Time,
) error {
	stallSeconds := response.ULoop.MainThreadStallSeconds
	selfInducedStall := client.isSelfInducedStall(stallSeconds, acceptedAt)
	if stallSeconds >= mainThreadStallProgressThresholdSeconds {
		client.reportMainThreadStall(stallSeconds, selfInducedStall, progress)
	}
	if client.options.heartbeatHandler != nil {
		client.options.heartbeatHandler(Heartbeat{
			MainThreadStallSeconds: stallSeconds,
			ToolCodeStarted:        response.ULoop.ToolCodeStarted,
		})
	}
	if stallSeconds >= client.getMainThreadStallLimit().Seconds() && !selfInducedStall {
		return &EditorUnresponsiveError{StallSeconds: stallSeconds}
	}
	if heartbeatSilence > 0 {
		if err := applyPostAcceptDeadline(conn, heartbeatSilence, absoluteDeadline); err != nil {
			return err
		}
	}
	// Why expire the deadline again after a cancellation: a heartbeat handler may cancel ctx from
	// another goroutine, and the deadline set above would undo the one the cancellation set, leaving
	// the next read to wait for a frame. A cancellation after this check sets the last deadline itself.
	// Why not return the cancellation here: an answer already read into the buffer with this heartbeat
	// must still come back, so the next read decides.
	if ctx.Err() != nil {
		return conn.SetDeadline(time.Now())
	}
	return nil
}

func (client *Client) reportMainThreadStall(stallSeconds float64, selfInducedStall bool, progress ProgressFunc) {
	if client.options.mainThreadStallHandler != nil {
		client.options.mainThreadStallHandler(stallSeconds)
	}
	if progress == nil {
		return
	}
	// Why classify rather than just check the option: a stall that predates this request's
	// accept is a genuine freeze even on a self-induced-stall-tolerant client (it is about to
	// fail with EditorUnresponsiveError below), so it must keep the "stuck" wording instead of
	// wrongly implying the command itself is the cause.
	message := fmt.Sprintf("Unity main thread stuck %.0fs; check modal/long operation...", stallSeconds)
	if selfInducedStall {
		message = fmt.Sprintf("Unity main thread busy executing this command for %.0fs; still waiting...", stallSeconds)
	}
	progress(cliprogress.Event{Stage: cliprogress.StageMessage, Message: message})
}
