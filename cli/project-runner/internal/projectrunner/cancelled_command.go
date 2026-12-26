package projectrunner

import (
	"context"
	"encoding/json"
	"fmt"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const cancelOutcomeCancelled = "Cancelled"

// Each look at the Editor wakes its main loop, so a loop that only slept has run again by the next
// look. One that stood still for this long was blocked for the whole watch.
const cancelBlockedMainThreadSeconds = 1.0

// cancelledCommand is the command a cancel asked to stop, as the Editor's answer names it.
type cancelledCommand struct {
	Outcome                   string `json:"Outcome"`
	RunningToolName           string `json:"RunningToolName"`
	RunningToolElapsedSeconds int    `json:"RunningToolElapsedSeconds"`
}

// withCancelledCommandEnd adds to a Cancelled answer whether the command has ended, and how to wait
// for one that has not. Why: the Editor answers as soon as it has asked the command to stop, and code
// that never looks at its cancellation token goes on after that, so a bare Cancelled reads as if the
// Editor were free. Any other answer, and one whose Editor stopped answering, is returned as it came.
func withCancelledCommandEnd(
	ctx context.Context,
	connection unityipc.Connection,
	result json.RawMessage,
	timing cancelTiming,
) json.RawMessage {
	var command cancelledCommand
	if json.Unmarshal(result, &command) != nil || command.Outcome != cancelOutcomeCancelled {
		return result
	}
	status, err := watchCancelledCommand(ctx, connection, command, timing)
	if err != nil {
		return result
	}
	if !command.holdsSlot(status) {
		return addResultFields(result, map[string]any{"Stopped": true})
	}
	return addResultFields(result, map[string]any{
		"Stopped":     false,
		"Message":     command.stillRunningMessage(status),
		"NextActions": cancelStillRunningNextActions(),
	})
}

// watchCancelledCommand reads the Editor's status until the command no longer holds the slot or the
// watch is over, and returns the last reading.
func watchCancelledCommand(
	ctx context.Context,
	connection unityipc.Connection,
	command cancelledCommand,
	timing cancelTiming,
) (editorStatusResponse, error) {
	deps := statusCommandDeps{probeTimeout: timing.answer, returnUnreachableAsError: true}
	deadline := time.Now().Add(timing.watch)
	for {
		isLastLook := !time.Now().Before(deadline)
		status, _, err := readEditorStatus(ctx, connection, deps)
		if err != nil {
			return editorStatusResponse{}, err
		}
		if isLastLook || !command.holdsSlot(*status) {
			return *status, nil
		}
		select {
		case <-ctx.Done():
			return editorStatusResponse{}, ctx.Err()
		case <-time.After(timing.watchInterval):
		}
	}
}

// holdsSlot reports whether the command still holds the Editor's command slot.
func (command cancelledCommand) holdsSlot(status editorStatusResponse) bool {
	return status.IsBusy && status.RunningToolName == command.RunningToolName &&
		// A later command of the same name starts its own count at zero.
		*status.RunningToolElapsedSeconds >= command.RunningToolElapsedSeconds
}

func (command cancelledCommand) stillRunningMessage(status editorStatusResponse) string {
	message := fmt.Sprintf("uloop %s was asked to stop but has not ended", command.RunningToolName)
	if status.SecondsSinceLastMainThreadTick < cancelBlockedMainThreadSeconds {
		return message + " yet."
	}
	return message + fmt.Sprintf(
		": Unity's main thread has not run for %.1fs, so the code or dialog that blocks it must finish first.",
		status.SecondsSinceLastMainThreadTick)
}

func cancelStillRunningNextActions() []string {
	return []string{
		"Run `uloop status` until it reports Ready, then send the next command.",
		"If the command does not end for minutes, restart the Editor with `uloop launch -r`.",
	}
}
