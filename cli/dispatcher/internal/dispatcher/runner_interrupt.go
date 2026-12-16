package dispatcher

import (
	"context"
	"errors"
	"io"
	"os"
	"os/exec"
	"os/signal"
	"runtime"
	"syscall"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
)

// runnerInterruptGrace covers the runner's longest clean-up: stopping a recording, which may take ten seconds, and
// giving the front back to the app the user was in, which may take two.
const runnerInterruptGrace = 15 * time.Second

// laterInterruptWindow is the time after which another interrupt is a new one. The project runner uses the same.
const laterInterruptWindow = time.Second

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

	// Watched from before the start, because an unwatched signal would end the dispatcher and leave the runner behind.
	signals := make(chan os.Signal, 1)
	signal.Notify(signals, os.Interrupt, syscall.SIGTERM)
	defer signal.Stop(signals)
	if err := command.Start(); err != nil {
		return 0, err
	}
	finished := make(chan struct{})
	defer close(finished)
	go killOnLaterInterrupt(ctx, signals, laterInterruptWindow, func() { _ = command.Process.Kill() }, finished)

	err := command.Wait()
	// The exit code is the runner's answer also after an interrupt, for which Wait reports the end of ctx instead.
	if command.ProcessState != nil {
		return command.ProcessState.ExitCode(), nil
	}
	return 0, err
}

// killOnLaterInterrupt kills the runner when the user asks to stop once more while it cleans up.
func killOnLaterInterrupt(
	ctx context.Context,
	signals <-chan os.Signal,
	window time.Duration,
	kill func(),
	finished <-chan struct{},
) {
	select {
	case <-ctx.Done():
	case <-finished:
		return
	}
	interruptedAt := time.Now()
	for {
		select {
		case <-finished:
			return
		case <-signals:
			if time.Since(interruptedAt) >= window {
				kill()
				return
			}
		}
	}
}

func interruptRunner(runner *os.Process) error {
	// Windows cannot send an interrupt to one process, and its console delivers Ctrl+C to the runner itself.
	if runtime.GOOS == "windows" {
		return nil
	}
	return runner.Signal(os.Interrupt)
}

// interruptedErrorOr returns failure, unless the runner could not be prepared or started because the user interrupted
// the command. The advice in failure would then send the user after a problem that does not exist.
func interruptedErrorOr(cause error, failure clierrors.CLIError) clierrors.CLIError {
	if errors.Is(cause, context.Canceled) {
		return clierrors.ClassifyError(cause, clierrors.ErrorContext{ProjectRoot: failure.ProjectRoot})
	}
	return failure
}
