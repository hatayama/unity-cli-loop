package projectrunner

import (
	"fmt"

	"github.com/hatayama/unity-cli-loop/common/clicore"
)

// classifyEditorState picks the state of an Editor that answered. The order is the contract: a
// dialog the Editor reports comes first because it is what holds the main thread, even under a
// running command; a running command explains a busy main thread unless it only waits for that
// thread; and the compile values are refreshed by the main thread, so they are stale while it is
// blocked.
func classifyEditorState(response editorStatusResponse) string {
	if len(response.OpenDialogs) > 0 {
		return statusStateBlockedByDialog
	}
	if response.IsBusy {
		if isWaitingForBlockedMainThread(response) {
			return statusStateMainThreadBlocked
		}
		return statusStateBusy
	}
	if !response.HasEditorState {
		return statusStateStarting
	}
	if response.SecondsSinceLastMainThreadTick >= editorStatusMainThreadStallThresholdSeconds {
		return statusStateMainThreadBlocked
	}
	if response.IsCompiling {
		return statusStateCompiling
	}
	if response.IsUpdating {
		return statusStateImportingAssets
	}
	return statusStateReady
}

// isWaitingForBlockedMainThread reports whether the running command waits for a main thread that
// has been still past the stall threshold. Why not Busy then: such a command runs none of its own
// code, so something else holds the main thread, and launch keeps a probe of this kind waiting
// for the whole of a stalled startup.
func isWaitingForBlockedMainThread(response editorStatusResponse) bool {
	return response.RunningToolPhase == waitingForMainThreadPhase &&
		response.SecondsSinceLastMainThreadTick >= editorStatusMainThreadStallThresholdSeconds
}

func editorStateMessage(state string, response editorStatusResponse) string {
	switch state {
	case statusStateBusy:
		return fmt.Sprintf("uloop %s has been running for %ds (%s).",
			response.RunningToolName, *response.RunningToolElapsedSeconds, response.RunningToolPhase)
	case statusStateStarting:
		return "The uloop server answered, but Unity has not reported its Editor state yet."
	case statusStateMainThreadBlocked:
		message := fmt.Sprintf(
			"Unity's main thread has not run for %.1fs; a dialog, a long import, or running code is blocking it.",
			response.SecondsSinceLastMainThreadTick)
		if response.IsBusy {
			message += fmt.Sprintf(" uloop %s is waiting for it.", response.RunningToolName)
		}
		return message
	case statusStateCompiling:
		return "Unity is compiling scripts; a domain reload follows."
	case statusStateImportingAssets:
		return "Unity is importing assets."
	default:
		return "Unity is idle and can take a command now."
	}
}

const busyCommandWaitsNextAction = "Another command sent now waits until this one has finished."

// addRunningToolFields copies the command that holds the slot into the report.
func addRunningToolFields(report *statusReport, response editorStatusResponse) {
	report.RunningToolName = response.RunningToolName
	report.RunningToolElapsedSeconds = response.RunningToolElapsedSeconds
	report.RunningToolPhase = response.RunningToolPhase
}

func newStatusReport(state string, message string) statusReport {
	return statusReport{
		State:       state,
		Ready:       state == statusStateReady,
		Message:     message,
		NextActions: statusNextActions(state),
	}
}

// statusNextActions returns an empty, non-nil list for Ready so the output prints [] there.
func statusNextActions(state string) []string {
	const runAgainShortly = "Run uloop status again in a few seconds."
	switch state {
	case statusStateBlockedByDialog:
		// Why the guidance for a dialog uloop cannot press: a report that skipped
		// withDialogAnswerGuidance must not send the reader to a press that cannot work.
		return clicore.DialogAnswerNextActions(nil, false, dialogClosedNextAction)
	case statusStateBusy:
		return []string{
			"Wait for the running command to finish, then run uloop status again.",
			busyCommandWaitsNextAction,
		}
	case statusStateStarting, statusStateCompiling, statusStateImportingAssets:
		return []string{runAgainShortly}
	case statusStateMainThreadBlocked:
		return []string{
			"Look at the Unity Editor for a modal dialog.",
			runAgainShortly,
			"If it stays blocked for minutes, restart the Editor with uloop launch -r.",
		}
	case statusStateNotResponding:
		return []string{
			"Run uloop status again.",
			"If this repeats, look at the Unity Editor or restart it with uloop launch -r.",
		}
	case statusStateServerUnavailable:
		return []string{
			"Run uloop status again in 5-10 seconds.",
			"If it stays ServerUnavailable, look at the Unity Editor: a Safe Mode window means the compile errors must be fixed first.",
		}
	case statusStateNotRunning:
		return []string{"Start it with uloop launch."}
	case statusStateUnreachable:
		return []string{
			"Run uloop status again.",
			"Check whether the Unity Editor for this project is open.",
		}
	default:
		return []string{}
	}
}
