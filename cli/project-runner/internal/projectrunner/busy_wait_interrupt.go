package projectrunner

import (
	"context"
	"errors"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
)

// earlierWork is what a command already did in Unity before the request that waits for the running
// command. Without it, a wait that ends early is reported as a command that changed nothing.
type earlierWork struct {
	// done says what ran and what did not.
	done string
	// nextAction is the step that finishes or undoes the work.
	nextAction string
	// repeatable is whether running the whole command again does no harm.
	repeatable bool
}

type earlierWorkKey struct{}

// withEarlierWork makes the requests sent under ctx report work when their wait ends before they ran.
// It also tells the command that started this one that this one can no longer be called off.
func withEarlierWork(ctx context.Context, work earlierWork) context.Context {
	busyWaitSignalFrom(ctx).markTaken()
	return context.WithValue(ctx, earlierWorkKey{}, work)
}

func earlierWorkFrom(ctx context.Context) *earlierWork {
	work, ok := ctx.Value(earlierWorkKey{}).(earlierWork)
	if !ok {
		return nil
	}
	return &work
}

// interruptedWaitError is the interrupt of a request that Unity had not taken yet.
type interruptedWaitError struct {
	cause   error
	earlier *earlierWork
}

func (err interruptedWaitError) Error() string {
	return err.cause.Error()
}

func (err interruptedWaitError) Unwrap() error {
	return err.cause
}

func (err interruptedWaitError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	if err.earlier != nil {
		return clierrors.InterruptedAfterEarlierWorkError(context, err.earlier.done, err.earlier.nextAction)
	}
	return clierrors.InterruptedWhileWaitingError(context)
}

// endedBeforeItRan makes the interrupt of a waiting request say that the request never ran. A deadline of
// the caller stays as it is, because the caller words that failure itself.
func endedBeforeItRan(ctx context.Context) error {
	contextErr := ctx.Err()
	if errors.Is(contextErr, context.Canceled) {
		return interruptedWaitError{cause: contextErr, earlier: earlierWorkFrom(ctx)}
	}
	return contextErr
}
