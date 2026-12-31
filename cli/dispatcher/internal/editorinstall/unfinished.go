package editorinstall

import (
	"strings"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/nativepath"
)

const (
	// InstallerNoteName is the file uloop keeps beside a download from the moment it starts Unity's installer for Windows
	// until that one is done. Why it is needed: that installer writes the Editor straight into its place, so for minutes,
	// or for ever if it is stopped, there is an Editor that looks installed and is not.
	InstallerNoteName = "installer-started"
	// lastInstalledFileName is the file beside the executable that the installer writes after all others.
	lastInstalledFileName = "Uninstall.exe"

	downloadFolderPrefix = ".uloop-install-"
)

// FolderForDownload returns the folder in which uloop keeps what it needs to install the Editor of version. It need not
// exist.
func FolderForDownload(version string) (string, error) {
	return thisMachine().folderForDownload(version)
}

func (m machine) folderForDownload(version string) (string, error) {
	folder, err := m.folderForNewEditors()
	if m.goos == "windows" {
		// Why not beside the Editors: that folder belongs to the administrator.
		folder, err = nativepath.CacheRoot(m.goos, m.environment)
		folder = nativepath.Join(m.goos, folder, "unity-editors")
	}
	return nativepath.Join(m.goos, folder, downloadFolderPrefix+version), err
}

// IsComplete reports whether the Editor with executable is there with all its files. note is where InstallerNoteName is
// for its version. An Editor without that note was installed by somebody else and is taken as it is.
func IsComplete(executable string, note string, exists func(string) bool) bool {
	if !exists(note) {
		return exists(executable)
	}
	return exists(executable) && exists(executable[:strings.LastIndexAny(executable, `\/`)+1]+lastInstalledFileName)
}

func (m machine) isComplete(version string, executable string) bool {
	folder, err := m.folderForDownload(version)
	if err != nil {
		return m.exists(executable)
	}
	return IsComplete(executable, nativepath.Join(m.goos, folder, InstallerNoteName), m.exists)
}
