//go:build windows

package editorsetup

import (
	"path/filepath"

	"golang.org/x/sys/windows"
)

// freeBytes returns how much this user can still write to the disk of folder.
func freeBytes(folder string) (int64, error) {
	// Why not the folder itself: it need not exist yet.
	disk, err := windows.UTF16PtrFromString(filepath.VolumeName(folder) + `\`)
	if err != nil {
		return 0, err
	}
	var free uint64
	if err := windows.GetDiskFreeSpaceEx(disk, &free, nil, nil); err != nil {
		return 0, err
	}
	return int64(free), nil //nolint:gosec // No disk is that large.
}
