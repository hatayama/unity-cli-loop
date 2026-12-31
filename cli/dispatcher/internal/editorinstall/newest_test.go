package editorinstall

import (
	"errors"
	"path"
	"slices"
	"strings"
	"testing"
)

// folderListing answers which entries a folder of a fake machine has, from the paths of its files.
func folderListing(files map[string]string) func(string) []string {
	return func(folder string) []string {
		names := []string{}
		seen := map[string]bool{}
		prefix := path.Clean(strings.ReplaceAll(folder, `\`, "/")) + "/"
		for file := range files {
			rest, isInside := strings.CutPrefix(strings.ReplaceAll(file, `\`, "/"), prefix)
			name, _, _ := strings.Cut(rest, "/")
			if !isInside || seen[name] {
				continue
			}
			seen[name] = true
			names = append(names, name)
		}
		// Why sorted: the map gives them in another order each time, and a test should fail each time or never.
		slices.Sort(names)
		return names
	}
}

func machineWithFolders(goos string, files map[string]string) machine {
	fake := fakeMachine(goos, files)
	fake.list = folderListing(files)
	return fake
}

func TestFindNewestLooksInEveryPlace(t *testing.T) {
	// Verifies on every platform that the newest Editor is found wherever Unity Hub knows it from: the default folder,
	// the folder chosen in the Hub, and the Editors added by hand.
	for _, paths := range allPlatformPaths() {
		newer := func(editorPath string) string { return strings.Replace(editorPath, testVersion, "6000.3.2f1", 1) }
		places := map[string]map[string]string{
			"default folder": {newer(paths.defaultEditor): ""},
			"chosen folder":  {newer(paths.chosenEditor): "", paths.chosenFolderFile: jsonString(paths.chosenFolder)},
			"added by hand": {
				paths.handEditor:      "",
				paths.handEditorsFile: handEditorsJSON("6000.3.2f1", paths.handLocation),
			},
		}
		for place, files := range places {
			t.Run(paths.goos+" "+place, func(t *testing.T) {
				want := ""
				for file := range files {
					if strings.HasSuffix(file, "Unity") || strings.HasSuffix(file, "Unity.exe") {
						want = file
					}
				}
				if place != "default folder" {
					files[paths.defaultEditor] = ""
				}

				got, err := machineWithFolders(paths.goos, files).findNewest()

				if err != nil || got.Version != "6000.3.2f1" || got.ExecutablePath != want {
					t.Fatalf("got %+v, %v, want 6000.3.2f1 at %q", got, err, want)
				}
			})
		}
	}
}

func TestFindNewestOrdersVersions(t *testing.T) {
	// Verifies that versions are compared as numbers, and that a released version comes before a newer alpha or beta.
	cases := map[string]struct {
		installed []string
		want      string
	}{
		"patch numbers are numbers":        {[]string{"6000.3.9f2", "6000.3.10f1"}, "6000.3.10f1"},
		"the last number counts too":       {[]string{"2022.3.1f2", "2022.3.1f1"}, "2022.3.1f2"},
		"major version first":              {[]string{"2022.3.62f3", "6000.0.1f1"}, "6000.0.1f1"},
		"a beta is passed over":            {[]string{"6000.8.0b4", "6000.7.0f1"}, "6000.7.0f1"},
		"a beta is better than none":       {[]string{"6000.8.0a9", "6000.8.0b1"}, "6000.8.0b1"},
		"a build of one architecture":      {[]string{"2022.3.62f3", "6000.0.1f1-x86_64"}, "6000.0.1f1"},
		"other folders are not an Editor":  {[]string{"6000.7.0f1", "backup", "7000.0.0f1-old"}, "6000.7.0f1"},
		"a Chinese build keeps its suffix": {[]string{"2022.3.62f3c1", "2022.3.61f1"}, "2022.3.62f3c1"},
		"the number in the suffix counts":  {[]string{"2022.3.62f3c1", "2022.3.62f3c2"}, "2022.3.62f3c2"},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			files := map[string]string{}
			for _, folder := range testCase.installed {
				files["/Applications/Unity/Hub/Editor/"+folder+"/Unity.app/Contents/MacOS/Unity"] = ""
			}

			got, err := machineWithFolders("darwin", files).findNewest()

			if err != nil || got.Version != testCase.want {
				t.Fatalf("got %q, %v, want %q", got.Version, err, testCase.want)
			}
		})
	}
}

func TestFindNewestPassesOverAFolderWithoutAnEditor(t *testing.T) {
	// Verifies that a folder an unfinished or removed install left behind does not count as an Editor.
	files := map[string]string{
		"/Applications/Unity/Hub/Editor/6000.7.0f1/modules.json":                   "",
		"/Applications/Unity/Hub/Editor/2022.3.1f1/Unity.app/Contents/MacOS/Unity": "",
	}

	got, err := machineWithFolders("darwin", files).findNewest()

	if err != nil || got.Version != testVersion {
		t.Fatalf("got %q, %v, want %q", got.Version, err, testVersion)
	}
}

func TestFindNewestWithoutAnyEditor(t *testing.T) {
	// Verifies that a machine without an Editor is told apart from one that has some.
	got, err := machineWithFolders("linux", map[string]string{}).findNewest()

	var notFound NotFoundError
	if !errors.As(err, &notFound) || notFound.IsUnfinished {
		t.Fatalf("got %+v, %v on a machine without an Editor", got, err)
	}
}

func TestFolderForNewEditorsIsWhereTheHubInstallsTo(t *testing.T) {
	// Verifies on every platform that a new Editor goes to the folder the user chose in Unity Hub, and to the default
	// one while none is chosen.
	for _, paths := range allPlatformPaths() {
		t.Run(paths.goos, func(t *testing.T) {
			chosen, chosenErr := fakeMachine(paths.goos, map[string]string{paths.chosenFolderFile: jsonString(paths.chosenFolder)}).folderForNewEditors()
			usual, usualErr := fakeMachine(paths.goos, map[string]string{paths.chosenFolderFile: `""`}).folderForNewEditors()

			if chosenErr != nil || chosen != paths.chosenFolder {
				t.Errorf("got %q, %v, want the chosen folder %q", chosen, chosenErr, paths.chosenFolder)
			}
			// Why cut: the folder is the one right above the version, not any folder further up.
			inside, isInside := strings.CutPrefix(paths.defaultEditor, usual)
			if usualErr != nil || !isInside || !strings.HasPrefix(strings.TrimLeft(inside, `/\`), testVersion) {
				t.Errorf("got %q, %v, want the default folder with %q", usual, usualErr, paths.defaultEditor)
			}
		})
	}
}
