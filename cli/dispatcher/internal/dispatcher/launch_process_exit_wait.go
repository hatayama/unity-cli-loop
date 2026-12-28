package dispatcher

import (
	"context"
	"errors"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

func waitForUnityProcessExit(ctx context.Context, projectRoot string, pid int, pollInterval time.Duration, timeout time.Duration) error {
	return waitForUnityProcessExitWithDeps(ctx, projectRoot, pid, pollInterval, timeout, defaultLaunchDeps())
}

func waitForUnityProcessExitWithDeps(ctx context.Context, projectRoot string, pid int, pollInterval time.Duration, timeout time.Duration, deps launchDeps) error {
	timeoutContext, cancel := context.WithTimeout(ctx, timeout)
	defer cancel()
	timeoutError := func() error {
		if ctx.Err() != nil {
			return ctx.Err()
		}
		return launchProcessExitTimeoutError{
			projectRoot: projectRoot,
			pid:         pid,
			timeout:     timeout,
		}
	}

	ticker := time.NewTicker(pollInterval)
	defer ticker.Stop()

	for {
		runningProcess, err := deps.findRunningUnityProcess(timeoutContext, projectRoot)
		// Why no failure: the batch Editor of another tool is not the one that was stopped. Starting an Editor beside it
		// is prevented by the lockfile it holds.
		if errors.As(err, &unityprocess.ForeignBatchEditorError{}) {
			runningProcess, err = nil, nil
		}
		if err != nil {
			if timeoutContext.Err() != nil {
				return timeoutError()
			}
			return err
		}
		// Why the pid check too: on macOS the scan skips a process whose arguments it cannot read, which an
		// exiting Editor turns into before it is gone, and a launch right after would then meet the old Editor.
		if (runningProcess == nil || runningProcess.Pid != pid) && !deps.isProcessAlive(pid) {
			return nil
		}

		select {
		case <-timeoutContext.Done():
			return timeoutError()
		case <-ticker.C:
		}
	}
}
