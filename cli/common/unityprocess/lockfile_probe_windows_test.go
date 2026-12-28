//go:build windows

package unityprocess

import (
	"os"
	"path/filepath"
	"testing"

	"golang.org/x/sys/windows"
)

// holdLockfile creates the lockfile and keeps it open without delete sharing until the test ends, as a running Editor
// does.
func holdLockfile(t *testing.T, lockfilePath string) {
	t.Helper()
	path, err := windows.UTF16PtrFromString(lockfilePath)
	if err != nil {
		t.Fatalf("invalid lockfile path: %v", err)
	}
	handle, err := windows.CreateFile(path, windows.GENERIC_READ|windows.GENERIC_WRITE,
		windows.FILE_SHARE_READ|windows.FILE_SHARE_WRITE, nil, windows.OPEN_ALWAYS, windows.FILE_ATTRIBUTE_NORMAL, 0)
	if err != nil {
		t.Fatalf("failed to hold the lockfile: %v", err)
	}
	t.Cleanup(func() { _ = windows.CloseHandle(handle) })
}

// Verifies the probe reports a lockfile another handle keeps open without delete sharing as held, and one nobody has open
// as free, and that it leaves the file in place.
func TestIsLockfileHeldOnWindows(t *testing.T) {
	heldPath := filepath.Join(t.TempDir(), LockfileName)
	holdLockfile(t, heldPath)
	if held, err := IsLockfileHeld(heldPath); err != nil || !held {
		t.Fatalf("held lockfile: %v, %v; want held", held, err)
	}

	freePath := filepath.Join(t.TempDir(), LockfileName)
	if err := os.WriteFile(freePath, []byte{}, 0o644); err != nil {
		t.Fatalf("failed to create the lockfile: %v", err)
	}
	if held, err := IsLockfileHeld(freePath); err != nil || held {
		t.Fatalf("free lockfile: %v, %v; want free", held, err)
	}
	if _, err := os.Stat(freePath); err != nil {
		t.Fatalf("the probe must leave the lockfile in place: %v", err)
	}
}

// Verifies a missing lockfile is an error callers recognize as "not there".
func TestIsLockfileHeldReportsAMissingLockfileOnWindows(t *testing.T) {
	if _, err := IsLockfileHeld(filepath.Join(t.TempDir(), LockfileName)); !os.IsNotExist(err) {
		t.Fatalf("err = %v, want one os.IsNotExist recognizes", err)
	}
}
