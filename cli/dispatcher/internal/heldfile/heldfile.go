// Package heldfile gets file operations done that Windows refuses while another program has the file open.
package heldfile

import (
	"os"
	"time"
)

const (
	// patience is longer than what usually holds a file: a virus scanner looks into a new one for a moment, and the helper
	// programs of Unity end a few seconds after Unity.
	patience = 5 * time.Second
	pause    = 50 * time.Millisecond
)

// Rename is os.Rename, but when another program seems to have a file in from or to open, it tries again for a few seconds
// before it gives up. On other systems than Windows an open file is in nobody's way, so it tries once there.
func Rename(from string, to string) error {
	return retry(func() error { return os.Rename(from, to) }, isHeld, patience, pause)
}

// RemoveAll is os.RemoveAll with the same patience as Rename.
func RemoveAll(path string) error {
	return retry(func() error { return os.RemoveAll(path) }, isHeld, patience, pause)
}

func retry(operation func() error, isHeld func(error) bool, patience time.Duration, pause time.Duration) error {
	for deadline := time.Now().Add(patience); ; time.Sleep(pause) {
		err := operation()
		if err == nil || !isHeld(err) || time.Now().After(deadline) {
			return err
		}
	}
}
