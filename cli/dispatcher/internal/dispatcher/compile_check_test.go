package dispatcher

import (
	"bytes"
	"context"
	"path/filepath"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/project"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/compilecheck"
)

// Verifies that compile-check defaults to the changed-assembly scope and the global project path.
func TestParseCompileCheckOptionsDefaultsToTheChangedScope(t *testing.T) {
	options, err := parseCompileCheckOptions(nil, "/projects/sample")
	if err != nil {
		t.Fatalf("unexpected error: %v", err)
	}
	if options.all {
		t.Fatalf("expected the changed scope, got --all")
	}
	if options.full {
		t.Fatalf("expected the changed-files check to be on by default, got --full")
	}
	if options.projectPath != "/projects/sample" {
		t.Fatalf("expected the global project path, got %q", options.projectPath)
	}
	if options.maxDepth != project.DefaultProjectSearchDepth {
		t.Fatalf("expected the default search depth, got %d", options.maxDepth)
	}
	if options.jobs != 0 {
		t.Fatalf("expected the compiler default to decide the job count, got %d", options.jobs)
	}
}

// Verifies that every supported option is read, in both the spaced and the equals form.
func TestParseCompileCheckOptionsReadsEverySupportedOption(t *testing.T) {
	options, err := parseCompileCheckOptions(
		[]string{"--all", "--editor-version", "6000.0.1f1", "--max-depth=-1", "--jobs", "4"}, "")
	if err != nil {
		t.Fatalf("unexpected error: %v", err)
	}
	if !options.all {
		t.Fatalf("expected --all to be read")
	}
	if options.editorVersion != "6000.0.1f1" {
		t.Fatalf("expected the requested Editor version, got %q", options.editorVersion)
	}
	if options.maxDepth != -1 {
		t.Fatalf("expected an unlimited search depth, got %d", options.maxDepth)
	}
	if options.jobs != 4 {
		t.Fatalf("expected the requested job count, got %d", options.jobs)
	}
}

// Verifies that a job count below one is rejected, since it would compile nothing.
func TestParseCompileCheckOptionsRejectsAJobCountBelowOne(t *testing.T) {
	_, err := parseCompileCheckOptions([]string{"--jobs", "0"}, "")
	if err == nil {
		t.Fatalf("expected a job count below one to be rejected")
	}
	if !strings.Contains(err.Error(), compileCheckJobsFlag) {
		t.Fatalf("expected the rejected option to be named, got %q", err.Error())
	}
}

// Verifies that a job count that is not a number is rejected instead of silently becoming zero.
func TestParseCompileCheckOptionsRejectsANonNumericJobCount(t *testing.T) {
	_, err := parseCompileCheckOptions([]string{"--jobs=many"}, "")
	if err == nil {
		t.Fatalf("expected a non-numeric job count to be rejected")
	}
}

// Verifies that an option compile-check does not accept is rejected instead of ignored.
func TestParseCompileCheckOptionsRejectsAnUnknownOption(t *testing.T) {
	_, err := parseCompileCheckOptions([]string{"--restart"}, "")
	if err == nil {
		t.Fatalf("expected an unknown option to be rejected")
	}
	if !strings.Contains(err.Error(), "--restart") {
		t.Fatalf("expected the rejected option to be named, got %q", err.Error())
	}
}

// Verifies that a depth that is not an integer at or above -1 is rejected.
func TestParseCompileCheckOptionsRejectsAnInvalidMaxDepth(t *testing.T) {
	_, err := parseCompileCheckOptions([]string{"--max-depth", "-2"}, "")
	if err == nil {
		t.Fatalf("expected an out-of-range depth to be rejected")
	}
}

// Verifies that another command's arguments are left for the handler that owns them.
func TestTryHandleCompileCheckRequestIgnoresAnotherCommand(t *testing.T) {
	stdout := bytes.Buffer{}
	stderr := bytes.Buffer{}
	handled, exitCode := tryHandleCompileCheckRequest(
		context.Background(), []string{"launch"}, "/start", "", &stdout, &stderr)
	if handled || exitCode != 0 {
		t.Fatalf("expected the request to pass through, got handled=%v exitCode=%d", handled, exitCode)
	}
	if stdout.Len() != 0 || stderr.Len() != 0 {
		t.Fatalf("expected no output, got %q %q", stdout.String(), stderr.String())
	}
}

