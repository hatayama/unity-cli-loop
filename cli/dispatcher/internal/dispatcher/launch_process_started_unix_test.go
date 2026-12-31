//go:build !windows

package dispatcher

import (
	"bufio"
	"os/exec"
	"strconv"
	"strings"
	"testing"
	"time"
)

func TestKillStartedUnityProcessEndsWhatTheEditorStarted(t *testing.T) {
	// Verifies that a program the Editor started does not outlive it, because it could go on writing into the project.
	editor := exec.Command("/bin/sh", "-c", "sleep 60 & echo $!; wait")
	output, err := editor.StdoutPipe()
	if err != nil {
		t.Fatal(err)
	}
	if err := editor.Start(); err != nil {
		t.Fatal(err)
	}
	line, err := bufio.NewReader(output).ReadString('\n')
	if err != nil {
		t.Fatal(err)
	}
	helper, err := strconv.Atoi(strings.TrimSpace(line))
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _ = killProcessById(helper) })

	if err := killStartedUnityProcess(editor.Process.Pid); err != nil {
		t.Fatal(err)
	}

	if err := editor.Wait(); err == nil {
		t.Fatal("the Editor ended by itself")
	}
	for deadline := time.Now().Add(10 * time.Second); isProcessAlive(helper); time.Sleep(10 * time.Millisecond) {
		if time.Now().After(deadline) {
			t.Fatal("the program that the Editor started goes on")
		}
	}
}
