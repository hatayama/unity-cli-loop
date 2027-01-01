package editorinstall

import (
	"encoding/json"
	"errors"
	"io"
	"io/fs"
	"os"
	"path/filepath"
	"reflect"
	"runtime"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/nativepath"
)

// platformPaths is where one platform keeps Unity Hub's files and an Editor of testVersion.
type platformPaths struct {
	goos string
	// defaultEditor is the Editor in the folder Unity Hub installs to unless it is told otherwise.
	defaultEditor string
	chosenFolder  string
	chosenEditor  string
	// handLocation is what Unity Hub records for an Editor added by hand, and handEditor its executable.
	handLocation string
	handEditor   string
	// handVersionFile is the file in which the Editor added by hand carries its own version.
	handVersionFile  string
	chosenFolderFile string
	handEditorsFile  string
}

const testVersion = "2022.3.1f1"

func allPlatformPaths() []platformPaths {
	return []platformPaths{
		{
			goos:             "darwin",
			defaultEditor:    "/Applications/Unity/Hub/Editor/2022.3.1f1/Unity.app/Contents/MacOS/Unity",
			chosenFolder:     "/Volumes/Work/Unity Editors",
			chosenEditor:     "/Volumes/Work/Unity Editors/2022.3.1f1/Unity.app/Contents/MacOS/Unity",
			handLocation:     "/Volumes/Work/Kept/Renamed Unity.app",
			handEditor:       "/Volumes/Work/Kept/Renamed Unity.app/Contents/MacOS/Unity",
			handVersionFile:  "/Volumes/Work/Kept/Renamed Unity.app/Contents/Resources/unity_builtin_extra",
			chosenFolderFile: "/Users/<USER_NAME>/Library/Application Support/UnityHub/secondaryInstallPath.json",
			handEditorsFile:  "/Users/<USER_NAME>/Library/Application Support/UnityHub/editors-v2.json",
		},
		{
			goos:             "windows",
			defaultEditor:    `C:\Program Files\Unity\Hub\Editor\2022.3.1f1\Editor\Unity.exe`,
			chosenFolder:     `D:\Unity Editors`,
			chosenEditor:     `D:\Unity Editors\2022.3.1f1\Editor\Unity.exe`,
			handLocation:     `E:\Kept\Unity 2022\Editor\Unity.exe`,
			handEditor:       `E:\Kept\Unity 2022\Editor\Unity.exe`,
			handVersionFile:  `E:\Kept\Unity 2022\Editor\Data\Resources\unity_builtin_extra`,
			chosenFolderFile: `C:\Users\<USER_NAME>\AppData\Roaming\UnityHub\secondaryInstallPath.json`,
			handEditorsFile:  `C:\Users\<USER_NAME>\AppData\Roaming\UnityHub\editors-v2.json`,
		},
		{
			goos:             "linux",
			defaultEditor:    "/home/<USER_NAME>/Unity/Hub/Editor/2022.3.1f1/Editor/Unity",
			chosenFolder:     "/mnt/work/unity-editors",
			chosenEditor:     "/mnt/work/unity-editors/2022.3.1f1/Editor/Unity",
			handLocation:     "/mnt/work/kept/Editor/Unity",
			handEditor:       "/mnt/work/kept/Editor/Unity",
			handVersionFile:  "/mnt/work/kept/Editor/Data/Resources/unity_builtin_extra",
			chosenFolderFile: "/home/<USER_NAME>/.config/UnityHub/secondaryInstallPath.json",
			handEditorsFile:  "/home/<USER_NAME>/.config/UnityHub/editors-v2.json",
		},
	}
}

