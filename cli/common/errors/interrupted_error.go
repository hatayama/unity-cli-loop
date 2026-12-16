package clierrors

import (
	"context"
	"errors"
)

// isInterrupted tells whether a command failed because the user stopped it: the context of a command ends only through
// Ctrl+C or a request to terminate.
func isInterrupted(err error) bool {
	return errors.Is(err, context.Canceled)
}

// interruptedError reports a command that the user stopped before it finished.
// Why not retryable: stopping it was a decision, so running it again is a new one.
func interruptedError(errorContext ErrorContext) CLIError {
	return CLIError{
		ErrorCode:   errorCodeInterrupted,
		Phase:       ErrorPhaseExecution,
		Message:     "The command was interrupted before it finished.",
		Retryable:   false,
		SafeToRetry: false,
		ProjectRoot: errorContext.ProjectRoot,
		Command:     errorContext.Command,
		NextActions: []string{
			"Run `uloop status` before the next command; Unity may still be working on this one.",
		},
	}
}
