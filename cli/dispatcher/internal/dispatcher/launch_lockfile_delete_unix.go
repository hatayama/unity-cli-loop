//go:build !windows

package dispatcher

import "github.com/hatayama/unity-cli-loop/common/unityprocess"

// isUnityLockfileHeld reports whether a process holds the lockfile.
// Why it is asked before the delete: a file another process has open can still be unlinked here.
func isUnityLockfileHeld(lockfilePath string) (bool, error) {
	return unityprocess.IsLockfileHeld(lockfilePath)
}

// isLockfileDeleteRefusedForOpenHandle always reports false outside Windows, where isUnityLockfileHeld is what finds a
// running Editor.
func isLockfileDeleteRefusedForOpenHandle(error) bool {
	return false
}