// Verifies that --help documents the command without compiling anything.
func TestTryHandleCompileCheckRequestPrintsHelp(t *testing.T) {
	stdout := bytes.Buffer{}
	stderr := bytes.Buffer{}
	handled, exitCode := tryHandleCompileCheckRequest(
		context.Background(), []string{"compile-check", "--help"}, "/start", "", &stdout, &stderr)
	if !handled || exitCode != 0 {
		t.Fatalf("expected help to be handled, got handled=%v exitCode=%d", handled, exitCode)
	}
	for _, expected := range []string{"uloop compile-check", "--all", "without contacting the Unity Editor"} {
		if !strings.Contains(stdout.String(), expected) {
			t.Fatalf("expected the help to mention %q, got %q", expected, stdout.String())
		}
	}
}

// Verifies that a clean run reports success and names every assembly it compiled.
func TestBuildCompileCheckResponseReportsACleanRun(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234Dbg.dag",
		Units: []compilecheck.UnitResult{
			{Assembly: "A", Succeeded: true},
			{Assembly: "B", Succeeded: true},
		},
		Skipped: 3,
	}, "/projects/sample")

	if !response.Success || response.ErrorCount != 0 {
		t.Fatalf("expected a clean run, got %+v", response)
	}
	if len(response.Errors) != 0 || len(response.Warnings) != 0 {
		t.Fatalf("expected empty diagnostic lists, got %+v", response)
	}
	if strings.Join(response.CompiledAssemblies, ",") != "A,B" {
		t.Fatalf("expected both assemblies, got %v", response.CompiledAssemblies)
	}
	if response.ResponseFileSet != "1234Dbg.dag" {
		t.Fatalf("expected the dag name, got %q", response.ResponseFileSet)
	}
	if response.SkippedAssemblies != 3 {
		t.Fatalf("expected the skipped count to carry over, got %d", response.SkippedAssemblies)
	}
}

// Verifies that errors and warnings are split, counted, and attributed to their assembly.
func TestBuildCompileCheckResponseSplitsErrorsFromWarnings(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag",
		Units: []compilecheck.UnitResult{{
			Assembly: "A",
			Diagnostics: []compilecheck.Diagnostic{
				{Severity: "error", Code: "CS0029", Message: "cannot convert", File: "Assets/A.cs", Line: 4, Column: 9},
				{Severity: "warning", Code: "CS0168", Message: "unused variable", File: "Assets/A.cs", Line: 7, Column: 2},
			},
		}},
	}, "/projects/sample")

	if response.Success || response.ErrorCount != 1 || response.WarningCount != 1 {
		t.Fatalf("expected one error and one warning, got %+v", response)
	}
	issue := response.Errors[0]
	if issue.Message != "CS0029: cannot convert" || issue.Assembly != "A" || issue.Line != 4 || issue.Column != 9 {
		t.Fatalf("unexpected error issue: %+v", issue)
	}
	if response.Warnings[0].Code != "CS0168" {
		t.Fatalf("unexpected warning issue: %+v", response.Warnings[0])
	}
}

// Verifies that a compiler failure with no error diagnostic still fails the run.
func TestBuildCompileCheckResponseFailsOnUnexplainedCompilerOutput(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag",
		Units: []compilecheck.UnitResult{
			{Assembly: "A", RawOutput: "csc exited with code 1 without reporting an error diagnostic:"},
		},
	}, "/projects/sample")

	if response.Success || response.ErrorCount != 1 {
		t.Fatalf("expected the unexplained failure to fail the run, got %+v", response)
	}
	if response.Errors[0].Assembly != "A" {
		t.Fatalf("expected the failure to name its assembly, got %+v", response.Errors[0])
	}
}

// Verifies that a run with nothing to compile says so instead of reporting an empty success.
func TestBuildCompileCheckResponseReportsAnUnchangedProject(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag", Skipped: 12,
	}, "/projects/sample")

	if !response.Success {
		t.Fatalf("expected an unchanged project to succeed, got %+v", response)
	}
	if response.Message != compileCheckNoChangeMessage {
		t.Fatalf("expected the no-change message, got %q", response.Message)
	}
}

