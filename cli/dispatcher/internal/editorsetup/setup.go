// Package editorsetup installs a Unity Editor that is missing on this machine: it downloads the Editor from Unity and
// puts it where Unity Hub keeps its Editors, so that the Hub and everything that looks there finds it.
//
// The way is the same on macOS and Windows up to the checked package. Then a packaging takes over: on macOS the package
// is unpacked here (unpacking.go), and on Windows it is an installer that does the rest itself (installing.go).
package editorsetup

import (
	"context"
	"errors"
	"fmt"
	"net/http"
	"path/filepath"
	"runtime"
	"slices"
	"strings"
	"time"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
)

const (
	releaseServiceURL = "https://services.api.unity.com/unity/editor/release/v1/releases"
	// silenceLimit is how long a server may send nothing before the connection counts as lost.
	silenceLimit = time.Minute
	// reconnectPause gives a network that has just gone away a moment to come back.
	reconnectPause = 2 * time.Second
	// outputPatience is how long to wait for the output of a program that was ended.
	outputPatience = 5 * time.Second
	// spareBytes stay free on the disk, because a full disk also stops programs that have nothing to do with this.
	spareBytes = 1 << 30
)

// IsSupported reports whether Install works on this operating system.
func IsSupported() bool {
	return runtime.GOOS == "darwin" || runtime.GOOS == "windows"
}

// Installed is an Editor that Install has installed.
type Installed struct {
	Version string
	// Remark is what the user should know about this Editor, a line for each point, and empty when there is nothing to say.
	Remark string
}

// Install installs the Editor of version, or the newest one with long-term support when version is empty. Only the
// Editor itself is installed. On macOS it needs no password as long as the user may write to the folder of Unity Hub's
// Editors, and the Hub can add modules to the Editor afterwards. On Windows the user has to confirm a dialog unless
// this process has administrator rights, and the Hub can add modules only when the user may write to that folder.
//
// What it does takes minutes, and report gets a line about each step, short enough for one line of a terminal. When it
// is interrupted or the network fails, what was downloaded stays, and the next call for that version goes on from
// there; the error says so. An Editor that is not complete is not in its place, or on Windows editorinstall does not
// find it. After an error a complete one is there only when the message says so: then just the cleanup failed, or
// the interruption came too late to stop the installer.
func Install(ctx context.Context, version string, report func(string)) (Installed, error) {
	folder, err := editorinstall.FolderForNewEditors()
	if err != nil {
		return Installed{}, err
	}
	return thisMachine(folder).install(ctx, version, report)
}

// Find returns the executable of the installed Editor of version, as editorinstall.Find does. What installing that Editor
// has left is of no use from then on, and is deleted.
func Find(version string) (string, error) {
	executablePath, err := editorinstall.Find(version)
	if err != nil {
		return "", err
	}
	if folder, err := editorinstall.FolderForNewEditors(); err == nil {
		thisMachine(folder).deleteLeftovers(version, executablePath)
	}
	return executablePath, nil
}

// setup is what an installation needs from the machine and from Unity's servers.
type setup struct {
	// folder is where the Editors are, each in a folder named after its version.
	folder string
	// folderForDownload returns where the files for a version are kept until its Editor is complete.
	folderForDownload func(version string) (string, error)
	packaging         packaging
	architecture      string
	releaseServiceURL string
	client            *http.Client
	silenceLimit      time.Duration
	reconnectPause    time.Duration
	diskOf            func(folder string) (disk, error)
	// checkSigner returns an error unless Unity signed the package: errNotSignedByUnity, errRevoked,
	// errRevocationUnknown, or why nothing is known.
	checkSigner func(ctx context.Context, packagePath string) error
}

// packaging is how Unity delivers the Editors for one operating system.
type packaging struct {
	// platform and packageType are the words of the release service.
	platform    string
	packageType string
	fileName    string
	// executable is where an Editor's folder has its executable.
	executable string
	// put brings the Editor in the checked package to its place, and returns what the user should know about it.
	put func(ctx context.Context, place place, wanted release, report func(string)) (string, error)
	// isAtWork reports whether an installer that an earlier command started from the package is still running.
	isAtWork func(packagePath string) bool
}

