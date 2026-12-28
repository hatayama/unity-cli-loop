package unityprocess

import (
	"context"
	"runtime"
	"slices"
)

// FindForkedEditorCopies returns the process ids of the copies that projectRoot's Editor forked and that never became
// another program. macOS and Linux start a program by copying the calling process first. A copy that gets stuck there
// keeps the Editor's command line, and it keeps the Editor's lock on the project even after the Editor is gone.
func FindForkedEditorCopies(ctx context.Context, projectRoot string) ([]int, error) {
	// Why not scan on Windows: it starts a program without copying the caller, and listing its processes is slow.
	if runtime.GOOS == "windows" {
		return nil, nil
	}
	processes, err := listUnityProcessesAndForkedCopies(ctx)
	if err != nil {
		return nil, err
	}
	copyPids := []int{}
	for _, process := range processes {
		// Why not a copy of a batch Editor uloop did not start: callers stop what is listed here, and that Editor belongs
		// to someone else.
		if process.isForkedCopy && !process.ForeignBatch && process.projectPath != "" && isProjectPath(process.projectPath, projectRoot) {
			copyPids = append(copyPids, process.Pid)
		}
	}
	return copyPids, nil
}

// listUnityProcesses lists the running Editors. It leaves out their forked copies, which carry an Editor's command line
// but never answer as one: taking a copy for the Editor would stop the copy and leave the Editor running.
func listUnityProcesses(ctx context.Context) ([]UnityProcess, error) {
	processes, err := listUnityProcessesAndForkedCopies(ctx)
	if err != nil {
		return nil, err
	}
	return slices.DeleteFunc(processes, func(process UnityProcess) bool { return process.isForkedCopy }), nil
}
