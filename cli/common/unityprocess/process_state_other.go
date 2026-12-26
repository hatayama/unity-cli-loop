//go:build !darwin && !linux

package unityprocess

// IsZombieProcess always reports false here: on Windows a process that has exited leaves no entry behind for its parent
// to collect.
func IsZombieProcess(int) bool {
	return false
}
