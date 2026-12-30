package projectrunner

import (
	"bufio"
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"net"
	"os"
	"os/exec"
	"path/filepath"
	"slices"
	"strings"
	"sync"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/clitest"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const affectedTestAssemblies = `{"Assemblies":[
  {"Name":"Game","Sources":["Assets/Game/Bird.cs","Assets/Game/Door.cs"],"References":[],"HasTests":false,"AssetTypes":[]},
  {"Name":"Game.Tests","Sources":["Assets/Tests/BirdTests.cs","Assets/Tests/DoorTests.cs"],"References":["Game"],"HasTests":true,"AssetTypes":[]}
]}`

const affectedTestAnswer = `{"Success":true,"Status":"Passed","Message":"Test execution completed with status: Passed",` +
	`"AffectedTests":{"SelectedCount":1,"TotalCount":2,"OtherModeCount":0,"Classes":["DoorTests, Game.Tests"]}}`

// affectedProject is a committed project with a door and a bird, each with a test, and a stand-in for its Editor.
type affectedProject struct {
	t     *testing.T
	root  string
	unity net.Listener
	// check, assemblies, and answer are Unity's results for the check, the look-up, and the run.
	check      string
	assemblies string
	answer     string
	// checks and answers are the results for one test mode, where they differ from the ones above.
	checks  map[string]string
	answers map[string]string
	// failingStep is the request that Unity answers with failure; empty for none. With a failingMode only the request
	// for that test mode fails.
	failingStep   string
	failingMode   string
	failure       string
	compileResult compileExecutionResult
	onCompile     func()
	// onWait is called when the command asks whether Unity is still busy.
	onWait func()

	mu sync.Mutex
	// steps are what happened in Unity, in order: check, compile, assemblies, and run.
	steps []string
	// asked and sent are the parameters of the last look-up and of the last run.
	asked map[string]any
	sent  map[string]any
	// ranModes are the test modes of the runs, in order.
	ranModes []string
	// coversOtherMode has what each check and each run was told about the other test mode, in order.
	coversOtherMode []any
}

func newAffectedProject(t *testing.T) *affectedProject {
	t.Helper()
	project := &affectedProject{
		t:             t,
		root:          t.TempDir(),
		unity:         newLoopbackIpcListener(t),
		check:         `{"Success":true,"Status":"ReadyToRun"}`,
		assemblies:    affectedTestAssemblies,
		answer:        affectedTestAnswer,
		failure:       `{"code":-32603,"message":"Unity gave up"}`,
		compileResult: compileExecutionResult{result: json.RawMessage(`{"Success":true}`)},
	}
	project.write("Assets/Game/Door.cs", "public class Door { }")
	project.write("Assets/Game/Bird.cs", "public class Bird { }")
	project.write("Assets/Tests/DoorTests.cs", "public class DoorTests { Door door; }")
	project.write("Assets/Tests/BirdTests.cs", "public class BirdTests { Bird bird; }")
	project.git("init", "-q", "-b", "main")
	project.git("config", "user.name", "Test")
	project.git("config", "user.email", "test@example.com")
	project.git("config", "commit.gpgsign", "false")
	project.commit()

	original := runTestsImplicitCompile
	runTestsImplicitCompile = func(context.Context, unityipc.Connection, io.Writer) compileExecutionResult {
		project.record("compile", nil)
		if project.onCompile != nil {
			project.onCompile()
		}
		return project.compileResult
	}
	t.Cleanup(func() { runTestsImplicitCompile = original })
	go project.serve()
	return project
}

func (project *affectedProject) write(path string, content string) {
	project.t.Helper()
	clitest.WriteProjectFile(project.t, project.root, filepath.FromSlash(path), content)
}

func (project *affectedProject) git(args ...string) {
	project.t.Helper()
	project.gitWith("", args...)
}

// gitWith runs git with an input and returns what it printed.
func (project *affectedProject) gitWith(input string, args ...string) string {
	project.t.Helper()
	command := exec.Command("git", args...)
	command.Dir = project.root
	command.Stdin = strings.NewReader(input)
	output, err := command.CombinedOutput()
	if err != nil {
		project.t.Fatalf("git %v: %v\n%s", args, err, output)
	}
	return strings.TrimSpace(string(output))
}

func (project *affectedProject) commit() {
	project.t.Helper()
	project.git("add", "--", "Assets")
	project.git("commit", "-q", "-m", "Change")
}

func (project *affectedProject) record(step string, params map[string]any) {
	project.mu.Lock()
	defer project.mu.Unlock()
	project.steps = append(project.steps, step)
	if step == "check" || step == "run" {
		project.coversOtherMode = append(project.coversOtherMode, params["CoversOtherMode"])
	}
	switch step {
	case "assemblies":
		project.asked = params
	case "run":
		project.sent = params
		project.ranModes = append(project.ranModes, testModeOf(params))
	}
}

func (project *affectedProject) serve() {
	for {
		conn, err := project.unity.Accept()
		if err != nil {
			return
		}
		project.answerRequest(conn)
	}
}

func (project *affectedProject) answerRequest(conn net.Conn) {
	defer func() { _ = conn.Close() }()
	payload, err := unityipc.Read(bufio.NewReader(conn))
	if err != nil {
		return
	}
	request := struct {
		Method string         `json:"method"`
		Params map[string]any `json:"params"`
	}{}
	if err := json.Unmarshal(payload, &request); err != nil {
		project.t.Errorf("request: %v", err)
		return
	}
	mode := testModeOf(request.Params)
	step, result := "run", project.resultFor(mode, project.answers, project.answer)
	switch {
	case request.Method == "get-script-assemblies":
		step, result = "assemblies", project.assemblies
	case request.Method == editorStatusBridgeCommandName:
		project.onWait()
		step, result = "status", busyWaitStatusBusyCompile
	case request.Method != clicore.RunTestsCommandName:
		project.t.Errorf("unexpected request: %s", request.Method)
	case request.Params["CheckOnly"] == true:
		step, result = "check", project.resultFor(mode, project.checks, project.check)
	}
	project.record(step, request.Params)
	outcome := `"result":` + result
	if step == project.failingStep && (project.failingMode == "" || project.failingMode == mode) {
		outcome = `"error":` + project.failure
	}
	if err := unityipc.Write(conn, fmt.Appendf(nil, `{"jsonrpc":"2.0","id":1,%s}`, outcome)); err != nil {
		project.t.Errorf("response: %v", err)
	}
}

func (project *affectedProject) resultFor(mode string, results map[string]string, common string) string {
	if result, isSet := results[mode]; isSet {
		return result
	}
	return common
}

// affectedOutcome is what a caller of the command sees.
type affectedOutcome struct {
	code   int
	stdout string
	stderr string
	answer struct {
		Message       string
		CompileNote   string
		Affected      map[string]any
		AffectedTests any
	}
}

func (project *affectedProject) run(args ...string) affectedOutcome {
	project.t.Helper()
	return project.runUnder(context.Background(), args...)
}

func (project *affectedProject) runUnder(ctx context.Context, args ...string) affectedOutcome {
	project.t.Helper()
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: project.unity.Addr().Network(), Address: project.unity.Addr().String()},
		ProjectRoot: project.root,
	}
	var stdout, stderr bytes.Buffer
	outcome := affectedOutcome{}
	outcome.code = runTestsWithImplicitCompile(ctx, connection, args, project.root, &stdout, &stderr)
	outcome.stdout, outcome.stderr = stdout.String(), stderr.String()
	if stdout.Len() > 0 {
		if err := json.Unmarshal(stdout.Bytes(), &outcome.answer); err != nil {
			project.t.Fatalf("stdout: %v\n%s", err, stdout.String())
		}
	}
	return outcome
}

func (project *affectedProject) requireSteps(want ...string) {
	project.t.Helper()
	project.mu.Lock()
	defer project.mu.Unlock()
	if !slices.Equal(project.steps, want) {
		project.t.Fatalf("steps = %v, want %v", project.steps, want)
	}
}

// requireSentClasses checks which classes the run was sent with; nil means that it named none.
func (project *affectedProject) requireSentClasses(want []any) {
	project.t.Helper()
	project.mu.Lock()
	defer project.mu.Unlock()
	got, isSent := project.sent["AffectedClasses"].([]any)
	if isSent != (want != nil) || !slices.Equal(got, want) {
		project.t.Fatalf("AffectedClasses = %#v, want %#v", project.sent["AffectedClasses"], want)
	}
}

// requireRanModes checks for which test modes Unity ran tests, in order.
func (project *affectedProject) requireRanModes(want ...string) {
	project.t.Helper()
	project.mu.Lock()
	defer project.mu.Unlock()
	if !slices.Equal(project.ranModes, want) {
		project.t.Fatalf("modes = %v, want %v", project.ranModes, want)
	}
}

func requireAffected(t *testing.T, outcome affectedOutcome, want map[string]any) {
	t.Helper()
	got, wanted := mustMarshal(t, outcome.answer.Affected), mustMarshal(t, want)
	if got != wanted {
		t.Fatalf("Affected = %s\nwant       %s\nstdout: %s\nstderr: %s", got, wanted, outcome.stdout, outcome.stderr)
	}
	if outcome.answer.AffectedTests != nil {
		t.Fatalf("the counts for the CLI must not reach the caller: %s", outcome.stdout)
	}
}

func mustMarshal(t *testing.T, value any) string {
	t.Helper()
	encoded, err := json.Marshal(value)
	if err != nil {
		t.Fatal(err)
	}
	return string(encoded)
}

// Verifies the whole way of a run: Unity checks the request, compiles, tells the assemblies, and gets only the test
// class that uses the changed one; the answer says what was compared and how many tests that left.
func TestRunTestsAffectedRunsTheTestsTheChangeReaches(t *testing.T) {
	project := newAffectedProject(t)
	project.write("Assets/Game/Door.cs", "public class Door { int width; }")

	outcome := project.run("--affected", "--test-mode", "EditMode")

	if outcome.code != 0 || outcome.stderr != "" {
		t.Fatalf("outcome = %+v", outcome)
	}
	project.requireSteps("check", "compile", "assemblies", "run")
	project.requireSentClasses([]any{"DoorTests, Game.Tests"})
	if project.sent["TestMode"] != "EditMode" {
		t.Fatalf("the other options must reach Unity: %v", project.sent)
	}
	requireAffected(t, outcome, map[string]any{
		"ComparedWith": "HEAD", "ChangedFiles": 1, "Selected": "1 of 2 EditMode tests",
	})
	if !strings.HasPrefix(outcome.answer.CompileNote, runTestsCompileNote) {
		t.Fatalf("CompileNote = %q", outcome.answer.CompileNote)
	}
}

// Verifies that Unity is asked which assembly a removed script belonged to, and that the answer decides what the
// removal can affect.
func TestRunTestsAffectedAsksForTheAssembliesOfRemovedScripts(t *testing.T) {
	project := newAffectedProject(t)
	project.git("rm", "-q", "Assets/Game/Door.cs")
	project.assemblies = strings.Replace(affectedTestAssemblies, `,"Assets/Game/Door.cs"`, "", 1)
	project.assemblies = strings.TrimSuffix(project.assemblies, "}") + `,"RemovedScriptAssemblies":["Game"]}`

	project.run("--affected")

	if got := mustMarshal(t, project.asked); got != `{"RemovedScripts":["Assets/Game/Door.cs"]}` {
		t.Fatalf("asked with %s", got)
	}
	project.requireSentClasses([]any{"DoorTests, Game.Tests"})
}

// Verifies that a run ends at the first step that fails, and says why.
func TestRunTestsAffectedStopsAtAFailedStep(t *testing.T) {
	for _, testCase := range []struct {
		name  string
		fail  func(project *affectedProject)
		steps []string
		want  string
	}{
		{"Unity refuses the run", func(project *affectedProject) {
			project.check = `{"Success":false,"Status":"ExecutionFailed","Message":"Save the scene"}`
		}, []string{"check"}, "Save the scene"},
		{"the compile fails", func(project *affectedProject) {
			project.compileResult = compileExecutionResult{result: json.RawMessage(`{"Success":false,"ErrorCount":1}`), exitCode: 1}
		}, []string{"check", "compile"}, `"ErrorCount"`},
		{"Unity cannot name the assemblies", func(project *affectedProject) {
			project.failingStep = "assemblies"
		}, []string{"check", "compile", "assemblies"}, "Unity gave up"},
		{"the assemblies are not readable", func(project *affectedProject) {
			project.assemblies = `{"Assemblies":"none"}`
		}, []string{"check", "compile", "assemblies"}, "the list of script assemblies is not readable"},
		{"the run fails", func(project *affectedProject) {
			project.failingStep = "run"
		}, []string{"check", "compile", "assemblies", "run"}, "Unity gave up"},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			project := newAffectedProject(t)
			project.write("Assets/Game/Door.cs", "public class Door { int width; }")
			testCase.fail(project)

			outcome := project.run("--affected", "--test-mode", "EditMode")

			project.requireSteps(testCase.steps...)
			if printed := outcome.stdout + outcome.stderr; outcome.code != 1 || !strings.Contains(printed, testCase.want) {
				t.Fatalf("outcome = %+v, want exit code 1 and %q", outcome, testCase.want)
			}
			if outcome.answer.Affected != nil {
				t.Fatalf("no test ran, so there is nothing to say about them: %s", outcome.stdout)
			}
			if count := strings.Count(outcome.stderr, `"ErrorCode"`); count > 1 {
				t.Fatalf("one failure was reported %d times: %s", count, outcome.stderr)
			}
		})
	}
}

// Verifies that an option that run-tests does not have ends the command without a run.
func TestRunTestsAffectedStopsAtAnUnknownOption(t *testing.T) {
	project := newAffectedProject(t)
	project.write("Assets/Game/Door.cs", "public class Door { int width; }")

	outcome := project.run("--affected", "--skip-compile", "--no-such-option")

	project.requireSteps("assemblies")
	if outcome.code != 1 || !strings.Contains(outcome.stderr, "--no-such-option") {
		t.Fatalf("outcome = %+v", outcome)
	}
}

// Verifies that an interrupt while the look-up after the compile waits says that the compile ran and no test did.
func TestRunTestsAffectedInterruptedAfterTheCompileSaysThatItRan(t *testing.T) {
	useBusyWait(t, fastBusyWaitOptions())
	useRunningUnityProcess(t)
	project := newAffectedProject(t)
	project.write("Assets/Game/Door.cs", "public class Door { int width; }")
	project.failingStep, project.failure = "assemblies", refusedBy("screenshot", getScriptAssembliesCommandName)
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	project.onWait = cancel

	outcome := project.runUnder(ctx, "--affected", "--test-mode", "EditMode")

	project.requireSteps("check", "compile", "assemblies", "status")
	assertReportsEarlierWork(t, hotReloadErrorEnvelope(t, outcome.stderr).Error, "compile before the tests ran; no test ran", "--skip-compile")
}

// Verifies that --since also covers what the branch committed, and that the answer names the commit.
func TestRunTestsAffectedSinceCoversTheCommitsOfTheBranch(t *testing.T) {
	project := newAffectedProject(t)
	project.git("switch", "-q", "-c", "topic")
	project.write("Assets/Game/Door.cs", "public class Door { int width; }")
	project.commit()

	outcome := project.run("--affected", "--since", "main")

	project.requireSentClasses([]any{"DoorTests, Game.Tests"})
	comparedWith, _ := outcome.answer.Affected["ComparedWith"].(string)
	if !strings.HasSuffix(comparedWith, ", where HEAD left main") {
		t.Fatalf("ComparedWith = %q", comparedWith)
	}
}

// Verifies that nothing is compiled or looked up when no file changed, and that the answer says how to cover commits.
func TestRunTestsAffectedWithoutAChangeOnlyAsksForTheAnswer(t *testing.T) {
	project := newAffectedProject(t)
	project.answer = `{"Success":true,"Status":"NothingAffected","Message":"The change can affect no EditMode test.",` +
		`"AffectedTests":{"SelectedCount":0,"TotalCount":2,"OtherModeCount":0,"Classes":[]}}`

	outcome := project.run("--affected", "--test-mode", "EditMode")

	project.requireSteps("run")
	project.requireSentClasses([]any{})
	requireAffected(t, outcome, map[string]any{
		"ComparedWith": "HEAD", "ChangedFiles": 0, "Selected": "0 of 2 EditMode tests",
	})
	if !strings.Contains(outcome.answer.Message, "No file differs from HEAD") || !strings.Contains(outcome.answer.Message, "--since") {
		t.Fatalf("Message = %q", outcome.answer.Message)
	}
	if outcome.answer.CompileNote != "" {
		t.Fatalf("CompileNote = %q, but nothing was compiled", outcome.answer.CompileNote)
	}
}

// Verifies that a project without any test keeps Unity's advice when no file changed.
func TestRunTestsAffectedWithoutAChangeKeepsTheAdviceForAProjectWithoutTests(t *testing.T) {
	project := newAffectedProject(t)
	project.answer = `{"Success":false,"Status":"NoTestsFound","Message":"No tests were found.",` +
		`"AffectedTests":{"SelectedCount":0,"TotalCount":0,"OtherModeCount":0,"Classes":[]}}`

	outcome := project.run("--affected", "--test-mode", "EditMode")

	if outcome.code != 1 || outcome.answer.Message != "No tests were found." {
		t.Fatalf("outcome = %+v", outcome)
	}
}

// Verifies that a file that can affect everything runs every test and that the answer names the file.
func TestRunTestsAffectedRunsEverythingForAProjectSetting(t *testing.T) {
	project := newAffectedProject(t)
	project.answer = `{"Success":true,"Status":"Passed"}`
	project.write("ProjectSettings/Physics.asset", "gravity: 1")

	outcome := project.run("--affected")

	project.requireSentClasses(nil)
	requireAffected(t, outcome, map[string]any{
		"ComparedWith": "HEAD", "ChangedFiles": 1,
		"WholeSuiteReason": "ProjectSettings/Physics.asset changed, and it can affect any test.",
	})
}

// Verifies that the answer names the changed scripts without a test and the affected tests of the other mode.
func TestRunTestsAffectedSaysWhatTheRunLeavesOut(t *testing.T) {
	project := newAffectedProject(t)
	project.answer = `{"Success":true,"Status":"Passed",` +
		`"AffectedTests":{"SelectedCount":1,"TotalCount":2,"OtherModeCount":3,"Classes":["DoorTests, Game.Tests"]}}`
	project.write("Assets/Game/Door.cs", "public class Door { int width; }")
	project.write("Assets/Game/Bird.cs", "public class Bird { int width; }")

	outcome := project.run("--affected", "--test-mode", "playmode")

	requireAffected(t, outcome, map[string]any{
		"ComparedWith": "HEAD", "ChangedFiles": 2, "Selected": "1 of 2 PlayMode tests",
		"AlsoAffected":  "3 EditMode tests; run again with --test-mode EditMode",
		"NoTestReaches": []string{"Assets/Game/Bird.cs"},
	})
}

// Verifies that a result Unity recovered without the counts still says what was compared.
func TestRunTestsAffectedWithoutCountsLeavesTheSelectionOut(t *testing.T) {
	project := newAffectedProject(t)
	project.answer = `{"Success":true,"Status":"Passed"}`
	project.write("Assets/Game/Door.cs", "public class Door { int width; }")

	outcome := project.run("--affected")

	requireAffected(t, outcome, map[string]any{"ComparedWith": "HEAD", "ChangedFiles": 1})
}

// Verifies that --skip-compile leaves out the check and the compile, and that the answer claims no compile.
func TestRunTestsAffectedSkipsTheCompileOnRequest(t *testing.T) {
	project := newAffectedProject(t)
	project.write("Assets/Game/Door.cs", "public class Door { int width; }")

	outcome := project.run("--affected", "--skip-compile", "--test-mode", "EditMode")

	project.requireSteps("assemblies", "run")
	project.requireSentClasses([]any{"DoorTests, Game.Tests"})
	if outcome.answer.CompileNote != "" {
		t.Fatalf("CompileNote = %q", outcome.answer.CompileNote)
	}
}

// Verifies that a script which the import before the compile writes counts as changed too.
func TestRunTestsAffectedSeesWhatTheCompileChanged(t *testing.T) {
	project := newAffectedProject(t)
	project.write("Assets/Game/Door.cs", "public class Door { int width; }")
	project.onCompile = func() { project.write("Assets/Game/Bird.cs", "public class Bird { int generated; }") }

	project.run("--affected")

	project.requireSentClasses([]any{"BirdTests, Game.Tests", "DoorTests, Game.Tests"})
}

// Verifies that a request that cannot be answered fails with a way out before anything happens in Unity.
func TestRunTestsAffectedRefusesBeforeTheCompile(t *testing.T) {
	cases := []struct {
		name   string
		args   []string
		option string
		want   string
	}{
		{"unknown revision", []string{"--affected", "--since", "nowhere"}, "--since", `git knows no revision "nowhere"`},
		{"since alone", []string{"--since", "main"}, "--since", "--since needs --affected"},
		{"since without a value", []string{"--affected", "--since"}, "--since", "--since requires a value"},
		{"a value for the flag", []string{"--affected", "main"}, "--affected", "Boolean option does not accept a value: main"},
		{"an inline value for the flag", []string{"--affected=true"}, "--affected", "Boolean option does not accept a value: true"},
		{"a filter", []string{"--affected", "--filter-type", "class", "--filter-value", "DoorTests"}, "--filter-type", "--filter-type"},
		{"a filter value", []string{"--affected", "--filter-value=DoorTests"}, "--filter-value", "--filter-value"},
		{"the failed tests", []string{"--rerun-failed", "--affected"}, "--rerun-failed", "--rerun-failed"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			project := newAffectedProject(t)
			project.write("Assets/Game/Door.cs", "public class Door { int width; }")

			project.requireRefusal(project.run(testCase.args...), testCase.option, testCase.want)
		})
	}
}

// Verifies that a project without a repository is refused the same way, although no revision was given.
func TestRunTestsAffectedRefusesAProjectWithoutARepository(t *testing.T) {
	project := newAffectedProject(t)
	if err := os.RemoveAll(filepath.Join(project.root, ".git")); err != nil {
		t.Fatal(err)
	}

	project.requireRefusal(project.run("--affected"), "--affected", "not a git repository")
}

// requireRefusal checks that a run failed for an option, with a next action, and before anything happened in Unity.
func (project *affectedProject) requireRefusal(outcome affectedOutcome, option string, want string) {
	project.t.Helper()
	var envelope clierrors.CLIErrorEnvelope
	if err := json.Unmarshal([]byte(outcome.stderr), &envelope); err != nil {
		project.t.Fatalf("stderr: %v\n%s", err, outcome.stderr)
	}
	if outcome.code != 1 || outcome.stdout != "" || !strings.Contains(envelope.Error.Message, want) {
		project.t.Fatalf("outcome = %+v, want a message with %q", outcome, want)
	}
	if envelope.Error.ErrorCode != clierrors.ErrorCodeInvalidArgument || len(envelope.Error.NextActions) == 0 {
		project.t.Fatalf("error = %+v, want an argument error with a next action", envelope.Error)
	}
	if got := envelope.Error.Details["Option"]; got != option {
		project.t.Fatalf("option = %v, want %s", got, option)
	}
	project.requireSteps()
}

// Verifies that a single test of the other mode is not counted as several.
func TestAffectedReportCountsASingleTestOfTheOtherMode(t *testing.T) {
	report := affectedReport{}

	report.setCounts(map[string]*affectedTestCounts{runTestsEditMode: {TotalCount: 2, OtherModeCount: 1}})

	if want := "1 PlayMode test; run again with --test-mode PlayMode"; report.AlsoAffected != want {
		t.Fatalf("AlsoAffected = %q, want %q", report.AlsoAffected, want)
	}
}

// Verifies that a long list of scripts without a test is cut and that the answer says how long it is.
func TestAffectedReportCutsALongListOfScriptsWithoutTests(t *testing.T) {
	scripts := []string{}
	for index := range maxScriptsWithoutTests + 3 {
		scripts = append(scripts, fmt.Sprintf("Assets/%02d.cs", index))
	}
	report := affectedReport{}

	report.setScriptsWithoutTests(scripts)

	if len(report.NoTestReaches) != maxScriptsWithoutTests || report.NoTestReachesCount != maxScriptsWithoutTests+3 {
		t.Fatalf("report = %+v", report)
	}
}

// Verifies that more classes than one request can carry turn into a run of every test, which says why.
func TestRunTestsAffectedRunsEverythingForMoreClassesThanARequestCarries(t *testing.T) {
	project := newAffectedProject(t)
	name := strings.Repeat("N", maxNamesSize)
	project.write("Assets/Tests/DoorTests.cs", "public class "+name+" { }")

	outcome := project.run("--affected")

	project.requireSentClasses(nil)
	reason, _ := outcome.answer.Affected["WholeSuiteReason"].(string)
	if !strings.Contains(reason, "more than one request to Unity can name") {
		t.Fatalf("WholeSuiteReason = %q", reason)
	}
}

// Verifies that more removed scripts than one request can carry turn into a run of every test too, because Unity is
// asked about those that fit only.
func TestRunTestsAffectedRunsEverythingForMoreRemovedScriptsThanARequestCarries(t *testing.T) {
	project := newAffectedProject(t)
	const nameLength = 250
	count := maxNamesSize/nameLength + 1
	// Only the commit has these scripts, because such paths are too long for some file systems.
	code := project.gitWith("", "rev-parse", "HEAD:Assets/Game/Door.cs")
	entries := strings.Builder{}
	for index := range count {
		fmt.Fprintf(&entries, "100644 %s\tAssets/Game/%0*d.cs\n", code, nameLength, index)
	}
	project.gitWith(entries.String(), "update-index", "--index-info")
	project.git("commit", "-q", "-m", "Change")
	project.assemblies = strings.TrimSuffix(affectedTestAssemblies, "}") + `,"RemovedScriptAssemblies":["Game"]}`

	outcome := project.run("--affected")

	asked, _ := project.asked["RemovedScripts"].([]any)
	if len(asked) == 0 || len(asked) >= count {
		t.Fatalf("asked about %d of %d scripts", len(asked), count)
	}
	project.requireSentClasses(nil)
	if reason, _ := outcome.answer.Affected["WholeSuiteReason"].(string); reason == "" {
		t.Fatalf("the answer must say why every test ran: %s", outcome.stdout)
	}
}

// Verifies that Unity's message stays when files changed but reach no test.
func TestRunTestsAffectedKeepsTheMessageForAChangeWithoutTests(t *testing.T) {
	project := newAffectedProject(t)
	project.answer = `{"Success":true,"Status":"NothingAffected","Message":"The change can affect no EditMode test."}`
	project.write("Assets/Game/Door.cs", "public class Door { int width; }")

	outcome := project.run("--affected")

	if outcome.answer.Message != "The change can affect no EditMode test." {
		t.Fatalf("Message = %q", outcome.answer.Message)
	}
}

// Verifies that a comparison that covers commits already does not advise to cover them.
func TestRunTestsAffectedSinceWithoutAChangeGivesNoAdvice(t *testing.T) {
	project := newAffectedProject(t)
	project.answer = `{"Success":true,"Status":"NothingAffected","Message":"The change can affect no EditMode test."}`

	outcome := project.run("--affected", "--since", "main")

	if message := outcome.answer.Message; !strings.HasSuffix(message, "where HEAD left main, so there is no test to run.") {
		t.Fatalf("Message = %q", message)
	}
}