// fakeMachine is a machine of one platform that has only the given files, so that the paths of every platform are
// checked on whichever one runs the tests.
func fakeMachine(goos string, files map[string]string) machine {
	homes := map[string]string{"darwin": "/Users/<USER_NAME>", "linux": "/home/<USER_NAME>"}
	windowsVariables := map[string]string{
		"ProgramFiles":      `C:\Program Files`,
		"ProgramFiles(x86)": `C:\Program Files (x86)`,
		"LOCALAPPDATA":      `C:\Users\<USER_NAME>\AppData\Local`,
		"APPDATA":           `C:\Users\<USER_NAME>\AppData\Roaming`,
	}
	return machine{
		goos: goos,
		environment: nativepath.Environment{
			Getenv: func(name string) string {
				if goos != "windows" {
					return ""
				}
				return windowsVariables[name]
			},
			UserHomeDir: func() (string, error) { return homes[goos], nil },
		},
		open: func(path string) (io.ReadCloser, error) {
			content, ok := files[path]
			if !ok {
				return nil, fs.ErrNotExist
			}
			return io.NopCloser(strings.NewReader(content)), nil
		},
		exists: func(path string) bool {
			if _, ok := files[path]; ok || goos != "windows" {
				return ok
			}
			// A folder is there when a file in it is, and Windows knows several spellings of one path.
			for file := range files {
				if strings.HasPrefix(pathKey(file)+"/", pathKey(path)+"/") {
					return true
				}
			}
			return false
		},
	}
}

