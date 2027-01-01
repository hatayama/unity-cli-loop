package editorinstall

import (
	"errors"
	"io"
	"io/fs"
	"os"
	"path/filepath"
	"slices"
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
		"installer just started": {files: map[string]string{folder + `\Editor\Data\first`: "", unfinishedTestNote: folder}, wantUnfinished: true},
		"deleted by the user":    {files: map[string]string{unfinishedTestNote: folder}},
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
			if testCase.isFound {
				return
			}
			for _, err := range []error{err, newestErr} {
				var notFound NotFoundError
				if !errors.As(err, &notFound) || notFound.IsUnfinished != testCase.wantUnfinished || notFound.IsUnfinished && notFound.Version != testVersion {
					t.Fatalf("got %+v from %v", notFound, err)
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

func TestFindTrustsNoEditorWhileTheNoteCannotBeRead(t *testing.T) {
	// Verifies that a note which is there and cannot be read does not make half an Editor look complete, and that it
	// neither hides one that has all of its files nor invents one where there is nothing.
	files := map[string]string{unfinishedTestEditor: ""}
	fake := fakeMachine("windows", files)
	open := fake.open
	fake.open = func(path string) (io.ReadCloser, error) {
		if strings.HasSuffix(path, "installer-started") {
			return nil, fs.ErrPermission
		}
		return open(path)
	}

	_, err := fake.find(testVersion)
	_, missingErr := fake.find("2022.3.2f1")
	files[strings.Replace(unfinishedTestEditor, "Unity.exe", "Uninstall.exe", 1)] = ""
	found, completeErr := fake.find(testVersion)

	var half, missing NotFoundError
	if !errors.As(err, &half) || !half.IsUnfinished || completeErr != nil || found != unfinishedTestEditor {
		t.Fatalf("got %v, and for the complete one %q, %v", err, found, completeErr)
	}
	if !errors.As(missingErr, &missing) || missing.IsUnfinished {
		t.Fatalf("got %+v for a version that is not there", missing)
	}
}

func TestInstallerNoteKeepsWhatItCannotRead(t *testing.T) {
	// Verifies that a note whose content is not known is neither changed nor deleted.
	folder := t.TempDir()
	// A folder in its place can be opened, but not read.
	path := filepath.Join(folder, "installer-started")
	if err := os.Mkdir(path, 0o755); err != nil {
		t.Fatal(err)
	}
	note := NoteIn(folder)

	if note.Add("editor") == nil || note.DropFinished() == nil {
		t.Error("no error")
	}
	if _, err := os.Stat(path); err != nil {
		t.Error(err)
	}
}

func TestInstallerNoteLosesNothingWhenItCannotBeWritten(t *testing.T) {
	// Verifies that a change of the note that does not succeed leaves what it said before.
	folder := t.TempDir()
	note := NoteIn(folder)
	// A folder where the next note is put together.
	if err := errors.Join(note.Add("first"), os.Mkdir(filepath.Join(folder, "installer-started.new"), 0o755)); err != nil {
		t.Fatal(err)
	}

	err := note.Add("second")

	if err == nil || !note.Names(filepath.Join("first", "Editor", "Unity.exe")) {
		t.Fatalf("got %v, and the first one is named: %t", err, note.Names(filepath.Join("first", "Editor", "Unity.exe")))
	}
}

func TestInstallerNoteRemembersEachEditorUntilItIsComplete(t *testing.T) {
	// Verifies with real files that the note tells the Editors of one version in several folders apart, and that it forgets
	// those which are complete, but not one that is missing: that can be on a disk which comes back with half an Editor.
	// The note goes away with the last one.
	root := t.TempDir()
	folderOf := func(name string) string { return filepath.Join(root, name) }
	executableOf := func(name string) string { return filepath.Join(root, name, "Editor", "Unity.exe") }
	write := func(files ...string) {
		t.Helper()
		for _, file := range files {
			if err := errors.Join(os.MkdirAll(filepath.Dir(file), 0o755), os.WriteFile(file, nil, 0o644)); err != nil {
				t.Fatal(err)
			}
		}
	}
	write(executableOf("half"), executableOf("whole"), filepath.Join(folderOf("whole"), "Editor", "Uninstall.exe"))
	note := NoteIn(root)
	for _, name := range []string{"half", "whole", "missing", "half"} {
		if err := note.Add(folderOf(name)); err != nil {
			t.Fatal(err)
		}
	}
	assertNote := func(when string, wantNamed []string, wantUnfinished []string) {
		t.Helper()
		unfinished := []string{}
		for _, name := range []string{"half", "whole", "missing", "other"} {
			if note.Names(executableOf(name)) != slices.Contains(wantNamed, name) || note.IsUnfinished(executableOf(name)) != slices.Contains(wantUnfinished, name) {
				t.Errorf("%s, %s: named %t, unfinished %t", when, name, note.Names(executableOf(name)), note.IsUnfinished(executableOf(name)))
			}
			if slices.Contains(wantUnfinished, name) {
				unfinished = append(unfinished, folderOf(name))
			}
		}
		if got := note.Unfinished(); !slices.Equal(got, unfinished) {
			t.Errorf("%s: %q are unfinished, want %q", when, got, unfinished)
		}
	}

	assertNote("all started", []string{"half", "whole", "missing"}, []string{"half"})
	if err := note.DropFinished(); err != nil {
		t.Fatal(err)
	}
	assertNote("after the first look", []string{"half", "missing"}, []string{"half"})
	write(executableOf("missing"))
	assertNote("with the disk of the missing one", []string{"half", "missing"}, []string{"half", "missing"})
	if err := errors.Join(note.Drop(folderOf("half")), note.Drop(folderOf("missing")), note.Drop(folderOf("missing"))); err != nil {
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
