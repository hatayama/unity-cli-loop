//go:build !windows

package dispatcher

import (
	"context"
	"errors"
	"os/exec"
	"strconv"
	"strings"
	"syscall"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// childProcessLookupTimeout keeps a system that does not answer from holding up the end of the Editor.
const childProcessLookupTimeout = 2 * time.Second

func configureDetachedUnityLaunchCommand(command *exec.Cmd) {
	command.SysProcAttr = &syscall.SysProcAttr{Setsid: true}
}

// killUnityProcess stops the Unity Editor. Unix needs no process-tree kill: an open file can be
// unlinked here, so a helper process that outlives the Editor cannot block the Temp cleanup.
func killUnityProcess(pid int) error {
	return killProcessById(pid)
}

// killStartedUnityProcess stops an Editor that this command has started itself, and then the programs that Editor had
// started. Why these too, unlike in killUnityProcess: Unity's package manager notices that the Editor is gone only when
// it has finished what it is copying, and until then it puts files back into a folder that was deleted in the meantime.
func killStartedUnityProcess(pid int) error {
	children := childProcessIDs(pid)
	err := killUnityProcess(pid)
	for _, child := range children {
		_ = killProcessById(child)
	}
	return err
}

// childProcessIDs returns the processes that pid has started, or none where that cannot be found out.
func childProcessIDs(pid int) []int {
	ctx, cancel := context.WithTimeout(context.Background(), childProcessLookupTimeout)
	defer cancel()
	output, _ := exec.CommandContext(ctx, "pgrep", "-P", strconv.Itoa(pid)).Output()
	children := []int{}
	for _, field := range strings.Fields(string(output)) {
		if child, err := strconv.Atoi(field); err == nil {
			children = append(children, child)
		}
	}
	return children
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