// Verifies that a run without errors still reports how many warnings it found, so a clean summary
// line does not hide diagnostics the caller only sees in the full payload.
func TestBuildCompileCheckResponseCountsWarningsOnASuccessfulRun(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag",
		Units: []compilecheck.UnitResult{{
			Assembly:  "A",
			Succeeded: true,
			Diagnostics: []compilecheck.Diagnostic{
				{Severity: "warning", Code: "CS0168", Message: "unused variable", File: "Assets/A.cs"},
			},
		}},
	}, "/projects/sample")

	if !response.Success || response.WarningCount != 1 {
		t.Fatalf("expected a clean run with one warning, got %+v", response)
	}
	if response.Message != "Compiled 1 assembly with 0 errors and 1 warning." {
		t.Fatalf("the summary should report the warning count, got %q", response.Message)
	}
}

// Verifies that a unit this run replayed is named as reused rather than compiled, so the two
// counts in the summary keep their separate meanings.
func TestBuildCompileCheckResponseNamesReusedAssembliesApart(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag",
		Units: []compilecheck.UnitResult{
			{Assembly: "A", Succeeded: true},
			{Assembly: "B", Succeeded: true, Reused: true},
		},
	}, "/projects/sample")

	if strings.Join(response.CompiledAssemblies, ",") != "A" {
		t.Fatalf("expected only the compiled assembly, got %v", response.CompiledAssemblies)
	}
	if strings.Join(response.ReusedAssemblies, ",") != "B" {
		t.Fatalf("expected only the reused assembly, got %v", response.ReusedAssemblies)
	}
}

// Verifies that the diagnostics of a reused unit are reported exactly like a compiled one's, since
// replaying a result must not turn a broken assembly into a clean one.
func TestBuildCompileCheckResponseReportsTheDiagnosticsOfAReusedUnit(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag",
		Units: []compilecheck.UnitResult{{
			Assembly: "A",
			Reused:   true,
			Diagnostics: []compilecheck.Diagnostic{
				{Severity: "error", Code: "CS0103", Message: "does not exist", File: "Assets/A.cs", Line: 2, Column: 5},
			},
		}},
	}, "/projects/sample")

	if response.Success || response.ErrorCount != 1 {
		t.Fatalf("expected the replayed error to fail the run, got %+v", response)
	}
	if response.Errors[0].Assembly != "A" || response.Errors[0].Code != "CS0103" {
		t.Fatalf("unexpected replayed error: %+v", response.Errors[0])
	}
	if len(response.CompiledAssemblies) != 0 {
		t.Fatalf("a reused unit must not be listed as compiled, got %v", response.CompiledAssemblies)
	}
}

// Verifies that a run which both compiled and reused assemblies reports both counts.
func TestBuildCompileCheckResponseSummarizesCompiledAndReusedTogether(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag",
		Units: []compilecheck.UnitResult{
			{Assembly: "A", Succeeded: true},
			{Assembly: "B", Succeeded: true, Reused: true},
			{Assembly: "C", Succeeded: true, Reused: true},
		},
	}, "/projects/sample")

	if response.Message != "Compiled 1 assembly and reused 2 with 0 errors and 0 warnings." {
		t.Fatalf("unexpected summary, got %q", response.Message)
	}
}

// Verifies that a run which reused everything says so rather than claiming it compiled nothing.
func TestBuildCompileCheckResponseSummarizesARunThatOnlyReused(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag",
		Units: []compilecheck.UnitResult{
			{Assembly: "A", Succeeded: true, Reused: true},
			{Assembly: "B", Succeeded: true, Reused: true},
		},
	}, "/projects/sample")

	if response.Message != "Reused 2 assemblies with 0 errors and 0 warnings." {
		t.Fatalf("unexpected summary, got %q", response.Message)
	}
}

// Verifies that a run which reused nothing keeps the summary it had before reuse existed.
func TestBuildCompileCheckResponseKeepsTheCompiledOnlySummary(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag",
		Units:  []compilecheck.UnitResult{{Assembly: "A", Succeeded: true}},
	}, "/projects/sample")

	if response.Message != "Compiled 1 assembly with 0 errors and 0 warnings." {
		t.Fatalf("unexpected summary, got %q", response.Message)
	}
}

