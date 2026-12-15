package dispatcher

import (
	"context"
	"io"
	"os"
	"os/exec"
	"runtime"
	"time"
)

// runnerInterruptGrace covers the runner's longest clean-up: stopping a recording, which may take ten seconds, and
// giving the front back to the app the user was in, which may take two.
const runnerInterruptGrace = 15 * time.Second

// runInterruptibleRunner runs the project runner and returns its exit code. When ctx ends, the runner is asked to stop
// and gets the grace period to clean up before it is killed. The error is set only when the runner could not be run.
func runInterruptibleRunner(
	ctx context.Context,
	runnerPath string,
	args []string,
	stdout io.Writer,
	stderr io.Writer,
	grace time.Duration,
) (int, error) {
	command := exec.CommandContext(ctx, runnerPath, args...)
	command.Stdout = stdout
	command.Stderr = stderr
	command.Stdin = os.Stdin
	command.Env = os.Environ()
	command.Cancel = func() error { return interruptRunner(command.Process) }
	command.WaitDelay = grace

	err := command.Run()
	// The exit code is the runner's answer also after an interrupt, for which Run reports the end of ctx instead.
	if command.ProcessState != nil {
		return command.ProcessState.ExitCode(), nil
	}
	return 0, err
}

func interruptRunner(runner *os.Process) error {
	// Windows cannot send an interrupt to one process, and its console delivers Ctrl+C to the runner itself.
	if runtime.GOOS == "windows" {
		return nil
	}
	return runner.Signal(os.Interrupt)
}
