//go:build !windows

package unitydialog

import (
	"context"
	"errors"
)

// pressWin32CloseButton exists so the package builds on every operating system; the inspector
// calls it only on Windows, where the real one sends the close through Win32.
func pressWin32CloseButton(context.Context, win32CloseTargetResult) error {
	return errors.New("a window's close button can be pressed only on Windows")
}