func jsonString(value string) string {
	return `"` + strings.ReplaceAll(value, `\`, `\\`) + `"`
}

// handEditorsJSON is Unity Hub's list with one Editor added by hand, in the form the Hub writes.
func handEditorsJSON(version string, location string) string {
	return `{"schema_version":"2","data":[{"version":"` + version + `","location":[` + jsonString(location) +
		`],"manual":true,"architecture":"arm64","productName":"Unity"}]}`
}

// builtAs is the start of the file in which an Editor carries its version, as measured in installed Editors.
func builtAs(version string) string {
	return strings.Repeat("\x00", 23) + "\x16" + strings.Repeat("\x00", 24) + version + "\x00\xfe\xff\xff\xff" + strings.Repeat("\x01", 200)
}

func TestFindLooksInTheDefaultFolderThenWhereUnityHubWasToldTo(t *testing.T) {
	// Verifies the order of the places on every platform: the default folder, the folder chosen in Unity Hub, and
	// the Editors added to it by hand.
	for _, paths := range allPlatformPaths() {
		t.Run(paths.goos, func(t *testing.T) {
			files := map[string]string{
				paths.defaultEditor:    "",
				paths.chosenEditor:     "",
				paths.handEditor:       "",
				paths.chosenFolderFile: jsonString(paths.chosenFolder),
				paths.handEditorsFile:  handEditorsJSON(testVersion, paths.handLocation),
			}
			for _, want := range []string{paths.defaultEditor, paths.chosenEditor, paths.handEditor} {
				got, err := fakeMachine(paths.goos, files).find(testVersion)
				if err != nil || got != want {
					t.Fatalf("found %q err=%v, want %q", got, err, want)
				}
				delete(files, want)
			}
		})
	}
}

func TestFindReportsEveryPlaceItLookedAt(t *testing.T) {
	// Verifies a missing Editor is reported with the version and with each place once, in the order they were looked at.
	const windowsLocalEditor = `C:\Users\<USER_NAME>\AppData\Local\Unity\Hub\Editor\2022.3.1f1\Editor\Unity.exe`
	foldersOfVersion := map[string][]string{
		"darwin": {
			"/Applications/Unity/Hub/Editor/2022.3.1f1/Unity.app/Contents/MacOS/Unity",
			"/Applications/Unity/Hub/Editor/2022.3.1f1-arm64/Unity.app/Contents/MacOS/Unity",
			"/Applications/Unity/Hub/Editor/2022.3.1f1-x86_64/Unity.app/Contents/MacOS/Unity",
			"/Volumes/Work/Unity Editors/2022.3.1f1/Unity.app/Contents/MacOS/Unity",
			"/Volumes/Work/Unity Editors/2022.3.1f1-arm64/Unity.app/Contents/MacOS/Unity",
			"/Volumes/Work/Unity Editors/2022.3.1f1-x86_64/Unity.app/Contents/MacOS/Unity",
		},
		"windows": {
			`C:\Program Files\Unity\Hub\Editor\2022.3.1f1\Editor\Unity.exe`,
			`C:\Program Files (x86)\Unity\Hub\Editor\2022.3.1f1\Editor\Unity.exe`,
			windowsLocalEditor,
			`D:\Unity Editors\2022.3.1f1\Editor\Unity.exe`,
		},
		"linux": {
			"/home/<USER_NAME>/Unity/Hub/Editor/2022.3.1f1/Editor/Unity",
			"/mnt/work/unity-editors/2022.3.1f1/Editor/Unity",
		},
	}
	for _, paths := range allPlatformPaths() {
		t.Run(paths.goos, func(t *testing.T) {
			got := searchedPaths(t, fakeMachine(paths.goos, map[string]string{
				paths.chosenFolderFile: jsonString(paths.chosenFolder),
				paths.handEditorsFile:  handEditorsJSON(testVersion, paths.handLocation),
			}))

			want := append(append([]string{}, foldersOfVersion[paths.goos]...), paths.handEditor)
			if !reflect.DeepEqual(got, want) {
				t.Fatalf("mismatch:\n got %q\nwant %q", got, want)
			}
		})
	}
}

func TestFindTakesUnusableHubFilesAsNothingThere(t *testing.T) {
	// Verifies empty and broken Unity Hub files leave the same places to look at as missing ones, instead of failing
	// the lookup.
	cases := []struct {
		name         string
		chosenFolder string
		handEditors  string
	}{
		{name: "empty"},
		{name: "nothing chosen and nothing added", chosenFolder: `""`, handEditors: `{"schema_version":"2","data":[]}`},
		{name: "broken off", chosenFolder: `"/mnt/wo`, handEditors: `{"schema_version":"2","data":[{"version":"2022.3.1f1"`},
		{name: "another shape", chosenFolder: `{"path":"/mnt/work"}`, handEditors: `[1, 2]`},
		{name: "null", chosenFolder: `null`, handEditors: `null`},
		{name: "entries without a location", handEditors: `{"data":[{"version":"2022.3.1f1"},{"version":"2022.3.1f1","location":[]},{"version":"2022.3.1f1","location":[7,""]}]}`},
	}
	for _, paths := range allPlatformPaths() {
		want := searchedPaths(t, fakeMachine(paths.goos, nil))
		for _, testCase := range cases {
			t.Run(paths.goos+" "+testCase.name, func(t *testing.T) {
				got := searchedPaths(t, fakeMachine(paths.goos, map[string]string{
					paths.chosenFolderFile: testCase.chosenFolder,
					paths.handEditorsFile:  testCase.handEditors,
				}))

				if !reflect.DeepEqual(got, want) {
					t.Fatalf("looked at %q, want %q", got, want)
				}
			})
		}
	}
}

// searchedPaths returns where the lookup looked on a machine without an Editor of testVersion.
func searchedPaths(t *testing.T, on machine) []string {
	t.Helper()
	_, err := on.find(testVersion)
	var notFound NotFoundError
	if !errors.As(err, &notFound) {
		t.Fatalf("expected a NotFoundError, got %v", err)
	}
	if notFound.Version != testVersion {
		t.Fatalf("version = %q, want %q", notFound.Version, testVersion)
	}
	return notFound.SearchedPaths
}

func TestFindReadsALocationWrittenAsOneString(t *testing.T) {
	// Verifies an entry whose location is one string instead of a list is read as well, and an unusable entry before
	// it does not hide it.
	for _, paths := range allPlatformPaths() {
		t.Run(paths.goos, func(t *testing.T) {
			got, err := fakeMachine(paths.goos, map[string]string{
				paths.handEditor: "",
				paths.handEditorsFile: `{"data":[{"version":"2022.3.1f1","location":{}},{"version":"2022.3.1f1","location":` +
					jsonString(paths.handLocation) + `}]}`,
			}).find(testVersion)

			if err != nil || got != paths.handEditor {
				t.Fatalf("found %q err=%v, want %q", got, err, paths.handEditor)
			}
		})
	}
}

func TestFindGoesByTheVersionTheEditorItselfCarries(t *testing.T) {
	// Verifies an Editor that was replaced in place after it was added to Unity Hub is found under the version it has
	// now and not under the one the Hub wrote down, which would open a project with another version.
	const replacedBy = "2022.3.2f1"
	for _, paths := range allPlatformPaths() {
		t.Run(paths.goos, func(t *testing.T) {
			replaced := fakeMachine(paths.goos, map[string]string{
				paths.handEditor:      "",
				paths.handEditorsFile: handEditorsJSON(testVersion, paths.handLocation),
				paths.handVersionFile: builtAs(replacedBy),
			})

			if got, err := replaced.find(testVersion); err == nil {
				t.Fatalf("found %q for %s, but the Editor there is %s", got, testVersion, replacedBy)
			}
			got, err := replaced.find(replacedBy)
			if err != nil || got != paths.handEditor {
				t.Fatalf("found %q err=%v, want %q", got, err, paths.handEditor)
			}
		})
	}
}

func TestFindKnowsTheFolderNamesOfOneArchitecture(t *testing.T) {
	// Verifies an Editor in a folder named after its version and its architecture, as a Mac can have it, is found.
	for _, folderName := range []string{"2022.3.1f1-arm64", "2022.3.1f1-x86_64"} {
		executable := "/Applications/Unity/Hub/Editor/" + folderName + "/Unity.app/Contents/MacOS/Unity"

		got, err := fakeMachine("darwin", map[string]string{executable: ""}).find(testVersion)

		if err != nil || got != executable {
			t.Fatalf("found %q err=%v, want %q", got, err, executable)
		}
	}
}

func TestFindOnWindowsSkipsUnsetFolders(t *testing.T) {
	// Verifies a Windows folder variable that is not set yields no place, and the fixed default folder is always looked at.
	unset := fakeMachine("windows", nil)
	unset.environment.Getenv = func(string) string { return "" }

	want := []string{`C:\Program Files\Unity\Hub\Editor\2022.3.1f1\Editor\Unity.exe`}
	if got := searchedPaths(t, unset); !reflect.DeepEqual(got, want) {
		t.Fatalf("looked at %q, want %q", got, want)
	}
}

func TestFindWithoutAHomeDirectoryLooksForNoRelativePath(t *testing.T) {
	// Verifies an unknown home directory leaves the places under it out, rather than looking for them in the directory
	// the command was started from.
	homeless := fakeMachine("linux", map[string]string{"Unity/Hub/Editor/2022.3.1f1/Editor/Unity": ""})
	homeless.environment.UserHomeDir = func() (string, error) { return "", errors.New("no home directory") }

	if got := searchedPaths(t, homeless); len(got) != 0 {
		t.Fatalf("expected nothing to be looked at, got %q", got)
	}
}

func TestFindTakesNoVersionThatLeadsOutOfTheInstallFolder(t *testing.T) {
	// Verifies a version that is no plain folder name finds no Editor, also when the program it leads to exists. It comes
	// from a project file, and the program would be started.
	cases := []struct {
		goos    string
		version string
		program string
	}{
		{goos: "darwin", version: "../../Other", program: "/Applications/Unity/Other/Unity.app/Contents/MacOS/Unity"},
		{goos: "darwin", version: "..", program: "/Applications/Unity/Hub/Unity.app/Contents/MacOS/Unity"},
		{goos: "darwin", version: ".", program: "/Applications/Unity/Hub/Editor/Unity.app/Contents/MacOS/Unity"},
		{goos: "windows", version: `..\..\Other`, program: `C:\Program Files\Unity\Hub\Editor\..\..\Other\Editor\Unity.exe`},
		{goos: "windows", version: "../../Other", program: `C:\Program Files\Unity\Hub\Editor\../../Other\Editor\Unity.exe`},
		{goos: "linux", version: "../../../Other", program: "/home/<USER_NAME>/Other/Editor/Unity"},
	}
	for _, testCase := range cases {
		t.Run(testCase.goos+" "+testCase.version, func(t *testing.T) {
			executable, err := fakeMachine(testCase.goos, map[string]string{testCase.program: ""}).find(testCase.version)

			var notFound NotFoundError
			if !errors.As(err, &notFound) || executable != "" || len(notFound.SearchedPaths) != 0 {
				t.Fatalf("got %q err=%v, want no Editor and no place looked at", executable, err)
			}
		})
	}
}

func TestFindRejectsAPlatformWithoutUnityEditors(t *testing.T) {
	// Verifies a platform Unity has no Editor for is named as the reason, instead of a version that is not installed.
	_, err := fakeMachine("plan9", nil).find(testVersion)

	if err == nil || err.Error() != "unity Editors are not supported on plan9" {
		t.Fatalf("unexpected error: %v", err)
	}
}

// writeTestFile creates path with its missing directories.
func writeTestFile(t *testing.T, path string, content []byte) {
	t.Helper()
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		t.Fatalf("failed to create the directory of %s: %v", path, err)
	}
	if err := os.WriteFile(path, content, 0o755); err != nil {
		t.Fatalf("failed to write %s: %v", path, err)
	}
}