// Verifies that a run with neither a compile nor a reuse still reports the unchanged project.
func TestBuildCompileCheckResponseKeepsTheNoChangeSummary(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag", Skipped: 7,
	}, "/projects/sample")

	if response.Message != compileCheckNoChangeMessage {
		t.Fatalf("expected the no-change message, got %q", response.Message)
	}
	if response.ReusedAssemblies == nil {
		t.Fatal("ReusedAssemblies should be an empty list rather than null in the JSON")
	}
}

// Verifies that the assemblies a run left out because one they reference has errors are named on
// their own, rather than counted with the assemblies nothing had changed in.
func TestBuildCompileCheckResponseNamesBlockedAssembliesApart(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir:  "Library/Bee/artifacts/1234.dag",
		Units:   []compilecheck.UnitResult{{Assembly: "A"}},
		Skipped: 2,
		Blocked: []string{"B", "C"},
	}, "/projects/sample")

	if strings.Join(response.BlockedAssemblies, ",") != "B,C" {
		t.Fatalf("expected the blocked assemblies, got %v", response.BlockedAssemblies)
	}
	if response.SkippedAssemblies != 2 {
		t.Fatalf("a blocked assembly must not be counted as skipped, got %d",
			response.SkippedAssemblies)
	}
}

// Verifies that a run which blocked nothing reports an empty list rather than null, so a reader
// never has to tell the two apart.
func TestBuildCompileCheckResponseReportsNoBlockedAssembliesAsAnEmptyList(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag",
		Units:  []compilecheck.UnitResult{{Assembly: "A", Succeeded: true}},
	}, "/projects/sample")

	if response.BlockedAssemblies == nil {
		t.Fatal("BlockedAssemblies should be an empty list rather than null in the JSON")
	}
	if response.FastCheckedAssemblies == nil || response.FastChecks == nil || response.FastPathFallbacks == nil || response.FastPathBaselineNotes == nil {
		t.Fatal("the fast-check lists should be empty lists rather than null in the JSON")
	}
	if response.SurfaceChecks == nil {
		t.Fatal("SurfaceChecks should be an empty list rather than null in the JSON")
	}
}

// Verifies that the summary says why assemblies went uncompiled, so a run reporting one error and
// hundreds of missing assemblies does not read as a run that lost them.
func TestBuildCompileCheckResponseSaysWhyBlockedAssembliesWereNotCompiled(t *testing.T) {
	response := buildCompileCheckResponse(compilecheck.Result{
		DagDir: "Library/Bee/artifacts/1234.dag",
		Units: []compilecheck.UnitResult{{
			Assembly:    "A",
			Diagnostics: []compilecheck.Diagnostic{{Severity: "error", Code: "CS0103", Message: "does not exist"}},
		}},
		Blocked: []string{"B", "C"},
	}, "/projects/sample")

	want := "Compiled 1 assembly with 1 error and 0 warnings." +
		" 2 assemblies were not compiled because an assembly they reference has errors."
	if response.Message != want {
		t.Fatalf("unexpected summary, got %q", response.Message)
	}
}

// bogusCompileCheckEditorVersion names an Editor no machine has installed, so
// editor resolution always fails before any compiler could run.
const bogusCompileCheckEditorVersion = "0.0.0f0-uloop-test"

func TestTryHandleCompileCheckRequestReportsInvalidOptions(t *testing.T) {
	// Verifies an invalid compile-check option exits with code 1 before any project lookup.
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	handled, code := tryHandleCompileCheckRequest(context.Background(), []string{clicore.CompileCheckCommandName, "--bogus"}, t.TempDir(), "", &stdout, &stderr)

	if !handled || code != 1 || stdout.Len() != 0 {
		t.Fatalf("result mismatch: handled=%t code=%d stdout=%s", handled, code, stdout.String())
	}
	if !strings.Contains(stderr.String(), "Unknown compile-check option: --bogus") {
		t.Fatalf("missing option error: %s", stderr.String())
	}
}

