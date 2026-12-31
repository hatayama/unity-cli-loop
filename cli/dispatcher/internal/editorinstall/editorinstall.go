// Package editorinstall finds the Unity Editors installed on this machine, and tells whether the official Unity CLI is
// there to install a missing one.
package editorinstall

import (
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"regexp"
	"runtime"
	"slices"
	"strings"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/nativepath"
)

const (
	hubDirectoryName = "UnityHub"
	// chosenFolderFileName holds the folder the user told Unity Hub to install Editors to, as one JSON string that is
	// empty while the default folder is used.
	chosenFolderFileName = "secondaryInstallPath.json"
	// handEditorsFileName lists the Editors the user added to Unity Hub by hand. The ones the Hub installed are not in it.
	handEditorsFileName = "editors-v2.json"
	// builtinResourcesFileName is a file every Editor has, with the version it was built as in its header.
	builtinResourcesFileName = "unity_builtin_extra"
	// builtinResourcesHeadLength is more than enough to reach the version, which starts at byte 48.
	builtinResourcesHeadLength = 128
)

var builtVersionPattern = regexp.MustCompile(`\d+\.\d+\.\d+[a-z]\d+(?:[a-z]\d+)?`)

// NotFoundError reports that no installed Editor of a version was found.
type NotFoundError struct {
	Version string
	// SearchedPaths lists the executables that were looked for, in order.
	SearchedPaths []string
	// IsUnfinished is true when uloop has begun to install one that is not complete yet.
	IsUnfinished bool
}

func (err NotFoundError) Error() string {
	return fmt.Sprintf("unity %s executable not found; searched: %s", err.Version, strings.Join(err.SearchedPaths, ", "))
}

// Find returns the executable of the installed Editor of version. It looks where Unity Hub installs Editors by default,
// then in the folder Unity Hub was told to use instead, then at the Editors added to Unity Hub by hand, and returns a
// NotFoundError when none of them has it. An Editor that uloop has begun to install does not count before it is complete.
func Find(version string) (string, error) {
	return thisMachine().find(version)
}

// machine is what the lookup reads of the computer it runs on, so that the places of every platform can be checked on
// any of them.
type machine struct {
	goos        string
	environment nativepath.Environment
	open        func(string) (io.ReadCloser, error)
	exists      func(string) bool
	// list returns the names in a folder, and none for a folder that cannot be read.
	list func(string) []string
}

func thisMachine() machine {
	return machine{
		goos:        runtime.GOOS,
		environment: nativepath.DefaultEnvironment(),
		open:        func(path string) (io.ReadCloser, error) { return os.Open(path) },
		exists: func(path string) bool {
			_, err := os.Stat(path)
			return err == nil
		},
		list: func(folder string) []string {
			entries, _ := os.ReadDir(folder)
			names := []string{}
			for _, entry := range entries {
				names = append(names, entry.Name())
			}
			return names
		},
	}
}

func (m machine) find(version string) (string, error) {
	if !slices.Contains([]string{"darwin", "windows", "linux"}, m.goos) {
		return "", fmt.Errorf("unity Editors are not supported on %s", m.goos)
	}
	searchedPaths := []string{}
	isUnfinished := false
	if !isFolderName(version) {
		return "", NotFoundError{Version: version, SearchedPaths: searchedPaths}
	}
	// Why each place is read only after the one before it had nothing: an Editor added by hand can be on a network share
	// that takes long to answer, and a project whose Editor is in the default folder must not wait for it.
	for _, executablesIn := range []func(string) []string{m.defaultExecutables, m.chosenFolderExecutables, m.handAddedExecutables} {
		for _, executable := range executablesIn(version) {
			if slices.Contains(searchedPaths, executable) {
				continue
			}
			searchedPaths = append(searchedPaths, executable)
			// Why it is asked before the executable is there: the installer writes that one late.
			if m.isUnfinished(version, executable) {
				isUnfinished = true
				continue
			}
			if m.exists(executable) {
				return executable, nil
			}
		}
	}
	return "", NotFoundError{Version: version, SearchedPaths: searchedPaths, IsUnfinished: isUnfinished}
}