func TestFindReadsUnityHubsFilesOfThisUser(t *testing.T) {
	// Verifies the lookup on the platform the tests run on: Unity Hub's files are read from the user's own directory, and
	// the Editors they lead to are really there.
	const version = "9999.9.9f9"
	home := t.TempDir()
	hubDirectory := filepath.Join(home, "Library", "Application Support", "UnityHub")
	if runtime.GOOS != "darwin" {
		hubDirectory = filepath.Join(home, "UnityHub")
	}
	t.Setenv("HOME", home)
	t.Setenv("APPDATA", home)
	t.Setenv("XDG_CONFIG_HOME", home)
	editorPath := map[string]string{
		"darwin":  filepath.Join("Unity.app", "Contents", "MacOS", "Unity"),
		"windows": filepath.Join("Editor", "Unity.exe"),
		"linux":   filepath.Join("Editor", "Unity"),
	}[runtime.GOOS]
	chosenEditor := filepath.Join(home, "chosen folder", version, editorPath)
	handEditor := filepath.Join(home, "kept", editorPath)
	handLocation := handEditor
	if runtime.GOOS == "darwin" {
		handLocation = filepath.Join(home, "kept", "Unity.app")
	}
	chosenFolderFile, err := json.Marshal(filepath.Join(home, "chosen folder"))
	if err != nil {
		t.Fatal(err)
	}
	handEditorsFile, err := json.Marshal(map[string]any{
		"schema_version": "2",
		"data":           []any{map[string]any{"version": version, "location": []string{handLocation}, "manual": true}},
	})
	if err != nil {
		t.Fatal(err)
	}

	if got, err := Find(version); err == nil {
		t.Fatalf("found %q before anything was installed", got)
	}
	writeTestFile(t, handEditor, nil)
	writeTestFile(t, filepath.Join(hubDirectory, "editors-v2.json"), handEditorsFile)
	if got, err := Find(version); err != nil || got != handEditor {
		t.Fatalf("found %q err=%v, want the Editor added by hand %q", got, err, handEditor)
	}
	writeTestFile(t, chosenEditor, nil)
	writeTestFile(t, filepath.Join(hubDirectory, "secondaryInstallPath.json"), chosenFolderFile)
	if got, err := Find(version); err != nil || got != chosenEditor {
		t.Fatalf("found %q err=%v, want the Editor in the chosen folder %q", got, err, chosenEditor)
	}
}
