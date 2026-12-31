package editorinstall

import (
	"errors"
	"strings"
	"testing"
)

const (
	unfinishedTestEditor = `C:\Program Files\Unity\Hub\Editor\2022.3.1f1\Editor\Unity.exe`
	unfinishedTestNote   = `C:\Users\<USER_NAME>\AppData\Local\uloop\unity-editors\.uloop-install-2022.3.1f1\installer-started`
)

func TestFindDoesNotTakeAnUnfinishedEditorForAnInstalledOne(t *testing.T) {
	// Verifies that an Editor whose installer uloop has started counts only once the installer's last file is there, that
	// the error tells it from one that is missing, and that an Editor uloop did not install needs no such file.
	uninstaller := strings.Replace(unfinishedTestEditor, "Unity.exe", "Uninstall.exe", 1)
	cases := map[string]struct {
		files          []string
		isFound        bool
		wantUnfinished bool
	}{
		"installed by somebody else": {files: []string{unfinishedTestEditor}, isFound: true},
		"installer at work":          {files: []string{unfinishedTestEditor, unfinishedTestNote}, wantUnfinished: true},
		"installer just started":     {files: []string{unfinishedTestNote}},
		"installer done":             {files: []string{unfinishedTestEditor, unfinishedTestNote, uninstaller}, isFound: true},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			files := map[string]string{}
			for _, file := range testCase.files {
				files[file] = ""
			}
			fake := machineWithFolders("windows", files)

			found, err := fake.find(testVersion)
			newest, hasNewest := fake.findNewest()

			if (err == nil) != testCase.isFound || testCase.isFound && found != unfinishedTestEditor {
				t.Fatalf("found %q, %v", found, err)
			}
			if hasNewest != testCase.isFound || newest.ExecutablePath != found {
				t.Fatalf("the newest is %+v, %t", newest, hasNewest)
			}
			var notFound NotFoundError
			if errors.As(err, &notFound) && notFound.IsUnfinished != testCase.wantUnfinished {
				t.Fatalf("got %+v", notFound)
			}
		})
	}
}

func TestFindGoesOnBehindAnUnfinishedEditor(t *testing.T) {
	// Verifies that a complete Editor of the version in another place is used while the first one is unfinished.
	windows := allPlatformPaths()[1]

	found, err := fakeMachine("windows", map[string]string{
		unfinishedTestEditor: "", unfinishedTestNote: "",
		windows.chosenFolderFile: jsonString(windows.chosenFolder),
		windows.chosenEditor:     "",
		strings.Replace(windows.chosenEditor, "Unity.exe", "Uninstall.exe", 1): "",
	}).find(testVersion)

	if err != nil || found != windows.chosenEditor {
		t.Fatalf("found %q, %v", found, err)
	}
}

func TestFolderForDownload(t *testing.T) {
	// Verifies that a download goes beside the Editors on macOS, from where the finished Editor can be moved at once, and
	// on Windows into the user's own folder, because the folder of the Editors belongs to the administrator.
	mac := allPlatformPaths()[0]
	cases := map[string]struct {
		files map[string]string
		want  string
	}{
		"darwin":  {files: map[string]string{mac.chosenFolderFile: jsonString(mac.chosenFolder)}, want: mac.chosenFolder + "/.uloop-install-2022.3.1f1"},
		"windows": {want: strings.TrimSuffix(unfinishedTestNote, `\installer-started`)},
	}
	for goos, testCase := range cases {
		folder, err := fakeMachine(goos, testCase.files).folderForDownload(testVersion)
		if err != nil || folder != testCase.want {
			t.Errorf("%s: got %q, %v, want %q", goos, folder, err, testCase.want)
		}
	}
}
