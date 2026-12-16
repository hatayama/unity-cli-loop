package projectrunner

import (
	"context"
	"os"
	"os/signal"
	"syscall"
	"time"
)

// repeatedInterruptWindow is far longer than the dispatcher needs to pass an interrupt on, and short enough that a
// second Ctrl+C by the user still counts.
const repeatedInterruptWindow = time.Second

// NotifyInterrupt returns a context that ends when the runner is asked to stop, so that a command can clean up.
// Asking once more ends the process at once, except within a second of the first time: Ctrl+C in a terminal reaches the
// runner twice, from the terminal and from the dispatcher, and would otherwise kill it while it cleans up.
func NotifyInterrupt(parent context.Context) (context.Context, context.CancelFunc) {
	return notifyInterrupt(parent, repeatedInterruptWindow)
}

func notifyInterrupt(parent context.Context, repeatWindow time.Duration) (context.Context, context.CancelFunc) {
	ctx, stop := signal.NotifyContext(parent, os.Interrupt, syscall.SIGTERM)
	context.AfterFunc(ctx, func() { time.AfterFunc(repeatWindow, stop) })
	return ctx, stop
}
