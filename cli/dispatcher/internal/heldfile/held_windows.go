//go:build windows

package heldfile

import (
	"errors"

	"golang.org/x/sys/windows"
)

// isHeld reports whether err can come from a file that another program has open. Why ERROR_ACCESS_DENIED counts: that is
// the answer to renaming a folder with such a file in it. It also stands for missing permissions, and then the only harm
// is that the failure is reported a few seconds later.
func isHeld(err error) bool {
	return errors.Is(err, windows.ERROR_SHARING_VIOLATION) || errors.Is(err, windows.ERROR_ACCESS_DENIED)
}
