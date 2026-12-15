//go:build !windows

package projectrunner

import (
	"bufio"
	"context"
	"fmt"
	"os"
	"os/exec"
	"strings"
	"syscall"
	"testing"
	"time"
)

const (
	interruptTestChildEnv      = "ULOOP_TEST_INTERRUPT_CHILD"
	interruptTestRepeatWindow  = 500 * time.Millisecond
	interruptTestCleanUpTime   = 2 * time.Second
	interruptTestCleanedUpCode = 7
)

func TestInterruptChildProcess(t *testing.T) {
	// Is the process that the other tests in this file interrupt. A normal test run skips it.
	if os.Getenv(interruptTestChildEnv) == "" {
		t.Skip("only runs as the child process of the interrupt tests")
	}
	ctx, stop := notifyInterrupt(context.Background(), interruptTestRepeatWindow)
	defer stop()
	fmt.Println("ready")
	<-ctx.Done()
	fmt.Println("interrupted")
	time.Sleep(interruptTestCleanUpTime)
	os.Exit(interruptTestCleanedUpCode)
}

func TestNotifyInterruptIgnoresTheSameInterruptArrivingTwice(t *testing.T) {
	// Verifies Ctrl+C in a terminal, which reaches the runner both directly and through the dispatcher, does not kill
	// the runner while it cleans up.
	status := interruptChildTwice(t, 0)

	if status.Signaled() || status.ExitStatus() != interruptTestCleanedUpCode {
		t.Fatalf("the runner must finish its clean-up: %v", status)
	}
}

func TestNotifyInterruptLetsALaterInterruptKill(t *testing.T) {
	// Verifies a second Ctrl+C still ends a runner whose clean-up takes too long.
	status := interruptChildTwice(t, 2*interruptTestRepeatWindow)

	if !status.Signaled() || status.Signal() != syscall.SIGINT {
		t.Fatalf("a later interrupt must kill the runner: %v", status)
	}
}

func interruptChildTwice(t *testing.T, delay time.Duration) syscall.WaitStatus {
	t.Helper()
	command := exec.Command(os.Args[0], "-test.run=^TestInterruptChildProcess$")
	command.Env = append(os.Environ(), interruptTestChildEnv+"=1")
	stdout, err := command.StdoutPipe()
	if err != nil {
		t.Fatal(err)
	}
	if err := command.Start(); err != nil {
		t.Fatal(err)
	}
	output := bufio.NewReader(stdout)
	waitForChildLine(t, output, "ready")
	sendInterrupt(t, command)
	waitForChildLine(t, output, "interrupted")
	time.Sleep(delay)
	sendInterrupt(t, command)
	if err := command.Wait(); err == nil {
		t.Fatal("the child must not end successfully")
	}
	return command.ProcessState.Sys().(syscall.WaitStatus)
}

func waitForChildLine(t *testing.T, output *bufio.Reader, expected string) {
	t.Helper()
	line, err := output.ReadString('\n')
	if err != nil || strings.TrimSpace(line) != expected {
		t.Fatalf("expected the child to print %q, got %q: %v", expected, line, err)
	}
}

func sendInterrupt(t *testing.T, command *exec.Cmd) {
	t.Helper()
	if err := command.Process.Signal(os.Interrupt); err != nil {
		t.Fatal(err)
	}
}
