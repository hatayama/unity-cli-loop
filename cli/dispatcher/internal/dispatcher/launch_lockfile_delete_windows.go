//go:build windows

package dispatcher

import (
	"errors"

	"golang.org/x/sys/windows"
)

// isLockfileDeleteRefusedForOpenHandle reports whether a lockfile delete failed because another
// process has the file open without delete sharing, as a running Editor does. The lock probe before the delete finds that
// too; this covers an Editor that opened the lockfile in between.
// Why the errno and not the message: the message is localized with the Windows display language.
// Why ERROR_ACCESS_DENIED is not included: it also means missing permissions, which waiting or closing
// an Editor does not fix.
func isLockfileDeleteRefusedForOpenHandle(deleteError error) bool {
	return errors.Is(deleteError, windows.ERROR_SHARING_VIOLATION)
}
