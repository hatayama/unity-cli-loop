//go:build windows

package dispatcher

import (
	"errors"

	"golang.org/x/sys/windows"
)

// isUnityLockfileHeld always reports the lockfile as free on Windows.
// Why it does not look: the delete fails while a running Editor has the lockfile open, and
// isLockfileDeleteRefusedForOpenHandle turns that into the held-lockfile report at once. Looking first would wait for a
// release that does not come.
func isUnityLockfileHeld(string) (bool, error) {
	return false, nil
}

// isLockfileDeleteRefusedForOpenHandle reports whether a lockfile delete failed because another
// process has the file open without delete sharing, as a running Editor does.
// Why the errno and not the message: the message is localized with the Windows display language.
// Why ERROR_ACCESS_DENIED is not included: it also means missing permissions, which waiting or closing
// an Editor does not fix.
func isLockfileDeleteRefusedForOpenHandle(deleteError error) bool {
	return errors.Is(deleteError, windows.ERROR_SHARING_VIOLATION)
}
