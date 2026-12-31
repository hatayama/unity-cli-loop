package projectcreate

import (
	"context"
	"errors"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"slices"
	"strings"
	"testing"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
)

const fakeUnityVariable = "ULOOP_TEST_FAKE_UNITY"

// TestMain lets the test program stand in for Unity, so that the tests start a real process on every platform.
func TestMain(m *testing.M) {
	if behavior := os.Getenv(fakeUnityVariable); behavior != "" {
		os.Exit(runFakeUnity(behavior, os.Args[1:]))
	}
	os.Exit(m.Run())
}

func runFakeUnity(behavior string, args []string) int {
	valueOf := func(option string) string { return args[slices.Index(args, option)+1] }
	folder := valueOf("-createProject")
	write := func(path string, content string) {
		path = filepath.Join(folder, filepath.FromSlash(path))
		if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
			panic(err)
		}
		if err := os.WriteFile(path, []byte(content), 0o644); err != nil {
			panic(err)
		}
	}
	log := func(line string) {
		if err := os.WriteFile(valueOf("-logFile"), []byte(line+"\n"), 0o644); err != nil {
			panic(err)
		}
	}
	switch behavior {
	case "creates":
		write("ProjectSettings/ProjectVersion.txt", "m_EditorVersion: 6000.0.1f1\n")
		write("Packages/manifest.json", "{}")
		write("Assets/arguments.txt", strings.Join(args, "\n"))
		return 0
	case "ends without a project":
		log("nothing to do")
		return 0
	case "has no license":
		log("No valid Unity Editor license found. Please activate your license.")
		return 1
	case "fails at the end":
		write("ProjectSettings/ProjectVersion.txt", "m_EditorVersion: 6000.0.1f1\n")
		write("Packages/manifest.json", "{}")
		log("Aborting batchmode due to failure")
		return 1
	case "refuses the template":
		write("Temp/leftover", "")
		log("Cancelling DisplayDialog: Error Failed to resolve project template")
		return 1
	default:
		write("Assets/started.txt", "")
		time.Sleep(time.Minute)
		return 0
	}
}

func requestFor(folder string, behavior string) Request {
	return Request{
		Folder:     folder,
		EditorPath: os.Args[0],
		Template:   filepath.Join("templates", "3d.tgz"),
		NewCommand: func(editorPath string, args []string) *exec.Cmd {
			command := exec.Command(editorPath, args...)
			command.Env = append(os.Environ(), fakeUnityVariable+"="+behavior)
			return command
		},
		EndEditor: endProcess,
	}
}

func endProcess(pid int) error {
	process, err := os.FindProcess(pid)
	if err != nil {
		return err
	}
	return process.Kill()
}

// useTemporaryLogFolder makes the logs of the Editor go to a folder of the test, and returns that folder.
func useTemporaryLogFolder(t *testing.T) string {
	t.Helper()
	folder := t.TempDir()
	for _, variable := range []string{"TMPDIR", "TMP", "TEMP"} {
		t.Setenv(variable, folder)
	}
	return folder
}

func TestCreateMakesTheProjectAndLeavesNoLog(t *testing.T) {
	// Verifies that Unity gets the folder and the template, without a window and with an end, that Git is told what to
	// ignore, and that the log of a run that went well is gone.
	logs := useTemporaryLogFolder(t)
	folder := filepath.Join(t.TempDir(), "new parent", "game")

	if err := Create(context.Background(), requestFor(folder, "creates")); err != nil {
		t.Fatalf("Create failed: %v", err)
	}

	arguments := strings.Split(readFile(t, filepath.Join(folder, "Assets", "arguments.txt")), "\n")
	want := []string{"-batchmode", "-quit", "-createProject", folder, "-cloneFromTemplate", filepath.Join("templates", "3d.tgz"), "-logFile"}
	if !slices.Equal(arguments[:len(want)], want) || slices.Contains(arguments, "-nographics") {
		t.Fatalf("Unity got %q", arguments)
	}
	ignored := strings.Split(readFile(t, filepath.Join(folder, ".gitignore")), "\n")
	for _, line := range []string{"/[Ll]ibrary/", "/.uloop/*", "*.csproj"} {
		if !slices.Contains(ignored, line) {
			t.Fatalf(".gitignore does not have %q:\n%s", line, strings.Join(ignored, "\n"))
		}
	}
	if left := namesIn(t, logs); len(left) != 0 {
		t.Fatalf("the log was left behind: %q", left)
	}
}

