package unityprocess

import (
	"context"
	"fmt"
	"os"
)

// ForeignBatchEditorError reports that the project is open in a batch Unity process uloop launch did not start. Such a
// process may be a build or a test run of someone else, so uloop must neither reuse nor stop it.
type ForeignBatchEditorError struct {
	Pid int
}

func (err ForeignBatchEditorError) Error() string {
	return fmt.Sprintf("a Unity process that uloop did not start (PID %d) has this project open in batch mode", err.Pid)
}

// FindAnyRunningUnityProcess returns the running Editor listed for projectRoot, whoever started it, or nil when none
// is. It is for callers that only talk to the Editor, wait for it or report it: the process it returns may be a build or
// a test run, which must not be stopped. A caller that may stop the Editor uses FindRunningUnityProcess.
func FindAnyRunningUnityProcess(ctx context.Context, projectRoot string) (*UnityProcess, error) {
	processes, err := listUnityProcesses(ctx)
	if err != nil {
		return nil, err
	}
	process, _, err := selectProjectProcess(processes, projectRoot)
	return process, err
}

// FindAnyRunningUnityProcessDefinitively is FindAnyRunningUnityProcess for callers that conclude from a nil result that
// no Editor is running for the project: it returns nil only when no running Editor can be the project's, and
// ErrUnidentifiedUnityEditor when an Editor whose project is unknown may be.
func FindAnyRunningUnityProcessDefinitively(ctx context.Context, projectRoot string) (*UnityProcess, error) {
	processes, err := listUnityProcesses(ctx)
	if err != nil {
		return nil, err
	}
	return selectProjectProcessDefinitively(processes, projectRoot)
}

// refuseForeignBatchEditor passes a lookup's answer on, except a batch Editor uloop did not start, which becomes a
// ForeignBatchEditorError. Why an error and not nil: nil reads as "no Editor runs", and launch would then delete the
// Temp directory of a running build.
func refuseForeignBatchEditor(process *UnityProcess, err error) (*UnityProcess, error) {
	if err != nil || process == nil || !process.ForeignBatch {
		return process, err
	}
	return nil, ForeignBatchEditorError{Pid: process.Pid}
}

// isProjectOpen reports whether some Editor holds the lockfile of the project at projectRoot. With no listed Editor that
// names the project, a listed batch Editor of unknown project is then the likely owner; without a held lockfile, it works
// on another project. Why the lockfile and not the process's working directory: no way to read that works on every
// operating system.
func isProjectOpen(projectRoot string) (bool, error) {
	held, err := IsLockfileHeld(LockfilePath(projectRoot))
	if os.IsNotExist(err) {
		return false, nil
	}
	if err != nil {
		return false, fmt.Errorf("could not check whether a Unity process has this project open: %w", err)
	}
	return held, nil
}
