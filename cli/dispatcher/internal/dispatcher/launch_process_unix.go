//go:build !windows

package dispatcher

import (
	"errors"
	"os/exec"
	"syscall"

	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

func configureDetachedUnityLaunchCommand(command *exec.Cmd) {
	command.SysProcAttr = &syscall.SysProcAttr{Setsid: true}
}

// killUnityProcess stops the Unity Editor. Unix needs no process-tree kill: an open file can be
// unlinked here, so a helper process that outlives the Editor cannot block the Temp cleanup.
func killUnityProcess(pid int) error {
	return killProcessById(pid)
}

// isProcessAlive reports whether pid names a process that has not exited. A permission error means it exists but
// belongs to another user.
func isProcessAlive(pid int) bool {
	err := syscall.Kill(pid, 0)
	if err != nil && !errors.Is(err, syscall.EPERM) {
		return false
	}
	// Why ask about a zombie: the call above also succeeds for a process that has exited until its parent collects it.
	// Where nothing does, as under a container's first process that ignores its children, the wait would never end.
	return !unityprocess.IsZombieProcess(pid)
}
