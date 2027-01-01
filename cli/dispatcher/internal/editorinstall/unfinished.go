package editorinstall

import (
	"errors"
	"io"
	"io/fs"
	"os"
	"path"
	"slices"
	"strings"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/nativepath"
)

const (
	installerNoteName    = "installer-started"
	downloadFolderPrefix = ".uloop-install-"
	// lastInstalledFileName is the file beside the executable that the installer writes after all others.
	lastInstalledFileName = "Uninstall.exe"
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
	folders, err := n.folders()
	if err != nil || contains(folders, editorFolder) {
		return err
	}
	return n.write(append(folders, editorFolder))
}

// Names reports whether uloop has started an installer for the Editor with this executable.
func (n InstallerNote) Names(executable string) bool {
	folders, err := n.folders()
	return err == nil && slices.ContainsFunc(folders, func(folder string) bool { return n.isExecutableOf(folder, executable) })
}

// IsUnfinished reports whether the note names the Editor with this executable, and its installer has not written its last
// file yet. When the note cannot be read, each Editor without that file counts: to ask for one more file does less harm
// than to start half an Editor.
func (n InstallerNote) IsUnfinished(executable string) bool {
	folders, err := n.folders()
	if err != nil {
		folder := executable[:strings.LastIndexAny(executable, `\/`)+1]
		return n.machine.exists(executable) && !n.machine.exists(folder+lastInstalledFileName)
	}
	return slices.ContainsFunc(folders, func(folder string) bool {
		return n.isExecutableOf(folder, executable) && n.isHalf(folder)
	})
}

// Unfinished returns the folders with Editors that are not complete.
func (n InstallerNote) Unfinished() []string {
	folders, err := n.folders()
	if err != nil {
		return nil
	}
	return slices.DeleteFunc(folders, func(folder string) bool { return !n.isHalf(folder) })
}

// Drop takes one Editor out of the note.
func (n InstallerNote) Drop(editorFolder string) error {
	return n.keep(func(folder string) bool { return pathKey(folder) != pathKey(editorFolder) })
}

// DropFinished takes the complete Editors out of the note. Why not those whose folder is missing: it can be on a disk that
// is not connected now.
func (n InstallerNote) DropFinished() error {
	return n.keep(func(folder string) bool { return !n.isComplete(folder) })
}

// keep leaves only the folders in the note that isWanted accepts, and deletes the note with the last one.
func (n InstallerNote) keep(isWanted func(folder string) bool) error {
	folders, err := n.folders()
	if err != nil {
		return err
	}
	folders = slices.DeleteFunc(folders, func(folder string) bool { return !isWanted(folder) })
	if len(folders) == 0 {
		return os.RemoveAll(n.path)
	}
	return n.write(folders)
}

func (n InstallerNote) isComplete(editorFolder string) bool {
	return n.machine.exists(n.fileOf(editorFolder, lastInstalledFileName))
}

func (n InstallerNote) isHalf(editorFolder string) bool {
	return n.machine.exists(editorFolder) && !n.isComplete(editorFolder)
}

func (n InstallerNote) isExecutableOf(editorFolder string, executable string) bool {
	return pathKey(n.fileOf(editorFolder, "Unity.exe")) == pathKey(executable)
}

func (n InstallerNote) fileOf(editorFolder string, name string) string {
	return nativepath.Join(n.machine.goos, editorFolder, "Editor", name)
}

func (n InstallerNote) folders() ([]string, error) {
	file, err := n.machine.open(n.path)
	if errors.Is(err, fs.ErrNotExist) {
		return nil, nil
	}
	if err != nil {
		return nil, err
	}
	defer func() { _ = file.Close() }()
	content, err := io.ReadAll(file)
	return strings.FieldsFunc(string(content), func(character rune) bool { return character == '\n' }), err
}

// write replaces the note at once, so that a process that is killed meanwhile does not lose what it said.
func (n InstallerNote) write(folders []string) error {
	next := n.path + ".new"
	if err := os.WriteFile(next, []byte(strings.Join(folders, "\n")), 0o644); err != nil {
		return err
	}
	return os.Rename(next, n.path)
}

func contains(folders []string, wanted string) bool {
	return slices.ContainsFunc(folders, func(folder string) bool { return pathKey(folder) == pathKey(wanted) })
}

// pathKey is the same for two spellings of one path on Windows.
func pathKey(windowsPath string) string {
	return path.Clean(strings.ToLower(strings.ReplaceAll(windowsPath, `\`, "/")))
}

// isUnfinished reports whether the Editor with executable is one that uloop has begun to install.
func (m machine) isUnfinished(version string, executable string) bool {
	if m.goos != "windows" {
		return false
	}
	folder, err := m.folderForDownload(version)
	return err == nil && m.noteIn(folder).IsUnfinished(executable)
}
