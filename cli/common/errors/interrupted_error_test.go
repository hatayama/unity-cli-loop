package clierrors

import (
	"context"
	"fmt"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// Verifies a command that ended because the user interrupted it says so, also when the interrupt came while it was
// connecting, instead of reporting an internal error or an unreachable Unity.
func TestClassifyError_WhenTheCommandWasInterrupted_SaysSo(t *testing.T) {
	tests := []struct {
		name string
		err  error
	}{
		{name: "while waiting", err: fmt.Errorf("wait: %w", context.Canceled)},
		{name: "while connecting", err: &unityipc.ConnectionAttemptError{Cause: context.Canceled}},
	}
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			cliErr := ClassifyError(test.err, ErrorContext{ProjectRoot: "/project", Command: "compile"})

			if cliErr.ErrorCode != "INTERRUPTED" || cliErr.Retryable || cliErr.SafeToRetry {
				t.Fatalf("classification mismatch: %#v", cliErr)
			}
			if cliErr.Command != "compile" || cliErr.ProjectRoot != "/project" {
				t.Fatalf("context mismatch: %#v", cliErr)
			}
		})
	}
}
