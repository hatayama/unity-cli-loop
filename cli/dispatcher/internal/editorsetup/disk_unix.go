//go:build unix

package editorsetup

import "golang.org/x/sys/unix"

// freeBytes returns how much this user can still write to the disk of folder.
func freeBytes(folder string) (int64, error) {
	var disk unix.Statfs_t
	if err := unix.Statfs(folder, &disk); err != nil {
		return 0, err
	}
	return int64(disk.Bavail) * int64(disk.Bsize), nil //nolint:gosec,unconvert // The types differ between systems, and no disk is that large.
}
