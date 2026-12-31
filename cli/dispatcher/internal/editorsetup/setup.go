// Package editorsetup installs a Unity Editor that is missing on this machine: it downloads the Editor from Unity and
// puts it where Unity Hub keeps its Editors, so that the Hub and everything that looks there finds it.
package editorsetup

import (
	"context"
	"errors"
	"fmt"
	"net/http"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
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
	return runtime.GOOS == "darwin"
}

// Install installs the Editor of version, or the newest one with long-term support when version is empty, and returns
// the version it installed. Only the Editor itself is installed; Unity Hub can add modules to it afterwards. It needs no
// password as long as the user may write to the folder of Unity Hub's Editors.
//
// What it does takes minutes, and report gets a line about each step. When it is interrupted or the network fails, what
// was downloaded stays, and the next call for that version goes on from there; the error says so. An Editor is in its
// place only when it is complete.
func Install(ctx context.Context, version string, report func(string)) (string, error) {
	folder, err := editorinstall.FolderForNewEditors()
	if err != nil {
		return "", err
	}
	return thisMachine(folder).install(ctx, version, report)
}

// setup is what an installation needs from the machine and from Unity's servers.
type setup struct {
	// folder is where the Editors are, each in a folder named after its version.
	folder            string
	architecture      string
	releaseServiceURL string
	client            *http.Client
	silenceLimit      time.Duration
	reconnectPause    time.Duration
	freeBytes         func(folder string) (int64, error)
	// checkSigner returns an error unless Unity signed the package: errNotSignedByUnity, or why that is not known.
	checkSigner func(ctx context.Context, packagePath string) error
	// unpack writes the files of the package into a folder that does not exist yet.
	unpack func(ctx context.Context, packagePath string, folder string) error
}

func thisMachine(folder string) setup {
	architecture := "ARM64"
	if runtime.GOARCH == "amd64" {
		architecture = "X86_64"
	}
	return setup{
		folder:            folder,
		architecture:      architecture,
		releaseServiceURL: releaseServiceURL,
		client:            &http.Client{},
		silenceLimit:      silenceLimit,
		reconnectPause:    reconnectPause,
		freeBytes:         freeBytes,
		checkSigner:       checkSigner,
		unpack:            unpackPackage,
	}
}

func (s setup) install(ctx context.Context, version string, report func(string)) (string, error) {
	report("Asking Unity for the Editor...")
	wanted, err := s.findRelease(ctx, version)
	if err != nil {
		return "", err
	}
	place, err := s.takePlace(wanted.version)
	if err != nil {
		return "", err
	}
	defer place.release()
	if place.isTaken() {
		// Another uloop has installed it while this one was asking.
		return wanted.version, nil
	}
	if err := s.fill(ctx, place, wanted, report); err != nil {
		if ctx.Err() != nil {
			err = interruptedError(wanted.version, ctx.Err())
		}
		return "", place.withLeftDownload(errors.Join(err, place.dropUnpacked()))
	}
	if err := place.clear(); err != nil {
		// Why no error: the Editor is installed, and only the user can do something about the rest.
		report(fmt.Sprintf("%s is not needed any more, but could not be deleted: %v", place.staging, err))
	}
	return wanted.version, nil
}

// fill downloads the release, and moves its files to their place once all of them are there.
func (s setup) fill(ctx context.Context, place place, wanted release, report func(string)) error {
	// Why first: an attempt that was killed can have left files, and they take the space that is looked for next.
	if err := place.dropUnpacked(); err != nil {
		return err
	}
	if err := s.checkSpace(place, wanted); err != nil {
		return err
	}
	if err := s.download(ctx, wanted, place.packagePath(), report); err != nil {
		return err
	}
	report("Checking the download...")
	if err := s.checkPackage(ctx, wanted, place.packagePath()); err != nil {
		return err
	}
	report("Unpacking Unity " + wanted.version + "...")
	editor, err := s.unpackEditor(ctx, place)
	if err != nil {
		return err
	}
	if err := os.WriteFile(filepath.Join(editor, modulesFileName), wanted.modules, 0o644); err != nil {
		return err
	}
	return os.Rename(editor, place.target)
}

// checkSigner asks macOS who signed the package.
func checkSigner(ctx context.Context, packagePath string) error {
	output, err := runPkgutil(ctx, "--check-signature", packagePath)
	return signerError(output, err)
}

func unpackPackage(ctx context.Context, packagePath string, folder string) error {
	output, err := runPkgutil(ctx, "--expand-full", packagePath, folder)
	return commandError(output, err)
}

// runPkgutil runs the program macOS has for installer packages, and returns what it wrote.
func runPkgutil(ctx context.Context, args ...string) (string, error) {
	command := exec.CommandContext(ctx, "/usr/sbin/pkgutil", args...)
	// Why: a program that pkgutil has started could keep the output open after pkgutil was ended.
	command.WaitDelay = outputPatience
	output, err := command.CombinedOutput()
	return string(output), err
}
