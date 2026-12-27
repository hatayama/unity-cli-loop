package projectrunner

import (
	"context"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// findDialogBehindBusy returns the dialogs behind a busy answer whose slot holder waits for a main thread
// that has been still for a second, and nil when err is not such an answer, probe is nil, or the look
// finds none. It only looks: it never reports the dialog to Unity, so the holder, which may be a compile
// uloop said keeps running, is not failed.
// Why look at all: this send was never run, so a dialog that holds the slot is what the caller must
// answer, while waiting for the holder would last until someone else answers it.
// Why only a still holder waiting for the main thread: busy answers between back-to-back commands are
// ordinary, and a look starts osascript on macOS.
func findDialogBehindBusy(
	ctx context.Context,
	connection unityipc.Connection,
	err error,
	probe func(context.Context, unityipc.Connection) (statusReport, error),
) []statusDialog {
	if probe == nil {
		return nil
	}
	holder, ok := decodeServerBusyHolder(err)
	if !ok || holder.RunningToolPhase != waitingForMainThreadPhase ||
		holder.SecondsSinceLastMainThreadTick == nil ||
		*holder.SecondsSinceLastMainThreadTick < editorStatusEarlyStallSeconds {
		return nil
	}
	return findDialog(ctx, connection, probe)
}
