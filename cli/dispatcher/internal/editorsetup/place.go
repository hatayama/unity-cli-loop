package editorsetup

import (
	"cmp"
	"errors"
	"os"
	"path/filepath"
	"regexp"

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

// takePlace reserves target, the folder of the Editor of version, for this process until release is called.
func (s setup) takePlace(version string, target string) (place, error) {
	staging, err := s.folderForDownload(version)
	if err != nil {
		return place{}, err
	}
	place := place{version: version, target: target, staging: staging, packaging: s.packaging}
	if err := os.MkdirAll(place.staging, 0o755); err != nil {
		return place, s.stagingError(place.staging, err)
	}
	lock, err := os.OpenFile(filepath.Join(place.staging, lockFileName), os.O_CREATE|os.O_RDWR, 0o644)
	if err != nil {
		return place, s.stagingError(place.staging, err)
	}
	isMine, err := filelock.TryLock(lock)
	if err != nil || !isMine {
		return place, errors.Join(busyError(version, err), lock.Close())
	}
	place.lock = lock
	if s.packaging.isAtWork(place.packagePath()) {
		return place, errors.Join(installerAtWorkError(version), lock.Close())
	}
	return place, nil
}

// stagingError says who can do something about a folder for downloads that cannot be written to.
func (s setup) stagingError(staging string, cause error) error {
	if filepath.Dir(staging) == filepath.Clean(s.folder) {
		return folderError(staging, cause)
	}
	return cacheError(staging, cause)
}

// checkTarget returns an error when there is something at the place of the Editor that no installation has left there.
func (p place) checkTarget() error {
	if _, err := os.Lstat(p.target); err != nil || p.isTaken() || p.note().Names(p.executable()) {
		return nil
	}
	return targetInUseError(p.version, p.target)
}

// release gives the place back, and leaves nothing beside it but a download that is worth keeping, and the note about
// Editors that are not complete.
func (p place) release() {
	_ = p.dropUnpacked()
	if fileSize(p.packagePath()) == 0 {
		_ = p.clear()
	}
	_ = p.lock.Close()
}

// clear deletes everything that was needed to put the Editor together, and gives the place back. Editors that are not
// complete stay in the note. It returns an error when something large is left.
func (p place) clear() error {
	// Why with patience: on Windows a virus scanner can still look at a package that was just used.
	if err := errors.Join(p.dropUnpacked(), heldfile.RemoveAll(p.packagePath())); err != nil {
		return err
	}
	// Why the other errors do not count: what stays then is small and in nobody's way. The folder itself has to stay while
	// the note is in it, or a file of somebody else.
	_ = os.RemoveAll(p.modulesPath())
	_ = p.note().DropFinished()
	// Why closed first: Windows deletes no file that is open.
	_ = p.lock.Close()
	_ = os.RemoveAll(filepath.Join(p.staging, lockFileName))
	_ = os.Remove(p.staging)
	return nil
}

// leftover returns what clear could not delete. Why not the folder it is in: the note in there has to stay.
func (p place) leftover() string {
	if exists(p.packagePath()) {
		return p.packagePath()
	}
	return p.unpackedPath()
}

// forgetMissing takes the Editor out of the note when its installer has ended without making a folder for it.
func (p place) forgetMissing() error {
	if exists(p.target) {
		return nil
	}
	return p.note().Drop(p.target)
}

// dropUnpacked deletes what was unpacked, which no later attempt can use.
func (p place) dropUnpacked() error {
	return os.RemoveAll(p.unpackedPath())
}

func (p place) unpackedPath() string {
	return filepath.Join(p.staging, unpackedFolderName)
}

// isTaken reports whether the Editor is in its place and complete.
func (p place) isTaken() bool {
	return exists(p.executable()) && !p.note().IsUnfinished(p.executable())
}

func (p place) executable() string {
	return filepath.Join(p.target, p.packaging.executable)
}

func (p place) packagePath() string {
	return filepath.Join(p.staging, p.packaging.fileName)
}

func (p place) note() editorinstall.InstallerNote {
	return editorinstall.NoteIn(p.staging)
}

// modulesPath is where the list of modules waits for an Editor that Unity's installer writes. Why it waits: this process
// can be gone when the installer is done.
func (p place) modulesPath() string {
	return filepath.Join(p.staging, modulesFileName)
}

// addModules gives the Editor the list that Unity Hub needs to add modules to it. An Editor of somebody else keeps what it
// has.
func (p place) addModules() error {
	modules, err := os.ReadFile(p.modulesPath())
	path := filepath.Join(p.target, modulesFileName)
	if err != nil || exists(path) || !p.note().Names(p.executable()) {
		return nil
	}
	return os.WriteFile(path, modules, 0o644)
}

// withLeftDownload adds to err where the download is, if it stays.
func (p place) withLeftDownload(err error) error {
	var failure Error
	if !errors.As(err, &failure) {
		failure = otherError(p.version, err)
	}
	if fileSize(p.packagePath()) > 0 && !failure.isPackageUseless {
		failure.leftDownload = p.packagePath()
		failure.leftDownloadOf = p.version
	}
	return failure
}

func (s setup) checkSpace(place place, wanted release) error {
	download := wanted.downloadBytes - fileSize(place.packagePath())
	downloads, err := s.diskOf(place.staging)
	if err != nil {
		return err
	}
	editors, err := s.diskOf(s.folder)
	if err != nil {
		return err
	}
	if downloads.name == editors.name {
		return editors.checkSpace(wanted.version, s.folder, download+wanted.installedBytes)
	}
	return cmp.Or(
		downloads.checkSpace(wanted.version, place.staging, download),
		editors.checkSpace(wanted.version, s.folder, wanted.installedBytes))
}

// disk is what a folder is stored on.
type disk struct {
	// name tells the disks of one machine apart.
	name string
	// freeBytes is how much this user can still write to it.
	freeBytes int64
}

// checkSpace returns an error unless the disk, which has folder on it, has room for needed bytes.
func (d disk) checkSpace(version string, folder string, needed int64) error {
	if needed += spareBytes; d.freeBytes < needed {
		return spaceError(version, folder, needed, d.freeBytes)
	}
	return nil
}

// existingParent returns folder, or the deepest one above it that exists.
func existingParent(folder string) string {
	for !exists(folder) && filepath.Dir(folder) != folder {
		folder = filepath.Dir(folder)
	}
	return folder
}

func exists(path string) bool {
	_, err := os.Stat(path)
	return err == nil
}
