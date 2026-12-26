package projectrunner

import "fmt"

// editorLogSilenceSeconds is how long the Editor log must stay silent, while the server refuses
// connections, before status says Unity is waiting. Why a minute: a normal start keeps writing to the
// log, but a single long import can leave it quiet for a while.
const editorLogSilenceSeconds = 60.0

// withEditorLogSilence turns a ServerUnavailable report into one about a silent Editor log when the log has
// not grown for editorLogSilenceSeconds. Before the package's C# loads, the log is the only sign of what
// the Editor does, and the usual candidates (starting, reloading, Safe Mode) do not fit a log that stopped.
func withEditorLogSilence(report statusReport, projectRoot string, deps statusCommandDeps) statusReport {
	if deps.readEditorLogActivity == nil {
		return report
	}
	activity, ok := deps.readEditorLogActivity(projectRoot)
	if !ok || activity.SecondsSinceWrite < editorLogSilenceSeconds {
		return report
	}
	silentSeconds := int(activity.SecondsSinceWrite)
	report.EditorLogSilentSeconds = &silentSeconds
	report.EditorLogLastLine = activity.LastLine
	report.Message = fmt.Sprintf("Unity is running for this project, but its uloop server is not accepting "+
		"connections, and Unity has not written to its Editor log for %ds. Unity is likely waiting before it "+
		"loads C#, for example on a package registry it cannot reach.", silentSeconds)
	report.NextActions = []string{
		"Read EditorLogLastLine for what Unity was doing when the log stopped.",
		"Fix what it waits for (for example the network or the registry), then restart the Editor with uloop launch -r.",
		"On macOS, sample <Unity process id> 5 shows where it is stuck (native frames only; C# methods appear as ???).",
	}
	return report
}