func TestCreateRunsWithoutGraphicsWhereThereIsNoDisplay(t *testing.T) {
	// Verifies that the switch a machine without a display needs reaches Unity.
	useTemporaryLogFolder(t)
	folder := filepath.Join(t.TempDir(), "game")
	request := requestFor(folder, "creates")
	request.WithoutGraphics = true

	if err := Create(context.Background(), request); err != nil {
		t.Fatalf("Create failed: %v", err)
	}

	if arguments := readFile(t, filepath.Join(folder, "Assets", "arguments.txt")); !strings.Contains(arguments, "-nographics") {
		t.Fatalf("Unity got %q", arguments)
	}
}

func TestCreateAcceptsAFolderThatOnlyHoldsAFreshRepository(t *testing.T) {
	// Verifies that a repository without a project is no obstacle, and that its ignore file stays as it is.
	useTemporaryLogFolder(t)
	folder := t.TempDir()
	for _, name := range []string{".git/HEAD", "README.md", "LICENSE"} {
		writeFile(t, filepath.Join(folder, filepath.FromSlash(name)), "")
	}
	writeFile(t, filepath.Join(folder, ".gitignore"), "mine\n")

	if err := Create(context.Background(), requestFor(folder, "creates")); err != nil {
		t.Fatalf("Create failed: %v", err)
	}

	if content := readFile(t, filepath.Join(folder, ".gitignore")); content != "mine\n" {
		t.Fatalf(".gitignore was changed to %q", content)
	}
}

func TestCreateRefusesAFolderInUse(t *testing.T) {
	// Verifies that a folder with other content, and a path that is a file, are refused before Unity is started. A
	// folder that is only named like a readme can hold work, and Unity empties a folder named Temp.
	useTemporaryLogFolder(t)
	inUse := t.TempDir()
	writeFile(t, filepath.Join(inUse, "Assets", "Player.cs"), "")
	backup := t.TempDir()
	writeFile(t, filepath.Join(backup, "README-backup", "notes.txt"), "")
	temporary := t.TempDir()
	writeFile(t, filepath.Join(temporary, "Temp", "notes.txt"), "")
	file := filepath.Join(t.TempDir(), "game")
	writeFile(t, file, "")
	for name, target := range map[string]string{
		"folder with a project": inUse, "folder named like a readme": backup, "folder named Temp": temporary, "file": file,
	} {
		t.Run(name, func(t *testing.T) {
			err := Create(context.Background(), requestFor(target, "creates"))

			var refused FolderInUseError
			if !errors.As(err, &refused) || refused.Folder != target {
				t.Fatalf("got %v, want a FolderInUseError for %s", err, target)
			}
			if checkErr := CheckFolder(target); !errors.As(checkErr, &refused) {
				t.Fatalf("CheckFolder says %v", checkErr)
			}
			action := refused.ToCLIError(clierrors.ErrorContext{}).NextActions[0]
			if mentionsDeleting := strings.Contains(action, "delete"); mentionsDeleting != (name != "file") {
				t.Fatalf("the action does not fit a %s: %q", name, action)
			}
		})
	}
	if names := namesIn(t, inUse); !slices.Equal(names, []string{"Assets"}) {
		t.Fatalf("the folder was changed: %q", names)
	}
}

