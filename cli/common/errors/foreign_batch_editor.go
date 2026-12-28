package clierrors

import "fmt"

// ForeignBatchEditorCloseAction says how to close a batch Unity uloop did not start, which uloop never does itself.
const ForeignBatchEditorCloseAction = "To close it, use the tool that started it " +
	"(for the official Unity CLI: `unity close <project path>`)."

// ForeignBatchEditorRunningText names the batch Unity that has the project open without uloop having started it.
func ForeignBatchEditorRunningText(pid int) string {
	return fmt.Sprintf("Unity is running for this project in batch mode, started by another tool (PID %d)", pid)
}

// ForeignBatchEditorWaitActions says what to do while such a Unity does not answer. Why no `uloop launch --restart` and
// no focus-window: launch refuses to stop it, and it has no window.
func ForeignBatchEditorWaitActions() []string {
	return []string{
		"If it is a build or a test run, wait until it ends; it may never start the uloop server.",
		"If it is an Editor that is starting, compiling, or reloading scripts, wait and retry.",
		ForeignBatchEditorCloseAction + " Then run `uloop launch`.",
	}
}
