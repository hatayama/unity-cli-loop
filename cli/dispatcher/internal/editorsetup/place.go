package editorsetup

import (
	"cmp"
	"errors"
	"os"
	"path/filepath"
	"regexp"
	"strings"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/filelock"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/heldfile"
)

const (
	lockFileName       = "lock"
	unpackedFolderName = "unpacked"
)

// folderNamePattern matches a whole Unity version, which is safe as the name of a folder.
var folderNamePattern = regexp.MustCompile(`^\d+\.\d+\.\d+[a-z]\d+(?:[a-z]\d+)?$`)

// place is where an Editor goes, and the folder for everything that is needed until it is there. On macOS that folder is
// beside the Editors: only on the same disk can the finished Editor be moved at once, so that nobody ever finds half of one.
type place struct {
	version   string
	target    string
	staging   string
	packaging packaging
	lock      *os.File
}

// takePlace reserves the place of version for this process until release is called.
func (s setup) takePlace(version string) (place, error) {
	staging, err := s.folderForDownload(version)
	if err != nil {
		return place{}, err
	}
	place := place{version: version, target: filepath.Join(s.folder, version), staging: staging, packaging: s.packaging}
	if err := os.MkdirAll(place.staging, 0o755); err != nil {
		return place, folderError(place.staging, err)
	}
	lock, err := os.OpenFile(filepath.Join(place.staging, lockFileName), os.O_CREATE|os.O_RDWR, 0o644)
	if err != nil {
		return place, folderError(place.staging, err)
	}
	isMine, err := filelock.TryLock(lock)
	if err != nil || !isMine {
		return place, errors.Join(busyError(version, err), lock.Close())
	}
	place.lock = lock
	if exists(place.note()) && s.packaging.isAtWork(place.packagePath()) {
		place.release()
		return place, installerAtWorkError(version)
	}
	if _, err := os.Lstat(place.target); err == nil && !place.isTaken() && !exists(place.note()) {
		place.release()
		return place, targetInUseError(version, place.target)
	}
	return place, nil
}

// release gives the place back, and leaves nothing beside it but a download that is worth keeping, and the note about an
// Editor that is not complete.
func (p place) release() {
	_ = p.dropUnpacked()
	if fileSize(p.packagePath()) == 0 && !exists(p.note()) {
		_ = p.clear()
	}
	_ = p.lock.Close()
}

// clear deletes everything that was needed to put the Editor together, and gives the place back.
func (p place) clear() error {
	// Why with patience: on Windows a virus scanner can still look at a package that was just used.
	if err := errors.Join(p.dropUnpacked(), heldfile.RemoveAll(p.packagePath())); err != nil {
		return err
	}
	if err := p.dropNote(); err != nil {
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

// isTaken reports whether the Editor is in its place and complete.
func (p place) isTaken() bool {
	return editorinstall.IsComplete(filepath.Join(p.target, p.packaging.executable), p.note(), exists)
}

func (p place) packagePath() string {
	return filepath.Join(p.staging, p.packaging.fileName)
}

// note is the file that is there from the start of an installer until its Editor is complete.
func (p place) note() string {
	return filepath.Join(p.staging, editorinstall.InstallerNoteName)
}

func (p place) dropNote() error {
	return os.RemoveAll(p.note())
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
	download := wanted.downloadBytes - fileSize(place.packagePath())
	if strings.EqualFold(filepath.VolumeName(place.staging), filepath.VolumeName(s.folder)) {
		return s.checkDisk(wanted.version, s.folder, download+wanted.installedBytes)
	}
	return cmp.Or(
		s.checkDisk(wanted.version, place.staging, download),
		s.checkDisk(wanted.version, s.folder, wanted.installedBytes))
}

// checkDisk returns an error unless the disk of folder has room for needed bytes.
func (s setup) checkDisk(version string, folder string, needed int64) error {
	needed += spareBytes
	free, err := s.freeBytes(folder)
	if err != nil {
		return err
	}
	if free < needed {
		return spaceError(version, folder, needed, free)
	}
	return nil
}

func exists(path string) bool {
	_, err := os.Stat(path)
	return err == nil
}
