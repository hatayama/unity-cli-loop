package editorinstall

import (
	"errors"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

const (
	unfinishedTestEditor = `C:\Program Files\Unity\Hub\Editor\2022.3.1f1\Editor\Unity.exe`
	unfinishedTestNote   = `C:\Users\<USER_NAME>\AppData\Local\uloop\unity-editors\.uloop-install-2022.3.1f1\installer-started`
)

func TestFindDoesNotTakeAnUnfinishedEditorForAnInstalledOne(t *testing.T) {
	// Verifies that an Editor whose installer uloop has started counts only once the installer's last file is there, that
	// the errors tell it from one that is missing, and that an Editor uloop did not install needs no such file.
	uninstaller := strings.Replace(unfinishedTestEditor, "Unity.exe", "Uninstall.exe", 1)
	folder := strings.TrimSuffix(unfinishedTestEditor, `\Editor\Unity.exe`)
	cases := map[string]struct {
		files          map[string]string
		isFound        bool
		wantUnfinished bool
	}{
		"installed by somebody else": {files: map[string]string{unfinishedTestEditor: ""}, isFound: true},
		"installer at work":          {files: map[string]string{unfinishedTestEditor: "", unfinishedTestNote: folder}, wantUnfinished: true},
		"another spelling": {
			files:          map[string]string{unfinishedTestEditor: "", unfinishedTestNote: strings.ToLower(strings.ReplaceAll(folder, `\`, "/")) + "/"},
			wantUnfinished: true,
		},
		"installer just started": {files: map[string]string{unfinishedTestNote: folder}},
		"installer done":         {files: map[string]string{unfinishedTestEditor: "", unfinishedTestNote: folder, uninstaller: ""}, isFound: true},
		"installer for another folder": {
			files: map[string]string{unfinishedTestEditor: "", unfinishedTestNote: `D:\Editors\2022.3.1f1`}, isFound: true,
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			fake := machineWithFolders("windows", testCase.files)

			found, err := fake.find(testVersion)
			newest, newestErr := fake.findNewest()

			if (err == nil) != testCase.isFound || testCase.isFound && found != unfinishedTestEditor {
				t.Fatalf("found %q, %v", found, err)
			}
			if (newestErr == nil) != testCase.isFound || newest.ExecutablePath != found {
				t.Fatalf("the newest is %+v, %v", newest, newestErr)
			}
			for _, err := range []error{err, newestErr} {
				var notFound NotFoundError
				if errors.As(err, &notFound) && (notFound.IsUnfinished != testCase.wantUnfinished || notFound.IsUnfinished && notFound.Version != testVersion) {
					t.Fatalf("got %+v", notFound)
				}
			}
		})
	}
}

func TestFindGoesOnBehindAnUnfinishedEditor(t *testing.T) {
	// Verifies that an Editor of the version in another place is used while the first one is unfinished. It was installed
	// by somebody else, and so nothing says that it is complete.
	windows := allPlatformPaths()[1]

	found, err := fakeMachine("windows", map[string]string{
		unfinishedTestEditor:     "",
		unfinishedTestNote:       strings.TrimSuffix(unfinishedTestEditor, `\Editor\Unity.exe`),
		windows.chosenFolderFile: jsonString(windows.chosenFolder),
		windows.chosenEditor:     "",
	}).find(testVersion)

	if err != nil || found != windows.chosenEditor {
		t.Fatalf("found %q, %v", found, err)
	}
}

func TestInstallerNoteRemembersEachEditorUntilItIsComplete(t *testing.T) {
	// Verifies with real files that the note tells the Editors of one version in several folders apart, that it forgets
	// those which are complete or gone, and that it goes away with the last one.
	root := t.TempDir()
	folderOf := func(name string) string { return filepath.Join(root, name) }
	executableOf := func(name string) string { return filepath.Join(root, name, "Editor", "Unity.exe") }
	for _, file := range []string{executableOf("half"), executableOf("whole"), filepath.Join(folderOf("whole"), "Editor", "Uninstall.exe")} {
		if err := errors.Join(os.MkdirAll(filepath.Dir(file), 0o755), os.WriteFile(file, nil, 0o644)); err != nil {
			t.Fatal(err)
		}
	}
	note := NoteIn(root)
	for _, name := range []string{"half", "whole", "gone", "half"} {
		if err := note.Add(folderOf(name)); err != nil {
			t.Fatal(err)
		}
	}
	assertNote := func(when string, wantNamed map[string]bool, wantUnfinished map[string]bool) {
		t.Helper()
		for _, name := range []string{"half", "whole", "gone", "other"} {
			if note.Names(executableOf(name)) != wantNamed[name] || note.IsUnfinished(executableOf(name)) != wantUnfinished[name] {
				t.Errorf("%s, %s: named %t, unfinished %t", when, name, note.Names(executableOf(name)), note.IsUnfinished(executableOf(name)))
			}
		}
	}

	assertNote("all started", map[string]bool{"half": true, "whole": true, "gone": true}, map[string]bool{"half": true, "gone": true})
	if err := note.DropFinished(); err != nil {
		t.Fatal(err)
	}
	assertNote("after the first look", map[string]bool{"half": true}, map[string]bool{"half": true})
	if err := errors.Join(os.RemoveAll(folderOf("half")), note.DropFinished(), note.DropFinished()); err != nil {
		t.Fatal(err)
	}
	assertNote("after the last one", nil, nil)
	if _, err := os.Stat(note.path); !os.IsNotExist(err) {
		t.Fatalf("the note is still there: %v", err)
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
