package editorsetup

import (
	"context"
	"errors"
	"io/fs"
	"os"
	"path"
	"path/filepath"
	"regexp"
	"strings"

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
	_ = p.dropUnpacked()
	if fileSize(p.packagePath()) == 0 {
		_ = p.clear()
	}
	_ = p.lock.Close()
}

// clear deletes everything that was needed to put the Editor together, and gives the place back.
func (p place) clear() error {
	if err := errors.Join(p.dropUnpacked(), os.RemoveAll(p.packagePath())); err != nil {
		return err
	}
	// Why closed first: Windows deletes no file that is open.
	_ = p.lock.Close()
	if err := os.RemoveAll(filepath.Join(p.staging, lockFileName)); err != nil {
		return err
	}
	// Why the error does not count: the folder stays when somebody else has put a file into it.
	_ = os.Remove(p.staging)
	return nil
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
	if fileSize(p.packagePath()) > 0 && !failure.isPackageUseless {
		failure.leftDownloadIn = p.staging
		failure.leftDownloadOf = p.version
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
	unpacked := filepath.Join(place.staging, unpackedFolderName)
	if err := s.unpack(ctx, place.packagePath(), unpacked); err != nil {
		return "", err
	}
	// Why not with the whole path: the user's folders can have characters that mean something in a pattern.
	editors, err := fs.Glob(os.DirFS(unpacked), path.Join("*", "Payload", "*", filepath.ToSlash(executableInEditor)))
	if err != nil {
		return "", err
	}
	if len(editors) != 1 {
		return "", noEditorInPackageError(place.version)
	}
	folder := strings.TrimSuffix(editors[0], filepath.ToSlash(executableInEditor))
	return filepath.Join(unpacked, filepath.FromSlash(folder)), nil
}

func exists(path string) bool {
	_, err := os.Stat(path)
	return err == nil
}
