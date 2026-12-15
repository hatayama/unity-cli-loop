package dispatcher

import (
	"bytes"
	"context"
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
