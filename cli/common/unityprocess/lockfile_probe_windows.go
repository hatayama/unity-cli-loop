//go:build windows

package unityprocess

import (
	"errors"
	"os"

	"golang.org/x/sys/windows"
)

// IsLockfileHeld reports whether a process holds a project's lockfile, which a running Editor does for as long as it has
// the project open. A lockfile that is not there is an error os.IsNotExist recognizes.
// Why it asks for delete access: a running Editor keeps its lockfile open without delete sharing, also one started as
// administrator, whose command line a standard user cannot read. Opening for delete is refused then, and deletes nothing
// otherwise.
func IsLockfileHeld(lockfilePath string) (bool, error) {
	path, err := windows.UTF16PtrFromString(lockfilePath)
	if err != nil {
		return false, &os.PathError{Op: "open", Path: lockfilePath, Err: err}
	}
	const shareEverything = windows.FILE_SHARE_READ | windows.FILE_SHARE_WRITE | windows.FILE_SHARE_DELETE
	handle, err := windows.CreateFile(path, windows.DELETE, shareEverything, nil, windows.OPEN_EXISTING, windows.FILE_ATTRIBUTE_NORMAL, 0)
	if errors.Is(err, windows.ERROR_SHARING_VIOLATION) {
		return true, nil
	}
	if err != nil {
		return false, &os.PathError{Op: "open", Path: lockfilePath, Err: err}
	}
	return false, windows.CloseHandle(handle)
}
