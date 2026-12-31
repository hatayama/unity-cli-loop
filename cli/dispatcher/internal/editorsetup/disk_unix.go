//go:build unix

package editorsetup

import "golang.org/x/sys/unix"

// diskOf returns the disk of folder. Why without a name: a download is always beside the Editors on these systems.
func diskOf(folder string) (disk, error) {
	var found unix.Statfs_t
	if err := unix.Statfs(folder, &found); err != nil {
		return disk{}, err
	}
	return disk{freeBytes: int64(found.Bavail) * int64(found.Bsize)}, nil //nolint:gosec,unconvert // The types differ between systems, and no disk is that large.
}
