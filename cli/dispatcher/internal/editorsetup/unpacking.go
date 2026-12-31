package editorsetup

import (
	"context"
	"io/fs"
	"os"
	"os/exec"
	"path"
	"path/filepath"
	"strings"
)

// macExecutable is where an Editor's folder has its executable on macOS.
var macExecutable = filepath.Join("Unity.app", "Contents", "MacOS", "Unity")

// unpacking puts an Editor in its place on macOS. Why not with the installer of macOS: that one needs an administrator,
// and writes to a fixed folder.
type unpacking struct {
	// unpack writes the files of a package into a folder that does not exist yet.
	unpack func(ctx context.Context, packagePath string, folder string) error
}

func (u *unpacking) packaging() packaging {
	return packaging{
		platform: "MAC_OS", packageType: "PKG", fileName: "Unity.pkg", executable: macExecutable,
		put:      u.put,
		isAtWork: func(string) bool { return false },
	}
}

// put unpacks the package beside its place, and moves the Editor there once all of its files are there.
func (u *unpacking) put(ctx context.Context, place place, wanted release, report func(string)) (string, error) {
	report("Unpacking Unity " + wanted.version + "...")
	editor, err := u.unpackEditor(ctx, place)
	if err != nil {
		return "", err
	}
	if err := os.WriteFile(filepath.Join(editor, modulesFileName), wanted.modules, 0o644); err != nil {
		return "", err
	}
	return "", os.Rename(editor, place.target)
}

// unpackEditor unpacks the package and returns the folder that has the Editor in it.
func (u *unpacking) unpackEditor(ctx context.Context, place place) (string, error) {
	unpacked := filepath.Join(place.staging, unpackedFolderName)
	if err := u.unpack(ctx, place.packagePath(), unpacked); err != nil {
		return "", err
	}
	// Why not with the whole path: the user's folders can have characters that mean something in a pattern.
	editors, err := fs.Glob(os.DirFS(unpacked), path.Join("*", "Payload", "*", filepath.ToSlash(macExecutable)))
	if err != nil {
		return "", err
	}
	if len(editors) != 1 {
		return "", noEditorInPackageError(place.version)
	}
	folder := strings.TrimSuffix(editors[0], filepath.ToSlash(macExecutable))
	return filepath.Join(unpacked, filepath.FromSlash(folder)), nil
}

// checkMacSigner asks macOS who signed the package.
func checkMacSigner(ctx context.Context, packagePath string) error {
	output, err := runPkgutil(ctx, "--check-signature", packagePath)
	return macSignerError(output, err)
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
