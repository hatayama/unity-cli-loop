package dispatcher

import (
	"bytes"
	"context"
	"os"
	"strings"
	"testing"
	"time"
)

const interruptTestRunnerReady = "ready"

// cancelWhenReadyWriter cancels the dispatcher's context once the runner reports that it is running.
// The buffer is a named field because an embedded one would let io.Copy bypass Write.
type cancelWhenReadyWriter struct {
	output bytes.Buffer
	cancel context.CancelFunc
}

func (writer *cancelWhenReadyWriter) Write(data []byte) (int, error) {
	written, err := writer.output.Write(data)
	if strings.Contains(writer.output.String(), interruptTestRunnerReady) {
		writer.cancel()
	}
	return written, err
}

func runInterruptedTestRunner(t *testing.T, trap string, grace time.Duration) (int, string, string) {
	t.Helper()
	scriptPath := writeDispatcherTestScript(t,
		trap+"\necho "+interruptTestRunnerReady+"\nwhile :; do sleep 0.05; done")
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	stdout := &cancelWhenReadyWriter{cancel: cancel}
	var stderr bytes.Buffer
	code, err := runInterruptibleRunner(ctx, scriptPath, nil, stdout, &stderr, grace)
	if err != nil {
		t.Fatalf("a runner that started must report its exit code, not an error: %v", err)
	}
	return code, stdout.output.String(), stderr.String()
}

func TestRunInterruptibleRunnerLetsTheRunnerFinish(t *testing.T) {
	// Verifies an interrupted runner can clean up, and that its output and exit code reach the caller as they are.
	tests := []struct {
		name string
		trap string
		code int
	}{
		{name: "failure exit code", trap: "trap 'echo cleaned; exit 7' INT", code: 7},
		{name: "success exit code", trap: "trap 'echo cleaned; exit 0' INT", code: 0},
	}
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			code, stdout, stderr := runInterruptedTestRunner(t, test.trap, 30*time.Second)

			if code != test.code {
				t.Fatalf("exit code mismatch: got %d want %d", code, test.code)
			}
			if !strings.Contains(stdout, "cleaned") {
				t.Fatalf("the runner was stopped before it cleaned up: %q", stdout)
			}
			if stderr != "" {
				t.Fatalf("the dispatcher must not add its own error: %s", stderr)
			}
		})
	}
}

func TestRunInterruptibleRunnerKillsARunnerThatDoesNotFinish(t *testing.T) {
	// Verifies a runner that ignores the interrupt is killed after the grace period, so Ctrl+C cannot hang.
	startedAt := time.Now()

	code, _, _ := runInterruptedTestRunner(t, "trap '' INT", 200*time.Millisecond)

	if code == 0 {
		t.Fatal("a killed runner must not be reported as a success")
	}
	if elapsed := time.Since(startedAt); elapsed > 10*time.Second {
		t.Fatalf("the runner was not killed after the grace period: %s", elapsed)
	}
}

func TestRunRealCLICommandReportsAnInterruptBeforeTheRunnerStarts(t *testing.T) {
	// Verifies an interrupt that comes before the runner starts is reported as one, and not as a broken installation.
	// An executable that exists, because Windows looks for the file before it looks at the context.
	executablePath, err := os.Executable()
	if err != nil {
		t.Fatal(err)
	}
	ctx, cancel := context.WithCancel(context.Background())
	cancel()
	var stderr bytes.Buffer

	code := runRealCLICommand(ctx, executablePath, nil, &bytes.Buffer{}, &stderr)

	if code != 1 || !strings.Contains(stderr.String(), "INTERRUPTED") {
		t.Fatalf("unexpected result: code=%d stderr=%s", code, stderr.String())
	}
}

func TestKillOnLaterInterrupt(t *testing.T) {
	// Verifies the signals of the first interrupt leave the runner alone, and that one after the window kills it, so a
	// dispatcher that is asked twice leaves no runner behind.
	const window = 300 * time.Millisecond
	ctx, cancel := context.WithCancel(context.Background())
	// Room for every signal below, so that a watch that ends too early fails the test instead of blocking it.
	signals := make(chan os.Signal, 3)
	killed := make(chan time.Time, 1)
	finished := make(chan struct{})
	defer close(finished)
	go killOnLaterInterrupt(ctx, signals, window, func() { killed <- time.Now() }, finished)

	interruptedAt := time.Now()
	signals <- os.Interrupt
	cancel()
	signals <- os.Interrupt
	time.Sleep(2 * window)
	signals <- os.Interrupt

	select {
	case killedAt := <-killed:
		if killedAt.Sub(interruptedAt) < window {
			t.Fatal("the first interrupt must leave the runner time to clean up")
		}
	case <-time.After(10 * time.Second):
		t.Fatal("a later interrupt must kill the runner")
	}
}

func TestKillOnLaterInterruptEndsWithTheRunner(t *testing.T) {
	// Verifies the watch ends when the runner has finished, whether or not it was interrupted.
	for _, interrupted := range []bool{false, true} {
		ctx, cancel := context.WithCancel(context.Background())
		defer cancel()
		if interrupted {
			cancel()
		}
		finished := make(chan struct{})
		ended := make(chan struct{})
		go func() {
			killOnLaterInterrupt(ctx, nil, time.Hour, func() { t.Error("a finished runner must not be killed") }, finished)
			close(ended)
		}()

		close(finished)

		select {
		case <-ended:
		case <-time.After(10 * time.Second):
			t.Fatalf("the watch did not end (interrupted=%v)", interrupted)
		}
	}
}
