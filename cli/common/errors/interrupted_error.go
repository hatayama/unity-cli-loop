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

// InterruptedWhileWaitingError reports a command that the user stopped while it waited for the running
// one. Unity had refused it every time, so it never ran.
func InterruptedWhileWaitingError(errorContext ErrorContext) CLIError {
	interrupted := interruptedError(errorContext)
	interrupted.Message = "The command was interrupted while it waited for another command to finish. It did not run."
	interrupted.NextActions = []string{"Run the command again when you need it; it changed nothing in Unity."}
	return interrupted
}

// InterruptedAfterEarlierWorkError reports a command that the user stopped while a later request of it
// waited for the running command. done says what had run before, and nextAction what to do about it.
func InterruptedAfterEarlierWorkError(errorContext ErrorContext, done string, nextAction string) CLIError {
	interrupted := interruptedError(errorContext)
	interrupted.Message = "The command was interrupted while it waited for another command to finish. " + done
	interrupted.NextActions = []string{nextAction}
	return interrupted
}
