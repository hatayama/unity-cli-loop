//go:build !windows

package dispatcher

import (
	"errors"
	"os/exec"
	"syscall"
)

func configureDetachedUnityLaunchCommand(command *exec.Cmd) {
	command.SysProcAttr = &syscall.SysProcAttr{Setsid: true}
}

// killUnityProcess stops the Unity Editor. Unix needs no process-tree kill: an open file can be
// unlinked here, so a helper process that outlives the Editor cannot block the Temp cleanup.
func killUnityProcess(pid int) error {
	return killProcessById(pid)
}

// isProcessAlive reports whether pid still names a process. A permission error means it exists but belongs to
// another user.
func isProcessAlive(pid int) bool {
	err := syscall.Kill(pid, 0)
	return err == nil || errors.Is(err, syscall.EPERM)
}
