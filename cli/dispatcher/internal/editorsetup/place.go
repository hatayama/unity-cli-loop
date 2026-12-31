package editorsetup

import (
	"context"
	"errors"
	"io/fs"
	"os"
	"path/filepath"
	"regexp"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/filelock"
)

const (
	stagingFolderPrefix = ".uloop-install-"
	lockFileName        = "lock"
	packageFileName     = "Unity.pkg"
	unpackedFolderName  = "unpacked"
)

// executableInEditor is where an Editor's folder has its executable.
var executableInEditor = filepath.Join("Unity.app", "Contents", "MacOS", "Unity")

// folderNamePattern matches a whole Unity version, which is safe as the name of a folder.
var folderNamePattern = regexp.MustCompile(`^\d+\.\d+\.\d+[a-z]\d+(?:[a-z]\d+)?$`)

// place is where an Editor goes, and the folder beside it in which it is put together. Why beside it: only on the same
// disk can the finished Editor be moved at once, so that nobody ever finds half of one.
type place struct {
	version string
	target  string
	staging string
	lock    *os.File
}

// takePlace reserves the place of version for this process until release is called.
func (s setup) takePlace(version string) (place, error) {
	place := place{
		version: version,
		target:  filepath.Join(s.folder, version),
		staging: filepath.Join(s.folder, stagingFolderPrefix+version),
	}
	if err := os.MkdirAll(place.staging, 0o755); err != nil {
		return place, folderError(s.folder, err)
	}
	lock, err := os.OpenFile(filepath.Join(place.staging, lockFileName), os.O_CREATE|os.O_RDWR, 0o644)
	if err != nil {
		return place, folderError(s.folder, err)
	}
	isMine, err := filelock.TryLock(lock)
	if err != nil || !isMine {
		return place, errors.Join(busyError(version, err), lock.Close())
	}
	place.lock = lock
	if _, err := os.Lstat(place.target); err == nil && !place.isTaken() {
		place.release()
		return place, targetInUseError(version, place.target)
	}
	return place, nil
}

// release gives the place back, and leaves nothing beside it but a download that is worth keeping.
func (p place) release() {
	if !exists(p.packagePath()) {
		_ = os.RemoveAll(p.staging)
	}
	_ = p.lock.Close()
}

// clear deletes everything that was needed to put the Editor together.
func (p place) clear() error {
	return os.RemoveAll(p.staging)
}

// dropUnpacked deletes what was unpacked, which no later attempt can use.
func (p place) dropUnpacked() error {
	return os.RemoveAll(filepath.Join(p.staging, unpackedFolderName))
}

// isTaken reports whether the Editor is in its place.
func (p place) isTaken() bool {
	return exists(filepath.Join(p.target, executableInEditor))
}

func (p place) packagePath() string {
	return filepath.Join(p.staging, packageFileName)
}

// withLeftDownload adds to err where the download is, if it stays.
func (p place) withLeftDownload(err error) error {
	var failure Error
	if !errors.As(err, &failure) {
		failure = otherError(p.version, err)
	}
	if exists(p.packagePath()) {
		failure.leftDownloadIn = p.staging
	}
	return failure
}

func (s setup) checkSpace(place place, wanted release) error {
	free, err := s.freeBytes(place.staging)
	if err != nil {
		return err
	}
	needed := wanted.downloadBytes - fileSize(place.packagePath()) + wanted.installedBytes + spareBytes
	if free < needed {
		return spaceError(wanted.version, s.folder, needed, free)
	}
	return nil
}

// unpackEditor unpacks the package and returns the folder that has the Editor in it.
func (s setup) unpackEditor(ctx context.Context, place place) (string, error) {
	// An attempt that was killed can have left some.
	if err := place.dropUnpacked(); err != nil {
		return "", err
	}
	unpacked := filepath.Join(place.staging, unpackedFolderName)
	if err := s.unpack(ctx, place.packagePath(), unpacked); err != nil {
		return "", err
	}
	editors, err := filepath.Glob(filepath.Join(unpacked, "*", "Payload", "*", executableInEditor))
	if err != nil {
		return "", err
	}
	if len(editors) != 1 {
		return "", noEditorInPackageError(place.version)
	}
	folder := editors[0]
	for range 4 {
		folder = filepath.Dir(folder)
	}
	return folder, nil
}

func exists(path string) bool {
	_, err := os.Stat(path)
	return !errors.Is(err, fs.ErrNotExist)
}
