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

func TestCreateProjectEndsUnityWithWhatItStarted(t *testing.T) {
	// Verifies that a program the Editor started does not outlive it when create-project ends that Editor, because it
	// could go on writing into the project, and that programs of others are left alone.
	other := exec.Command("sleep", "60")
	if err := other.Start(); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		_ = other.Process.Kill()
		_ = other.Wait()
	})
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

	if err := defaultCreateProjectDeps().endEditor(editor.Process.Pid); err != nil {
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
	if !isProcessAlive(other.Process.Pid) {
		t.Fatal("a program that has nothing to do with the Editor was ended")
	}
}
