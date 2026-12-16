package projectrunner

import (
	"context"
	"encoding/json"
	"errors"

	"github.com/hatayama/unity-cli-loop/common/tooldocs"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	recordVideoFocusedNote = "Unity updated too slowly behind other windows to keep the frame rate, so uloop brought it " +
		"to the front while recording."
	recordVideoFocusFailedNote = "Unity updated too slowly behind other windows to keep the frame rate, and uloop could " +
		"not bring it to the front, so frames are missing from this clip."
)

var errRecordingThrottledInBackground = errors.New("unity updates too slowly behind other windows to keep the recording's frame rate")

// recordVideoFocusDeps is an injection point so tests can focus and restore without a real Editor.
var recordVideoFocusDeps = defaultConnectionRetryDeps

// focusThrottledRecording brings Unity to the front when its start response says that it cannot keep the frame rate
// where it is, and returns what gives the front back. The caller runs that on every exit.
// Why not always focus: most recordings keep their frame rate behind other windows, and focusing takes the screen
// away from what the user is doing.
func focusThrottledRecording(
	ctx context.Context,
	connection unityipc.Connection,
	startResponse json.RawMessage,
	report *recordVideoOneShotReport,
) func() {
	if !recordVideoStartIsThrottled(startResponse) {
		return func() {}
	}

	controller := newConnectionRetryFocusController(connection, tooldocs.RecordVideoCommandName, recordVideoFocusDeps())
	controller.tryFocus(ctx, focusReasonRecordingThrottled, errRecordingThrottledInBackground)
	report.FocusWindowNote = recordVideoFocusFailedNote
	if controller.focusSucceeded {
		report.FocusWindowNote = recordVideoFocusedNote
	}
	return func() {
		// Not the caller's context: a cancelled one-shot must still give the front back.
		restoreContext, cancel := context.WithTimeout(context.Background(), focusRestoreTimeout)
		defer cancel()
		controller.restore(restoreContext)
	}
}

func recordVideoStartIsThrottled(startResponse json.RawMessage) bool {
	view := struct {
		ThrottledInBackground bool `json:"ThrottledInBackground"`
	}{}
	return json.Unmarshal(startResponse, &view) == nil && view.ThrottledInBackground
}
