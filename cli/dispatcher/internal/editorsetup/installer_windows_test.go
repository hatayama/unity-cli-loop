//go:build windows

package editorsetup

import (
	"context"
	"errors"
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"syscall"
	"testing"
	"time"

	"golang.org/x/sys/windows"
)

const (
	// testProgramVariable makes this test program behave like an installer: it names the file for its command line.
	testProgramVariable = "ULOOP_TEST_PROGRAM"
	// testExitCodeVariable is the exit code it ends with, after the file named in testStopVariable is there.
	testExitCodeVariable = "ULOOP_TEST_EXIT_CODE"
	testStopVariable     = "ULOOP_TEST_STOP"
)

func TestMain(m *testing.M) {
	if path := os.Getenv(testProgramVariable); path != "" {
		os.Exit(runAsTestProgram(path))
	}
	os.Exit(m.Run())
}

func runAsTestProgram(path string) int {
	commandLine := windows.UTF16PtrToString(syscall.GetCommandLine())
	if err := os.WriteFile(path, []byte(commandLine), 0o644); err != nil {
		return 99
	}
	for deadline := time.Now().Add(30 * time.Second); !exists(os.Getenv(testStopVariable)) && time.Now().Before(deadline); {
		time.Sleep(10 * time.Millisecond)
	}
	code, _ := strconv.Atoi(os.Getenv(testExitCodeVariable))
	return code
}

// testProgram is a program that writes down its command line and runs until it is told to stop.
type testProgram struct {
	path        string
	commandLine string
	stopFile    string
}

func newTestProgram(t *testing.T, exitCode int) testProgram {
	t.Helper()
	folder := filepath.Join(t.TempDir(), "with space")
	program := testProgram{
		path: filepath.Join(folder, "program.exe"), commandLine: filepath.Join(folder, "command line"), stopFile: filepath.Join(folder, "stop"),
	}
	content, err := os.ReadFile(os.Args[0])
	if err != nil {
		t.Fatal(err)
	}
	if err := writeFile(program.path, content); err != nil {
		t.Fatal(err)
	}
	t.Setenv(testProgramVariable, program.commandLine)
	t.Setenv(testExitCodeVariable, strconv.Itoa(exitCode))
	t.Setenv(testStopVariable, program.stopFile)
	return program
}

func (program testProgram) stop(t *testing.T) {
	t.Helper()
	if err := os.WriteFile(program.stopFile, nil, 0o644); err != nil {
		t.Fatal(err)
	}
}

func TestRunInstallerPassesTheArgumentsOnAndWaits(t *testing.T) {
	// Verifies with a real program that it gets the arguments as they are, without quotes around the spaces, and that its
	// exit code decides about success.
	const arguments = `/S /D=C:\Program Files\Unity\Hub\Editor\6000.3.5f1`
	for name, exitCode := range map[string]int{"success": 0, "failure": 2} {
		t.Run(name, func(t *testing.T) {
			program := newTestProgram(t, exitCode)
			program.stop(t)

			err := runInstaller(context.Background(), program.path, arguments, false)

			var exit installerExitError
			if exitCode == 0 && err != nil || exitCode != 0 && (!errors.As(err, &exit) || exit.code != uint32(exitCode)) {
				t.Fatalf("got %v, want exit code %d", err, exitCode)
			}
			if commandLine, err := os.ReadFile(program.commandLine); err != nil || !strings.HasSuffix(string(commandLine), `" `+arguments) {
				t.Fatalf("the program got %q, %v", commandLine, err)
			}
		})
	}
}

func TestRunInstallerLeavesAnInstallerAloneWhenItIsInterrupted(t *testing.T) {
	// Verifies with a real program that an interruption ends only the wait, that the program is known to be running until
	// it ends, and that its file can be deleted then.
	program := newTestProgram(t, 0)
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	go func() {
		for !exists(program.commandLine) {
			time.Sleep(10 * time.Millisecond)
		}
		cancel()
	}()

	err := runInstaller(ctx, program.path, "/S", false)

	if !errors.Is(err, errInstallerGoesOn) || !isRunning(program.path) {
		t.Fatalf("got %v, running: %t", err, isRunning(program.path))
	}
	program.stop(t)
	for deadline := time.Now().Add(20 * time.Second); isRunning(program.path); time.Sleep(20 * time.Millisecond) {
		if time.Now().After(deadline) {
			t.Fatal("the program seems to run for ever")
		}
	}
	if err := os.Remove(program.path); err != nil {
		t.Fatal(err)
	}
}

func TestAnInstallerCanStartWhileNobodyCanChangeIt(t *testing.T) {
	// Verifies that the file which was checked is the one that is started: while it is open it can be read and started, but
	// neither written to, nor renamed, nor deleted.
	program := newTestProgram(t, 0)
	program.stop(t)
	file, err := openUnchangeable(program.path)
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _ = file.Close() }()

	if err := os.WriteFile(program.path, nil, 0o644); err == nil {
		t.Error("the file could be changed")
	}
	if err := os.Rename(program.path, program.path+".old"); err == nil {
		t.Error("the file could be renamed")
	}
	if err := os.Remove(program.path); err == nil {
		t.Error("the file could be deleted")
	}
	if err := checkWindowsSigner(context.Background(), program.path); !errors.Is(err, errNotSignedByUnity) {
		t.Errorf("the signature: %v", err)
	}
	if err := runInstaller(context.Background(), program.path, "/S", false); err != nil {
		t.Errorf("start: %v", err)
	}
	if err := file.Close(); err != nil {
		t.Fatal(err)
	}
	if err := os.Remove(program.path); err != nil {
		t.Errorf("the file stays locked: %v", err)
	}
}

func TestCheckWindowsSignerKnowsSomebodyElsesSignature(t *testing.T) {
	// Verifies with a program of Windows that a good signature of somebody else is refused, and that the reader learns
	// whose it is. PSModulePath is as a newer PowerShell leaves it, with modules Windows PowerShell cannot load.
	t.Setenv("PSModulePath", filepath.Join(t.TempDir(), "PowerShell", "7", "Modules"))
	path := filepath.Join(os.Getenv("SystemRoot"), "System32", "WindowsPowerShell", "v1.0", "powershell.exe")

	err := checkWindowsSigner(context.Background(), path)

	if !errors.Is(err, errNotSignedByUnity) || !strings.Contains(err.Error(), "Microsoft") {
		t.Fatalf("got %v", err)
	}
}
