package projectrunner

import (
	"context"
	"testing"
)

// waitingCommandStatusOverrides is an Editor answer in which uloop execute-dynamic-code holds the
// command slot but still waits for the main thread, which has been still for stallSeconds.
func waitingCommandStatusOverrides(stallSeconds float64) map[string]any {
	return map[string]any{
		"IsBusy":                         true,
		"RunningToolName":                "execute-dynamic-code",
		"RunningToolElapsedSeconds":      0,
		"RunningToolPhase":               "WaitingForMainThread",
		"SecondsSinceLastMainThreadTick": stallSeconds,
	}
}

// Verifies a command that only waits for a main thread still for minutes does not hide the stall:
// status reports MainThreadBlocked, names the waiting command, and keeps its running-tool fields.
func TestRunStatusCommandReportsMainThreadBlockedWhenTheRunningCommandOnlyWaitsForIt(t *testing.T) {
	projectRoot := writeFakeUnityProject(t)
	server := startFakeEditorStatusSequenceServer(t, projectRoot,
		editorStatusRPCResponse(editorStatusResultJSON(t, waitingCommandStatusOverrides(272))),
		editorStatusRPCResponse(editorStatusResultJSON(t, waitingCommandStatusOverrides(273))),
	)

	run := runStatusForTest(context.Background(), server.connection, nil,
		withDialogInspector(statusTestDeps(t), &fakeDialogInspector{}))

	report := assertStatusReport(t, run, "MainThreadBlocked")
	assertStatusFields(t, report, append(append([]string{}, statusTestEditorStateFields...), statusTestRunningToolFields...)...)
	assertStatusMessage(t, report, "Unity's main thread has not run for 273.0s; a dialog, a long import, or running code "+
		"is blocking it. uloop execute-dynamic-code is waiting for it.")
	assertStatusValue(t, report, "RunningToolName", "execute-dynamic-code")
	assertStatusValue(t, report, "RunningToolPhase", "WaitingForMainThread")
	assertStatusNextActions(t, report, []any{
		"Look at the Unity Editor for a modal dialog.",
		"Run uloop status again in a few seconds.",
		"If it stays blocked for minutes, restart the Editor with uloop launch -r.",
		"Another command sent now waits until this one has finished.",
	})
}

// Verifies a command waiting for a main thread that has been still for less than the stall
// threshold is still reported as Busy, so a short wait does not read as a blocked Editor.
func TestRunStatusCommandReportsBusyWhileTheWaitedForMainThreadIsStillBelowTheThreshold(t *testing.T) {
	projectRoot := writeFakeUnityProject(t)
	server := startFakeUnityResultServer(t, projectRoot, editorStatusBridgeCommandName,
		editorStatusResultJSON(t, waitingCommandStatusOverrides(0.5)))

	run := runStatusForTest(context.Background(), server.connection, nil, statusTestDeps(t))

	report := assertStatusReport(t, run, "Busy")
	assertStatusMessage(t, report, "uloop execute-dynamic-code has been running for 0s (WaitingForMainThread).")
}
