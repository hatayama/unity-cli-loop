package editorlog

import (
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"
)

const (
	requestLine  = "[ScriptCompilation] Requested script compilation because: AssetDatabase observed changes in script compilation related files"
	failedLine   = "*** Tundra build failed (1.78 seconds), 320 items updated, 784 evaluated"
	successLine  = "*** Tundra build success (0.17 seconds), 0 items updated, 618 evaluated"
	loadedLine   = "[Project] Loading completed in 10.481 seconds"
	packageErr   = "Packages/com.example.input/Input.cs(2,44): error CS0246: The type or namespace name 'Missing' could not be found"
	safeModeLine = "Safe Mode: Only loading a subset of assemblies"
	projectErr   = "Assets/Player.cs(7,9): error CS0103: The name 'speed' does not exist in the current context"
)

func readLines(t *testing.T, lineEnd string, lines ...string) Progress {
	t.Helper()
	path := filepath.Join(t.TempDir(), "Editor.log")
	if err := os.WriteFile(path, []byte(strings.Join(lines, lineEnd)+lineEnd), 0o600); err != nil {
		t.Fatal(err)
	}
	progress, err := ReadProgress(path)
	if err != nil {
		t.Fatal(err)
	}
	return progress
}

// Verifies the errors of a failed compile are read once each and in the order of the log, although Unity writes every
// error several times, and that they are still there after the project finished loading. Windows line ends included.
func TestReadProgressListsTheErrorsOfTheLastCompileOnce(t *testing.T) {
	for name, lineEnd := range map[string]string{"macOS and Linux": "\n", "Windows": "\r\n"} {
		t.Run(name, func(t *testing.T) {
			progress := readLines(t, lineEnd,
				requestLine,
				packageErr,
				projectErr,
				failedLine,
				"## Script Compilation Error for: Csc Library/Bee/artifacts/200b0aE.dag/Example.Input.dll (+2 others)",
				packageErr,
				packageErr,
				loadedLine,
			)

			if !progress.ProjectLoaded || progress.Compiling || !slices.Equal(progress.CompileErrors, []string{packageErr, projectErr}) {
				t.Fatalf("progress = %+v", progress)
			}
		})
	}
}

// Verifies only the last compile counts: errors it no longer has are gone, whether it failed for another reason or succeeded.
func TestReadProgressForgetsTheErrorsOfAnEarlierCompile(t *testing.T) {
	for name, testCase := range map[string]struct {
		secondCompile []string
		want          []string
	}{
		"fails for another reason": {secondCompile: []string{projectErr, failedLine}, want: []string{projectErr}},
		"succeeds":                 {secondCompile: []string{successLine}},
	} {
		t.Run(name, func(t *testing.T) {
			lines := append([]string{requestLine, packageErr, failedLine, packageErr, requestLine}, testCase.secondCompile...)

			progress := readLines(t, "\n", lines...)

			if progress.Compiling || !slices.Equal(progress.CompileErrors, testCase.want) {
				t.Fatalf("progress = %+v, want errors %q", progress, testCase.want)
			}
		})
	}
}

// Verifies a compile that was asked for and has no result yet is reported as running, also after the project was loaded.
func TestReadProgressSeesACompileWithoutAResult(t *testing.T) {
	progress := readLines(t, "\n", requestLine, packageErr, failedLine, loadedLine, requestLine)

	if !progress.Compiling || !progress.ProjectLoaded {
		t.Fatalf("progress = %+v, want a running compile in a loaded project", progress)
	}
}

// Verifies Safe Mode counts from the line Unity writes on entering it, through more failed compiles, until Unity leaves
// it: by itself once everything compiles, or because someone chose to leave it with the errors.
func TestReadProgressSeesSafeMode(t *testing.T) {
	for name, testCase := range map[string]struct {
		after []string
		want  bool
	}{
		"entered":                {want: true},
		"another failed compile": {after: []string{requestLine, projectErr, failedLine}, want: true},
		"everything compiles":    {after: []string{requestLine, successLine}},
		"left with the errors": {
			after: []string{"[ScriptCompilation] Requested script compilation because: Exiting safe mode", projectErr, failedLine},
		},
	} {
		t.Run(name, func(t *testing.T) {
			lines := append([]string{projectErr, failedLine, safeModeLine, loadedLine}, testCase.after...)

			if progress := readLines(t, "\n", lines...); progress.InSafeMode != testCase.want {
				t.Fatalf("progress = %+v, want Safe Mode %v", progress, testCase.want)
			}
		})
	}
}