func thisMachine(folder string) setup {
	architecture := "ARM64"
	if runtime.GOARCH == "amd64" {
		architecture = "X86_64"
	}
	packaging, checkSigner := (&unpacking{unpack: unpackPackage}).packaging(), checkMacSigner
	if runtime.GOOS == "windows" {
		packaging, checkSigner = (&installing{run: runInstaller, isAtWork: isRunning}).packaging(), checkWindowsSigner
	}
	return setup{
		folder:            folder,
		folderForDownload: editorinstall.FolderForDownload,
		packaging:         packaging,
		architecture:      architecture,
		releaseServiceURL: releaseServiceURL,
		client:            &http.Client{},
		silenceLimit:      silenceLimit,
		reconnectPause:    reconnectPause,
		diskOf:            diskOf,
		checkSigner:       checkSigner,
	}
}

func (s setup) install(ctx context.Context, version string, report func(string)) (Installed, error) {
	report("Asking Unity for the Editor...")
	wanted, err := s.findRelease(ctx, version)
	if err != nil {
		return Installed{}, err
	}
	place, err := s.takePlace(wanted.version, filepath.Join(s.folder, wanted.version))
	if err != nil {
		return Installed{}, err
	}
	defer place.release()
	if err := place.checkTarget(); err != nil {
		return Installed{}, err
	}
	// Another program can have installed it while this one was asking.
	remarks := []string{}
	if !place.isTaken() {
		remark, err := s.fill(ctx, place, wanted, report)
		if err != nil {
			if ctx.Err() != nil && !isInterruption(err) {
				err = interruptedError(wanted.version, ctx.Err())
			}
			return Installed{}, place.withLeftDownload(errors.Join(err, place.dropUnpacked()))
		}
		remarks = append(remarks, remark)
	}
	// Why a failure is no error: the folder of the Editor usually belongs to the administrator, and the Editor works
	// without the list.
	if err := place.addModules(); err != nil {
		remarks = append(remarks, fmt.Sprintf("Unity Hub cannot add modules to this Editor, because its list of them could not be written: %v", err))
	}
	if err := place.clear(); err != nil {
		return Installed{}, leftoverError(wanted.version, place.leftover(), err, joinLines(remarks))
	}
	for _, folder := range place.note().Unfinished() {
		remarks = append(remarks, folder+" holds an Editor of this version whose installation was not finished. Delete it to free several GB.")
	}
	return Installed{Version: wanted.version, Remark: joinLines(remarks)}, nil
}

func joinLines(lines []string) string {
	return strings.Join(slices.DeleteFunc(lines, func(line string) bool { return line == "" }), "\n")
}

// fill downloads the release, and moves its files to their place once all of them are there. It returns what
// packaging.put returns.
func (s setup) fill(ctx context.Context, place place, wanted release, report func(string)) (string, error) {
	// Why first: an attempt that was killed can have left files, and they take the space that is looked for next.
	if err := place.dropUnpacked(); err != nil {
		return "", err
	}
	if err := s.checkSpace(place, wanted); err != nil {
		return "", err
	}
	if err := s.download(ctx, wanted, place.packagePath(), report); err != nil {
		return "", err
	}
	report("Checking the download...")
	// Why it stays open: what is started with administrator rights has to be the file that was checked, and on Windows
	// nobody can change or replace a file that is opened this way.
	file, err := openUnchangeable(place.packagePath())
	if err != nil {
		return "", err
	}
	defer func() { _ = file.Close() }()
	if err := s.checkPackage(ctx, wanted, place.packagePath()); err != nil {
		_ = file.Close()
		return "", deleteUseless(place.packagePath(), err)
	}
	return s.packaging.put(ctx, place, wanted, report)
}

// deleteLeftovers ends an installation of version that was interrupted, now that there is a complete Editor of it with
// this executable, and deletes what it has left. It does nothing while an installer is at work, and says nothing about
// files it cannot delete: the next call tries again.
func (s setup) deleteLeftovers(version string, executable string) {
	folder, err := s.folderForDownload(version)
	if err != nil || !folderNamePattern.MatchString(version) || !exists(folder) {
		return
	}
	place, err := s.takePlace(version, strings.TrimSuffix(executable, string(filepath.Separator)+s.packaging.executable))
	if err != nil {
		return
	}
	defer func() { _ = place.lock.Close() }()
	_ = place.addModules()
	_ = place.clear()
}
