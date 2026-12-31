// Package heldfile gets file operations done that Windows refuses while another program has the file open.
package heldfile

import "time"

const (
	// patience is longer than what usually holds a file: a virus scanner looks into a new one for a moment, and the helper
	// programs of Unity end a few seconds after Unity.
	patience = 5 * time.Second
	pause    = 50 * time.Millisecond
)

// Retry runs operation, and for a few seconds runs it again as long as it fails because another program seems to have a
// file open. It returns the last result. On other systems than Windows an open file is in nobody's way, so operation
// runs once there.
func Retry(operation func() error) error {
	return retry(operation, isHeld, patience, pause)
}

func retry(operation func() error, isHeld func(error) bool, patience time.Duration, pause time.Duration) error {
	for deadline := time.Now().Add(patience); ; time.Sleep(pause) {
		err := operation()
		if err == nil || !isHeld(err) || time.Now().After(deadline) {
			return err
		}
	}
}