// isFolderName reports whether version names a folder and leads nowhere else. Why it is checked: the version comes from
// a project file or the command line, and what is found in its folder gets started.
func isFolderName(version string) bool {
	return version != "" && version != "." && version != ".." && !strings.ContainsAny(version, `/\`)
}

// defaultExecutables returns where an Editor of version is when Unity Hub installed it to its default folder.
func (m machine) defaultExecutables(version string) []string {
	executables := []string{}
	for _, folder := range m.defaultFolders() {
		executables = append(executables, m.executablesInFolder(folder, version)...)
	}
	return executables
}

// defaultFolders returns the folders Unity Hub installs Editors to unless it is told otherwise.
func (m machine) defaultFolders() []string {
	switch m.goos {
	case "darwin":
		return []string{"/Applications/Unity/Hub/Editor"}
	case "windows":
		folders := []string{}
		for _, base := range []string{
			m.environment.Getenv("ProgramFiles"),
			m.environment.Getenv("ProgramFiles(x86)"),
			m.environment.Getenv(nativepath.LocalAppDataEnvName),
			`C:\Program Files`,
		} {
			if base != "" {
				folders = append(folders, nativepath.Join(m.goos, base, "Unity", "Hub", "Editor"))
			}
		}
		return folders
	default:
		// An unknown home directory yields no place rather than a relative path that would be resolved against the
		// caller's working directory.
		homeDir, err := m.environment.UserHomeDir()
		if err != nil || homeDir == "" {
			return nil
		}
		return []string{nativepath.Join(m.goos, homeDir, "Unity", "Hub", "Editor")}
	}
}

// FolderForNewEditors returns the folder Unity Hub would install the next Editor to. It need not exist yet.
func FolderForNewEditors() (string, error) {
	return thisMachine().folderForNewEditors()
}

func (m machine) folderForNewEditors() (string, error) {
	folders := append([]string{m.chosenFolder()}, m.defaultFolders()...)
	for _, folder := range folders {
		if folder != "" {
			return folder, nil
		}
	}
	return "", errors.New("the folder of Unity Hub's Editors is not known on this machine")
}

// chosenFolderExecutables returns where an Editor of version is when Unity Hub installed it to the folder the user chose.
func (m machine) chosenFolderExecutables(version string) []string {
	folder := m.chosenFolder()
	if folder == "" {
		return nil
	}
	return m.executablesInFolder(folder, version)
}

// chosenFolder returns the folder the user told Unity Hub to install Editors to, or "" while the default one is used.
func (m machine) chosenFolder() string {
	var folder string
	m.readHubFile(chosenFolderFileName, &folder)
	return folder
}

// executablesInFolder returns where an Editor of version can be in a folder Unity Hub installs Editors to.
func (m machine) executablesInFolder(folder string, version string) []string {
	switch m.goos {
	case "darwin":
		executables := []string{}
		// Why three names: a Mac can have the Apple silicon and the Intel build of one version side by side, and Unity's
		// own tools also take a folder named after the version and an architecture for that version.
		for _, name := range []string{version, version + "-arm64", version + "-x86_64"} {
			executables = append(executables, nativepath.Join(m.goos, folder, name, "Unity.app", "Contents", "MacOS", "Unity"))
		}
		return executables
	case "windows":
		return []string{nativepath.Join(m.goos, folder, version, "Editor", "Unity.exe")}
	default:
		return []string{nativepath.Join(m.goos, folder, version, "Editor", "Unity")}
	}
}

// handAddedExecutables returns the Editors of version that were added to Unity Hub by hand.
func (m machine) handAddedExecutables(version string) []string {
	executables := []string{}
	for _, editor := range m.handAddedEditors() {
		if editor.Version == version {
			executables = append(executables, editor.ExecutablePath)
		}
	}
	return executables
}

// handAddedEditors returns the Editors that were added to Unity Hub by hand, also those that are gone by now.
func (m machine) handAddedEditors() []Editor {
	var list struct {
		Data []struct {
			Version string `json:"version"`
			// Location is a list with one path, or just the path.
			Location any `json:"location"`
		} `json:"data"`
	}
	m.readHubFile(handEditorsFileName, &list)

	editors := []Editor{}
	for _, editor := range list.Data {
		location := firstString(editor.Location)
		if location == "" {
			continue
		}
		executable, versionFile := m.filesOfHandAddedEditor(location)
		// Why the Editor's own word comes first: Unity Hub keeps the version it found when the Editor was added. An
		// Editor replaced in place by another version would open the project and convert it, in batch mode without asking.
		version := m.builtVersion(versionFile)
		if version == "" {
			version = editor.Version
		}
		editors = append(editors, Editor{Version: version, ExecutablePath: executable})
	}
	return editors
}

// firstString returns value when it is a string, its first element when it is a list of strings, and otherwise "".
func firstString(value any) string {
	if list, isList := value.([]any); isList && len(list) > 0 {
		value = list[0]
	}
	text, _ := value.(string)
	return text
}

// filesOfHandAddedEditor returns the executable of the Editor Unity Hub recorded at location, and the file that carries
// its version. The Hub records the application bundle on macOS and the executable elsewhere.
func (m machine) filesOfHandAddedEditor(location string) (string, string) {
	executable := location
	if m.goos == "darwin" {
		executable = nativepath.Join(m.goos, location, "Contents", "MacOS", "Unity")
	}
	return executable, nativepath.Join(m.goos, m.resourcesFolder(executable), builtinResourcesFileName)
}

// builtVersion returns the version in the header of an Editor's own resource file, or "" when it cannot be read.
func (m machine) builtVersion(versionFile string) string {
	file, err := m.open(versionFile)
	if err != nil {
		return ""
	}
	defer func() { _ = file.Close() }()
	head := make([]byte, builtinResourcesHeadLength)
	length, _ := io.ReadFull(file, head)
	return string(builtVersionPattern.Find(head[:length]))
}

// readHubFile reads one of Unity Hub's files into target. A file that is missing, empty or broken leaves target as it
// is: the Hub has nothing to add then, and the lookup goes on without it.
func (m machine) readHubFile(name string, target any) {
	configRoot, err := nativepath.UserConfigRoot(m.goos, m.environment)
	if err != nil {
		return
	}
	file, err := m.open(nativepath.Join(m.goos, configRoot, hubDirectoryName, name))
	if err != nil {
		return
	}
	defer func() { _ = file.Close() }()
	_ = json.NewDecoder(file).Decode(target)
}
