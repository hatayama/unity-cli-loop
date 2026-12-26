//go:build darwin

package unityprocess

import (
	"context"
	"fmt"

	"golang.org/x/sys/unix"
)

// From <sys/proc.h>, which golang.org/x/sys does not carry.
const (
	// macProcessCalledExecFlag is P_EXEC: the process has become a program of its own since it was forked.
	macProcessCalledExecFlag = 0x4000
	// macZombieProcessState is SZOMB: the process has exited and its parent has not collected it.
	macZombieProcessState = 5
)

// listUnityProcessesMac enumerates Unity Editor processes via the kern.proc.all and
// kern.procargs2 sysctl nodes instead of exec'ing /bin/ps, so Unity process discovery
// keeps working inside sandboxes that deny exec of external binaries (ps included) but
// still permit process-info syscalls.
func listUnityProcessesMac(ctx context.Context) ([]UnityProcess, error) {
	if err := ctx.Err(); err != nil {
		return nil, err
	}

	kinfoProcs, err := unix.SysctlKinfoProcSlice("kern.proc.all")
	if err != nil {
		return nil, fmt.Errorf("failed to retrieve Unity process list: %w", err)
	}

	processes := []UnityProcess{}
	for _, kinfoProc := range kinfoProcs {
		pid := int(kinfoProc.Proc.P_pid)
		if pid <= 0 {
			continue
		}

		args, err := macProcessArgs(pid)
		if err != nil || len(args) == 0 {
			// Reading another user's process args fails (EPERM). Non-root ps could
			// not read those processes' arguments either, so they never matched
			// before; skipping them preserves prior behavior.
			continue
		}

		process, matched := matchMacUnityProcess(pid, args)
		if !matched {
			continue
		}
		process.isForkedCopy = kinfoProc.Proc.P_flag&macProcessCalledExecFlag == 0
		processes = append(processes, process)
	}
	return processes, nil
}

// macProcessArgs reads a process's argv via the kern.procargs2 sysctl node.
func macProcessArgs(pid int) ([]string, error) {
	buf, err := unix.SysctlRaw("kern.procargs2", pid)
	if err != nil {
		return nil, err
	}
	return parseMacProcArgs2(buf)
}

// IsZombieProcess reports whether pid has exited while its parent has not collected it yet.
func IsZombieProcess(pid int) bool {
	kinfoProc, err := unix.SysctlKinfoProc("kern.proc.pid", pid)
	return err == nil && kinfoProc.Proc.P_stat == macZombieProcessState
}
