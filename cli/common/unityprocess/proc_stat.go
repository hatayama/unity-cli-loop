package unityprocess

import (
	"bytes"
	"errors"
	"fmt"
	"strconv"
	"strings"
)

// linuxForkedWithoutExecFlag is PF_FORKNOEXEC in the kernel's process flags: the process was forked and has not become
// another program since.
const linuxForkedWithoutExecFlag = 0x40

// Positions in /proc/<pid>/stat, counted from the state, which is the first field after the command name.
const (
	linuxStatStateIndex       = 0
	linuxStatFlagsIndex       = 6
	linuxStatThreadCountIndex = 17
)

// linuxProcStat holds what the process scan needs from /proc/<pid>/stat.
type linuxProcStat struct {
	state       string
	flags       uint64
	threadCount int
}

// parseLinuxProcStat reads the content of /proc/<pid>/stat. It has no Linux-specific dependency, so it stays in a shared
// file and runs in every OS's CI.
func parseLinuxProcStat(buf []byte) (linuxProcStat, error) {
	// Why the last parenthesis: the command name before it may itself contain spaces and parentheses.
	nameEnd := bytes.LastIndexByte(buf, ')')
	if nameEnd < 0 {
		return linuxProcStat{}, errors.New("process stat has no command name")
	}
	fields := strings.Fields(string(buf[nameEnd+1:]))
	if len(fields) <= linuxStatThreadCountIndex {
		return linuxProcStat{}, fmt.Errorf("process stat has only %d fields after the command name", len(fields))
	}
	flags, err := strconv.ParseUint(fields[linuxStatFlagsIndex], 10, 64)
	if err != nil {
		return linuxProcStat{}, fmt.Errorf("process stat flags: %w", err)
	}
	threadCount, err := strconv.Atoi(fields[linuxStatThreadCountIndex])
	if err != nil {
		return linuxProcStat{}, fmt.Errorf("process stat thread count: %w", err)
	}
	return linuxProcStat{state: fields[linuxStatStateIndex], flags: flags, threadCount: threadCount}, nil
}

// hasExited reports whether the whole process has exited and only its entry is left for its parent to collect.
// Why the thread count: the state is the first thread's, and the others can still be exiting, with the process's files
// and locks open, after that one is done.
func (stat linuxProcStat) hasExited() bool {
	return (stat.state == "Z" || stat.state == "X") && stat.threadCount <= 1
}

// isForkedCopy reports whether the process is a copy of its parent that has not become another program.
func (stat linuxProcStat) isForkedCopy() bool {
	return stat.flags&linuxForkedWithoutExecFlag != 0
}