func TestCreateReportsWhatUnitySaid(t *testing.T) {
	// Verifies that a run without a project is an error whatever Unity's exit code says, that it shows the end of the
	// log and keeps it, and that a missing license is named with the way to get one.
	cases := map[string]struct {
		behavior   string
		wantLog    string
		wantAction string
	}{
		"exit code 0":     {"ends without a project", "nothing to do", "EditorLog"},
		"missing license": {"has no license", "No valid Unity Editor license", "sign in to Unity Hub"},
		"other failure":   {"refuses the template", "Failed to resolve project template", "EditorLog"},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			logs := useTemporaryLogFolder(t)
			folder := filepath.Join(t.TempDir(), "game")

			err := Create(context.Background(), requestFor(folder, testCase.behavior))

			var failed UnityFailedError
			if !errors.As(err, &failed) {
				t.Fatalf("got %v, want a UnityFailedError", err)
			}
			if filepath.Dir(failed.LogPath) != filepath.Clean(logs) || !strings.Contains(readFile(t, failed.LogPath), testCase.wantLog) {
				t.Fatalf("the log at %s is not the one Unity wrote", failed.LogPath)
			}
			shown := failed.ToCLIError(clierrors.ErrorContext{Command: "create-project"})
			lines, _ := shown.Details["EditorLogLastLines"].([]string)
			if !strings.Contains(strings.Join(lines, "\n"), testCase.wantLog) {
				t.Fatalf("details %v do not show %q", shown.Details, testCase.wantLog)
			}
			if !strings.Contains(strings.Join(shown.NextActions, "\n"), testCase.wantAction) {
				t.Fatalf("next actions %q do not say %q", shown.NextActions, testCase.wantAction)
			}
			if left := namesIn(t, folder); len(left) != 0 {
				t.Fatalf("%q was left in the way of a second attempt", left)
			}
			if last := shown.NextActions[len(shown.NextActions)-1]; last != "Run the same command again." {
				t.Fatalf("the last action is %q", last)
			}
		})
	}
}

func TestCreateFailsWhenUnityFailsAfterItMadeTheProject(t *testing.T) {
	// Verifies that Unity's exit code counts also when the files of a project are there, because Unity can have stopped
	// in the middle of them.
	useTemporaryLogFolder(t)
	folder := filepath.Join(t.TempDir(), "game")

	err := Create(context.Background(), requestFor(folder, "fails at the end"))

	var failed UnityFailedError
	if !errors.As(err, &failed) || !strings.Contains(readFile(t, failed.LogPath), "Aborting batchmode") {
		t.Fatalf("got %v, want a UnityFailedError with the log", err)
	}
	shown := failed.ToCLIError(clierrors.ErrorContext{Command: "create-project"})
	if last := shown.NextActions[len(shown.NextActions)-1]; last != deletionAdvice(folder, "Packages", "ProjectSettings") {
		t.Fatalf("the last action %q does not say what is in the way of a second attempt", last)
	}
}

func TestCreateNeverAsksToDeleteWhatWasThereBefore(t *testing.T) {
	// Verifies that after an attempt in a folder that was there before only what Unity made is to be deleted, by name, and
	// that the rest is untouched: the folder can be a repository with its history, or the current folder of the caller.
	attempts := map[string]struct {
		behavior string
		made     []string
	}{
		"interrupted": {"hangs", []string{"Assets"}},
		"failed":      {"fails at the end", []string{"Packages", "ProjectSettings"}},
	}
	folders := map[string][]string{
		"empty folder":              {},
		"repository":                {".git", "README.md"},
		"repository with an ignore": {".git", ".gitignore", "README.md"},
	}
	for attemptName, attempt := range attempts {
		for folderName, before := range folders {
			t.Run(attemptName+" in "+folderName, func(t *testing.T) {
				useTemporaryLogFolder(t)
				folder := t.TempDir()
				for _, name := range before {
					writeFile(t, filepath.Join(folder, name), "mine")
				}

				err := Create(cancelledOnceUnityHasStarted(folder), requestFor(folder, attempt.behavior))

				shown := clierrors.ClassifyError(err, clierrors.ErrorContext{Command: "create-project"})
				advice := shown.NextActions[len(shown.NextActions)-1]
				if advice != deletionAdvice(folder, attempt.made...) {
					t.Fatalf("the last action is %q", advice)
				}
				if others := strings.Join(shown.NextActions[:len(shown.NextActions)-1], "\n"); strings.Contains(strings.ToLower(others), "delete") {
					t.Fatalf("another action is about deleting too: %q", others)
				}
				want := slices.Sorted(slices.Values(append(slices.Clone(before), attempt.made...)))
				if left := namesIn(t, folder); !slices.Equal(left, want) {
					t.Fatalf("the folder holds %q, want %q", left, want)
				}
				for _, name := range before {
					if content := readFile(t, filepath.Join(folder, name)); content != "mine" {
						t.Fatalf("%s was changed to %q", name, content)
					}
				}
			})
		}
	}
}

