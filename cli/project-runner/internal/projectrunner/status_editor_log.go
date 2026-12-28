package projectrunner

import (
	"fmt"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// editorLogSilenceSeconds is how long the Editor log must stay silent, while the server refuses
// connections, before status says Unity is waiting. Why a minute: a normal start keeps writing to the
// log, but a single long import can leave it quiet for a while.
const editorLogSilenceSeconds = 60.0

// readRunningEditorLogActivity reads the log of the running Editor process: the -logFile its command line
// names, or else the default log when that one is this project's.
func readRunningEditorLogActivity(projectRoot string, process unityprocess.UnityProcess) (unityprocess.EditorLogActivity, bool) {
	path := process.LogFile
	if path == "" {
		path = unityprocess.EditorLogPathFor(projectRoot)
	}
	return unityprocess.ReadEditorLogActivity(projectRoot, path, time.Now())
}

// withEditorLogSilence adds what the Editor log says to a ServerUnavailable report. Before the package's
// C# loads, the log is the only sign of what the Editor does, and the usual candidates (starting,
// reloading, Safe Mode) do not fit a log that stopped. A log that cannot be found is said too, so the
// reader does not take the usual candidates as checked.
func withEditorLogSilence(
	report statusReport, projectRoot string, process unityprocess.UnityProcess, deps statusCommandDeps,
) statusReport {
	if deps.readEditorLogActivity == nil {
		return report
	}
	activity, ok := deps.readEditorLogActivity(projectRoot, process)
	if !ok {
		report.Message += " uloop could not find this Editor's log, so it cannot tell whether Unity is stuck " +
			"before it loads C#."
		report.NextActions = append(report.NextActions, sampleNextAction(process.Pid))
		return report
	}
	if activity.SecondsSinceWrite < editorLogSilenceSeconds {
		return report
	}
	silentSeconds := int(activity.SecondsSinceWrite)
	report.EditorLogSilentSeconds = &silentSeconds
	report.EditorLogLastLine = activity.LastLine
	if process.ForeignBatch {
		return withForeignBatchEditorLogSilence(report, process.Pid, silentSeconds)
	}
	report.Message = fmt.Sprintf("Unity is running for this project, but its uloop server is not accepting "+
		"connections, and Unity has not written to its Editor log for %ds. Unity is likely waiting before it "+
		"loads C#, for example on a package registry it cannot reach.", silentSeconds)
	report.NextActions = []string{
		readLastLogLineNextAction,
		"Fix what it waits for (for example the network or the registry), then restart the Editor with uloop launch -r.",
		sampleNextAction(process.Pid),
	}
	return report
}

const readLastLogLineNextAction = "Read EditorLogLastLine for what Unity was doing when the log stopped."

// withForeignBatchEditorLogSilence words the silence for a batch Unity uloop did not start. Why no restart: launch
// refuses it. Why a build is named too: a long build step writes nothing either, and waiting is right for that one.
func withForeignBatchEditorLogSilence(report statusReport, pid int, silentSeconds int) statusReport {
	report.Message = fmt.Sprintf("%s, but its uloop server is not accepting connections, and Unity has not written to its "+
		"Editor log for %ds. It is waiting, for example on a package registry it cannot reach, or it is a build or a test "+
		"run in a long step.", clierrors.ForeignBatchEditorRunningText(pid), silentSeconds)
	report.NextActions = append([]string{readLastLogLineNextAction}, report.NextActions...)
	report.NextActions = append(report.NextActions, sampleNextAction(pid))
	return report
}

// sampleNextAction says how to see where the Editor with pid is stuck.
func sampleNextAction(pid int) string {
	return fmt.Sprintf("If it stays like this, on macOS sample %d 5 shows where it is stuck (native frames only; "+
		"C# methods appear as ???).", pid)
}
