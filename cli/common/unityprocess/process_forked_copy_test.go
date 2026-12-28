//go:build darwin || linux

package unityprocess

import (
	"bufio"
	"context"
	"os"
	"os/exec"
	"slices"
	"strconv"
	"strings"
	"syscall"
	"testing"
	"time"
)

// standInEditorPath reads as an Editor's executable on macOS and Linux alike.
const standInEditorPath = "/Applications/Unity/Unity.app/Contents/MacOS/Unity"

// startEditorWithForkedCopy starts a stand-in for projectRoot's Editor together with a copy it forked that never
// became another program, and returns both process ids. A subshell is such a copy: it keeps its shell's arguments. Both
// end once the test closes their input. extraArgs are more arguments of the Editor's command line.
func startEditorWithForkedCopy(t *testing.T, projectRoot string, extraArgs ...string) (*exec.Cmd, int) {
	t.Helper()
	editor := exec.Command("/bin/sh")
	editor.Args = append([]string{
		standInEditorPath, "-c", "exec 3<&0; ( read -r line <&3 ) & echo $!; wait", "-projectPath", projectRoot,
	}, extraArgs...)
	// Why not StdinPipe: Wait closes that one, which would end the copy together with the Editor.
	input, heldOpen, err := os.Pipe()
	if err != nil {
		t.Fatalf("failed to open the stand-in's input: %v", err)
	}
	t.Cleanup(func() { _ = heldOpen.Close() })
	editor.Stdin = input
	output, err := editor.StdoutPipe()
	if err != nil {
		t.Fatalf("failed to open the stand-in's output: %v", err)
	}
	if err := editor.Start(); err != nil {
		t.Fatalf("failed to start the stand-in: %v", err)
	}
	_ = input.Close()
	t.Cleanup(func() {
		_ = heldOpen.Close()
		_ = editor.Wait()
	})
	line, err := bufio.NewReader(output).ReadString('\n')
	if err != nil {
		t.Fatalf("the stand-in did not report its copy: %v", err)
	}
	copyPid, err := strconv.Atoi(strings.TrimSpace(line))
	if err != nil {
		t.Fatalf("the stand-in reported no process id: %q", line)
	}
	return editor, copyPid
}

// Verifies the lookups find the Editor itself while a copy it forked still carries its command line, and find nothing
// once only that copy is left.
func TestFindRunningUnityProcessLeavesOutAForkedCopy(t *testing.T) {
	projectRoot := t.TempDir()
	editor, copyPid := startEditorWithForkedCopy(t, projectRoot)

	process, err := FindRunningUnityProcess(context.Background(), projectRoot)
	if err != nil {
		t.Fatalf("lookup failed: %v", err)
	}
	if process == nil || process.Pid != editor.Process.Pid {
		t.Fatalf("found %+v, want the Editor %d and not its copy %d", process, editor.Process.Pid, copyPid)
	}

	if err := editor.Process.Kill(); err != nil {
		t.Fatalf("failed to stop the stand-in: %v", err)
	}
	_ = editor.Wait()
	process, err = FindRunningUnityProcessDefinitively(context.Background(), projectRoot)
	if err != nil {
		t.Fatalf("lookup failed: %v", err)
	}
	if err := syscall.Kill(copyPid, 0); err != nil {
		t.Fatalf("the copy must outlive its Editor for this check to mean anything: %v", err)
	}
	if process != nil {
		t.Fatalf("found %+v, want nothing: only the copy %d is left", process, copyPid)
	}
}

// Verifies the copies of one project's Editor are found, before and after that Editor is gone, without the Editor
// itself or another project's copies.
func TestFindForkedEditorCopies(t *testing.T) {
	projectRoot := t.TempDir()
	editor, copyPid := startEditorWithForkedCopy(t, projectRoot)
	startEditorWithForkedCopy(t, t.TempDir())

	copies, err := FindForkedEditorCopies(context.Background(), projectRoot)
	if err != nil {
		t.Fatalf("lookup failed: %v", err)
	}
	if !slices.Equal(copies, []int{copyPid}) {
		t.Fatalf("copies = %v, want only %d", copies, copyPid)
	}

	if err := editor.Process.Kill(); err != nil {
		t.Fatalf("failed to stop the stand-in: %v", err)
	}
	_ = editor.Wait()
	copies, err = FindForkedEditorCopies(context.Background(), projectRoot)
	if err != nil {
		t.Fatalf("lookup failed: %v", err)
	}
	if !slices.Equal(copies, []int{copyPid}) {
		t.Fatalf("copies = %v, want %d to be found after its Editor is gone", copies, copyPid)
	}
}

// Verifies a process counts as a zombie from its exit until its parent collects it, and a running one never does.
func TestIsZombieProcess(t *testing.T) {
	if IsZombieProcess(os.Getpid()) {
		t.Fatal("this process is running")
	}
	command := exec.Command("/bin/sh", "-c", "exit 0")
	if err := command.Start(); err != nil {
		t.Fatalf("failed to start child: %v", err)
	}
	pid := command.Process.Pid

	deadline := time.Now().Add(10 * time.Second)
	for !IsZombieProcess(pid) {
		if time.Now().After(deadline) {
			_ = command.Wait()
			t.Fatal("an exited child nobody collected must become a zombie")
		}
		time.Sleep(10 * time.Millisecond)
	}

	if err := command.Wait(); err != nil {
		t.Fatalf("child failed: %v", err)
	}
	if IsZombieProcess(pid) {
		t.Fatal("a collected child is gone, not a zombie")
	}
}
