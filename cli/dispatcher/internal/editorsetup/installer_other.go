//go:build !windows

package editorsetup

import (
	"context"
	"errors"
	"os"
)

// runInstaller is needed only where the package is an installer: see thisMachine.
func runInstaller(context.Context, string, string, bool) error {
	return errors.ErrUnsupported
}

func isRunning(string) bool {
	return false
}

// openUnchangeable opens the file at path. Other systems than Windows have no way to keep others from changing it.
func openUnchangeable(path string) (*os.File, error) {
	return os.Open(path)
}