func TestCreateStartsNoUnityWhereItCannotWrite(t *testing.T) {
	// Verifies that a place where nothing can be written is noticed before Unity is started, and that no log stays.
	if runtime.GOOS == "windows" || os.Geteuid() == 0 {
		t.Skip("a folder cannot be closed to this user with file permissions")
	}
	logs := useTemporaryLogFolder(t)
	parent := t.TempDir()
	if err := os.Chmod(parent, 0o555); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _ = os.Chmod(parent, 0o755) })
	request := requestFor(filepath.Join(parent, "game"), "creates")
	request.NewCommand = func(string, []string) *exec.Cmd {
		t.Error("Unity was started")
		return exec.Command(os.Args[0], "-test.run=^$")
	}

	if err := Create(context.Background(), request); err == nil {
		t.Fatal("no error")
	}
	if left := namesIn(t, logs); len(left) != 0 {
		t.Fatalf("the log was left behind: %q", left)
	}
}

func TestCreateLeavesNothingWhenItCannotEvenStart(t *testing.T) {
	// Verifies that a failure before Unity is started leaves the folder as it was, so without a new ignore file.
	folder := t.TempDir()
	missing := filepath.Join(folder, "missing")
	for _, variable := range []string{"TMPDIR", "TMP", "TEMP"} {
		t.Setenv(variable, missing)
	}

	if err := Create(context.Background(), requestFor(folder, "creates")); err == nil {
		t.Fatal("no error")
	}
	if left := namesIn(t, folder); len(left) != 0 {
		t.Fatalf("%q was left behind", left)
	}
}

// cancelledOnceUnityHasStarted returns a context that ends when the Unity that hangs has begun with the project.
func cancelledOnceUnityHasStarted(folder string) context.Context {
	ctx, cancel := context.WithCancel(context.Background())
	go func() {
		defer cancel()
		for deadline := time.Now().Add(time.Minute); time.Now().Before(deadline); time.Sleep(10 * time.Millisecond) {
			if _, err := os.Stat(filepath.Join(folder, "Assets", "started.txt")); err == nil {
				return
			}
		}
	}()
	return ctx
}

func TestCreateStopsUnityWhenItIsCancelled(t *testing.T) {
	// Verifies that a cancelled run ends Unity and comes back at once instead of waiting for it, leaves no log, and says
	// that the unfinished project is in the way of the next attempt.
	logs := useTemporaryLogFolder(t)
	folder := filepath.Join(t.TempDir(), "game")
	startedAt := time.Now()
	request := requestFor(folder, "hangs")
	endedCount := 0
	request.EndEditor = func(pid int) error {
		endedCount++
		return endProcess(pid)
	}

	err := Create(cancelledOnceUnityHasStarted(folder), request)

	if !errors.Is(err, context.Canceled) {
		t.Fatalf("got %v, want context.Canceled", err)
	}
	if elapsed := time.Since(startedAt); elapsed > 30*time.Second {
		t.Fatalf("it took %s", elapsed)
	}
	if endedCount != 1 {
		t.Fatalf("the Editor was ended %d times the way the caller asked for", endedCount)
	}
	if left := namesIn(t, logs); len(left) != 0 {
		t.Fatalf("the log was left behind: %q", left)
	}
	shown := clierrors.ClassifyError(err, clierrors.ErrorContext{Command: "create-project"})
	if shown.ErrorCode != "INTERRUPTED" || shown.NextActions[0] != deletionAdvice(folder, "Assets") {
		t.Fatalf("got %+v", shown)
	}
}

// deletionAdvice is the whole sentence about what is in the way of a second attempt. Why all of it is compared: a word
// more or less can turn it into advice to delete what the user needs.
func deletionAdvice(folder string, names ...string) string {
	return "Run the same command again after you have deleted what the unfinished attempt left in " + folder +
		", and nothing else there: " + strings.Join(names, ", ")
}

func readFile(t *testing.T, path string) string {
	t.Helper()
	content, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	return string(content)
}

func writeFile(t *testing.T, path string, content string) {
	t.Helper()
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(path, []byte(content), 0o644); err != nil {
		t.Fatal(err)
	}
}

func namesIn(t *testing.T, folder string) []string {
	t.Helper()
	entries, err := os.ReadDir(folder)
	if err != nil {
		t.Fatal(err)
	}
	names := []string{}
	for _, entry := range entries {
		names = append(names, entry.Name())
	}
	return names
}
