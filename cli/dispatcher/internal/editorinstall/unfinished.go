package editorinstall

import (
	"io"
	"os"
	"path"
	"path/filepath"
	"slices"
	"strings"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/nativepath"
)

const (
	installerNoteName    = "installer-started"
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

// InstallerNote is a file beside a download. It names the folders of the Editors for which uloop has started Unity's
// installer for Windows, until they are complete. Why it is needed: that installer writes the Editor straight into its
// place, so for minutes, or for ever if it is stopped, there is an Editor that looks installed and is not. Why it names
// folders: the same version can be complete in another one. An Editor the note does not name was installed by somebody else
// and is taken as it is.
type InstallerNote struct {
	path    string
	machine machine
}

// NoteIn returns the note in downloadFolder, which is what FolderForDownload returns. It need not exist.
func NoteIn(downloadFolder string) InstallerNote {
	return thisMachine().noteIn(downloadFolder)
}

func (m machine) noteIn(downloadFolder string) InstallerNote {
	return InstallerNote{path: nativepath.Join(m.goos, downloadFolder, installerNoteName), machine: m}
}

// Add names one more Editor. It has to be called before the installer starts.
func (n InstallerNote) Add(editorFolder string) error {
	if n.Names(n.fileOf(editorFolder, "Unity.exe")) {
		return nil
	}
	return n.write(append(n.folders(), editorFolder))
}

// Names reports whether uloop has started an installer for the Editor with this executable.
func (n InstallerNote) Names(executable string) bool {
	return slices.ContainsFunc(n.folders(), func(folder string) bool {
		return pathKey(n.fileOf(folder, "Unity.exe")) == pathKey(executable)
	})
}

// IsUnfinished reports whether the note names the Editor with this executable, and its installer has not written its last
// file yet.
func (n InstallerNote) IsUnfinished(executable string) bool {
	return slices.ContainsFunc(n.folders(), func(folder string) bool {
		return pathKey(n.fileOf(folder, "Unity.exe")) == pathKey(executable) && !n.isComplete(folder)
	})
}

// DropFinished takes the Editors out of the note that are complete or gone, and deletes the note with the last one. It
// must not be called while an installer runs.
func (n InstallerNote) DropFinished() error {
	left := slices.DeleteFunc(n.folders(), func(folder string) bool {
		return !n.machine.exists(folder) || n.isComplete(folder)
	})
	if len(left) == 0 {
		return os.RemoveAll(n.path)
	}
	return n.write(left)
}

func (n InstallerNote) isComplete(editorFolder string) bool {
	// The installer writes this file after all others.
	return n.machine.exists(n.fileOf(editorFolder, "Uninstall.exe"))
}

func (n InstallerNote) fileOf(editorFolder string, name string) string {
	return nativepath.Join(n.machine.goos, editorFolder, "Editor", name)
}

func (n InstallerNote) folders() []string {
	file, err := n.machine.open(n.path)
	if err != nil {
		return nil
	}
	defer func() { _ = file.Close() }()
	content, err := io.ReadAll(file)
	if err != nil {
		return nil
	}
	return strings.FieldsFunc(string(content), func(character rune) bool { return character == '\n' })
}

func (n InstallerNote) write(folders []string) error {
	return os.WriteFile(filepath.Clean(n.path), []byte(strings.Join(folders, "\n")), 0o644)
}

// pathKey is the same for two spellings of one path on Windows.
func pathKey(windowsPath string) string {
	return path.Clean(strings.ToLower(strings.ReplaceAll(windowsPath, `\`, "/")))
}

// isUnfinished reports whether the Editor with executable is one that uloop has begun to install.
func (m machine) isUnfinished(version string, executable string) bool {
	folder, err := m.folderForDownload(version)
	return err == nil && m.noteIn(folder).IsUnfinished(executable)
}
