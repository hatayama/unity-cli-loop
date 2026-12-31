//go:build !windows

package heldfile

func isHeld(error) bool {
	return false
}
