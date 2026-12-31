//go:build windows

package editorsetup

import "errors"

// freeBytes is not needed here yet: see IsSupported.
func freeBytes(string) (int64, error) {
	return 0, errors.ErrUnsupported
}