// Verifies the errors with which Unity refuses to begin a compile are read too, and end it, because no result follows them.
func TestReadProgressSeesACompileThatUnityRefusesToBegin(t *testing.T) {
	for name, refusal := range map[string][]string{
		"two assembly definitions with one name": {
			"Assembly with name 'Example' already exists (Assets/One/Example.asmdef)",
			"Assembly with name 'Example' already exists (Assets/Two/Example.asmdef)",
		},
		"a broken assembly definition reference": {"JSON parse error: Missing a name for object member. (Assets/One/Example.asmref)"},
		"assemblies that need each other": {
			"One or more cyclic dependencies detected between assemblies: Assets/One/One.asmdef, Assets/Two/Two.asmdef",
		},
	} {
		t.Run(name, func(t *testing.T) {
			lines := append([]string{requestLine, packageErr, failedLine, loadedLine, requestLine}, refusal...)

			progress := readLines(t, "\r\n", append(lines, refusal...)...)

			if progress.Compiling || !slices.Equal(progress.CompileErrors, refusal) {
				t.Fatalf("progress = %+v, want the errors %q", progress, refusal)
			}
		})
	}
}

// Verifies a request from before the project was loaded is not a running compile afterwards. Unity compiles on the spot
// while it opens a project, so one without a result was refused for a reason that this reader does not know.
func TestReadProgressEndsARequestOnceTheProjectIsLoaded(t *testing.T) {
	progress := readLines(t, "\n", requestLine, "Unity gives another reason here", loadedLine)

	if progress.Compiling || !progress.ProjectLoaded {
		t.Fatalf("progress = %+v, want a loaded project without a running compile", progress)
	}
}

// Verifies the forms in which the compiler and its analyzers write an error are recognized, and that warnings and other
// text with the word error are not.
func TestReadProgressTellsCompileErrorsFromOtherLines(t *testing.T) {
	withoutPlace := "error CS0006: Metadata file 'Library/Example.dll' could not be found"
	analyzer := "Assets/Player.cs(3,1): error ABC1234: Use a method instead"
	windowsPath := `Assets\Scripts\Player.cs(3,1): error CS1002: ; expected`

	progress := readLines(t, "\n",
		requestLine,
		"Assets/Player.cs(1,1): warning CS0168: The variable 'error CS' is declared but never used",
		"An error occurred while resolving packages:",
		withoutPlace,
		analyzer,
		windowsPath,
		failedLine,
	)

	if want := []string{withoutPlace, analyzer, windowsPath}; !slices.Equal(progress.CompileErrors, want) {
		t.Fatalf("errors = %q, want %q", progress.CompileErrors, want)
	}
}

// Verifies a line longer than the read buffer neither ends the reading nor hides the lines after it.
func TestReadProgressReadsPastVeryLongLines(t *testing.T) {
	progress := readLines(t, "\n", strings.Repeat("x", 300_000), requestLine, packageErr, failedLine, loadedLine)

	if !progress.ProjectLoaded || !slices.Equal(progress.CompileErrors, []string{packageErr}) {
		t.Fatalf("progress = %+v", progress)
	}
}

// Verifies an Editor that has only begun to start shows no progress, and that a missing log is an error.
func TestReadProgressOfAYoungOrMissingLog(t *testing.T) {
	young := readLines(t, "\n", "COMMAND LINE ARGUMENTS:", requestLine, successLine)
	if young.ProjectLoaded || young.Compiling || len(young.CompileErrors) != 0 {
		t.Fatalf("progress = %+v, want none", young)
	}

	if _, err := ReadProgress(filepath.Join(t.TempDir(), "Editor.log")); err == nil {
		t.Fatal("a missing log gave no error")
	}
}
