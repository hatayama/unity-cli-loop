package projectrunner

import (
	"context"
	"encoding/json"
	"errors"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

var errThrottledInBackground = errors.New("unity updates too slowly behind other windows")

// oneShotFocusDeps is an injection point so tests can focus and restore without a real Editor.
var oneShotFocusDeps = defaultConnectionRetryDeps

// oneShotFocusNotes are what the answer says when Unity was brought to the front, or could not be.
type oneShotFocusNotes struct {
	focused string
	failed  string
}

// focusThrottledOneShot brings Unity to the front when its start response says that it updates too slowly where it
// is, and returns the note for the answer and what gives the front back. The caller runs that on every exit.
// Why not always focus: most Editors keep their pace behind other windows, and focusing takes the screen away from
// what the user is doing.
func focusThrottledOneShot(
	ctx context.Context,
	connection unityipc.Connection,
	command string,
	startResponse json.RawMessage,
	notes oneShotFocusNotes,
) (string, func()) {
	if !startIsThrottled(startResponse) {
		return "", func() {}
	}

	controller := newConnectionRetryFocusController(connection, command, oneShotFocusDeps())
	controller.tryFocus(ctx, focusReasonThrottledInBackground, errThrottledInBackground)
	note := notes.failed
	if controller.focusSucceeded {
		note = notes.focused
	}
	return note, func() {
		// Not the caller's context: a cancelled one-shot must still give the front back.
		restoreContext, cancel := context.WithTimeout(context.Background(), focusRestoreTimeout)
		defer cancel()
		controller.restore(restoreContext)
	}
}

func startIsThrottled(startResponse json.RawMessage) bool {
	view := struct {
		ThrottledInBackground bool `json:"ThrottledInBackground"`
	}{}
	return json.Unmarshal(startResponse, &view) == nil && view.ThrottledInBackground
}
