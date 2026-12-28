//go:build !windows

package dispatcher

// isLockfileDeleteRefusedForOpenHandle always reports false outside Windows: a file another process
// has open can still be unlinked here, so the lock probe before the delete is what finds a running Editor.
func isLockfileDeleteRefusedForOpenHandle(error) bool {
	return false
}
