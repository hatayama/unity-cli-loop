//go:build windows

package editorsetup

import (
	"strings"

	"golang.org/x/sys/windows"
)

// diskOf returns the disk of folder, which need not exist yet. Why not by its letter: a disk can also be mounted in a
// folder of another one.
func diskOf(folder string) (disk, error) {
	path, err := windows.UTF16PtrFromString(existingParent(folder))
	if err != nil {
		return disk{}, err
	}
	name := make([]uint16, windows.MAX_LONG_PATH)
	if err := windows.GetVolumePathName(path, &name[0], uint32(len(name))); err != nil {
		return disk{}, err
	}
	var free uint64
	if err := windows.GetDiskFreeSpaceEx(path, &free, nil, nil); err != nil {
		return disk{}, err
	}
	return disk{name: strings.ToLower(windows.UTF16ToString(name)), freeBytes: int64(free)}, nil //nolint:gosec // No disk is that large.
}