func TestParseCompileCheckOptionsRequiresOptionValues(t *testing.T) {
	// Verifies each value-taking option reports its own missing value.
	for _, flag := range []string{compileCheckEditorFlag, compileCheckMaxDepthFlag, compileCheckJobsFlag} {
		_, err := parseCompileCheckOptions([]string{flag}, "")
		if err == nil || !strings.Contains(err.Error(), flag+" requires a value") {
			t.Fatalf("%s: expected a missing value error, got %v", flag, err)
		}
	}
}

func TestRunCompileCheckReportsResolutionFailures(t *testing.T) {
	// Verifies project, ProjectVersion.txt, and Editor resolution failures each stop the run with code 1 and their own message.
	cases := []struct {
		name        string
		setup       func(t *testing.T) (string, compileCheckOptions)
		wantMessage string
	}{
		{
			name: "project not found",
			setup: func(t *testing.T) (string, compileCheckOptions) {
				return t.TempDir(), compileCheckOptions{maxDepth: 0}
			},
			wantMessage: "unity project not found",
		},
		{
			name: "project version missing",
			setup: func(t *testing.T) (string, compileCheckOptions) {
				return createDispatcherUnityProject(t), compileCheckOptions{}
			},
			wantMessage: "ProjectVersion.txt",
		},
		{
			name: "editor version from ProjectVersion.txt not installed",
			setup: func(t *testing.T) (string, compileCheckOptions) {
				projectRoot := createDispatcherUnityProject(t)
				writeDispatcherTestFile(t, filepath.Join(projectRoot, projectVersionFilePath), "m_EditorVersion: "+bogusCompileCheckEditorVersion+"\n")
				return projectRoot, compileCheckOptions{}
			},
			wantMessage: `"UNITY_EDITOR_NOT_INSTALLED","Phase":"execution","Message":"This project needs Unity ` + bogusCompileCheckEditorVersion + `, which is not installed."`,
		},
		{
			name: "explicit editor version not installed",
			setup: func(t *testing.T) (string, compileCheckOptions) {
				return createDispatcherUnityProject(t), compileCheckOptions{editorVersion: bogusCompileCheckEditorVersion}
			},
			wantMessage: `"UNITY_EDITOR_NOT_INSTALLED","Phase":"execution","Message":"Unity ` + bogusCompileCheckEditorVersion + `, which --editor-version asks for, is not installed."`,
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			isolateCompileCheckEditorLookup(t)
			startPath, options := testCase.setup(t)
			var stdout bytes.Buffer
			var stderr bytes.Buffer

			code := runCompileCheck(context.Background(), options, startPath, &stdout, &stderr)

			if code != 1 || stdout.Len() != 0 {
				t.Fatalf("result mismatch: code=%d stdout=%s", code, stdout.String())
			}
			if !strings.Contains(stderr.String(), testCase.wantMessage) {
				t.Fatalf("expected %q: %s", testCase.wantMessage, stderr.String())
			}
		})
	}
}

// isolateCompileCheckEditorLookup keeps the Editor lookup away from the Editors and the Unity Hub files of the user who
// runs the tests, by pointing it at an empty directory on every platform.
func isolateCompileCheckEditorLookup(t *testing.T) {
	t.Helper()
	for _, name := range []string{"HOME", "XDG_CONFIG_HOME", "APPDATA"} {
		t.Setenv(name, t.TempDir())
	}
}

func TestTryHandleCompileCheckRequestRunsWithParsedOptions(t *testing.T) {
	// Verifies parsed options reach the run: the explicit editor version is the one resolution reports missing.
	isolateCompileCheckEditorLookup(t)
	// No ProjectVersion.txt, so dropping the parsed version would fail on the missing file instead.
	projectRoot := createDispatcherUnityProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	args := []string{clicore.CompileCheckCommandName, compileCheckEditorFlag, bogusCompileCheckEditorVersion}
	handled, code := tryHandleCompileCheckRequest(context.Background(), args, projectRoot, "", &stdout, &stderr)

	if !handled || code != 1 || !strings.Contains(stderr.String(), "Unity "+bogusCompileCheckEditorVersion+", which --editor-version asks for, is not installed.") {
		t.Fatalf("unexpected result: handled=%t code=%d stderr=%s", handled, code, stderr.String())
	}
}
