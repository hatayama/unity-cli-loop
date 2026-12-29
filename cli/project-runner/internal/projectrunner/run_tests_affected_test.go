package projectrunner

import (
	"bufio"
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"net"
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
	t         *testing.T
	root      string
	unity     net.Listener
	answer    string
	onCompile func()

	mu sync.Mutex
	// steps are what happened in Unity, in order: check, compile, assemblies, and run.
	steps []string
	// sent are the parameters of the last run.
	sent map[string]any
}

func newAffectedProject(t *testing.T) *affectedProject {
	t.Helper()
	project := &affectedProject{t: t, root: t.TempDir(), unity: newLoopbackIpcListener(t), answer: affectedTestAnswer}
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
		return compileExecutionResult{result: json.RawMessage(`{"Success":true}`), exitCode: 0}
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
	command := exec.Command("git", args...)
	command.Dir = project.root
	if output, err := command.CombinedOutput(); err != nil {
		project.t.Fatalf("git %v: %v\n%s", args, err, output)
	}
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
	if step == "run" {
		project.sent = params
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
	result := project.answer
	switch {
	case request.Method == "get-script-assemblies":
		project.record("assemblies", nil)
		result = affectedTestAssemblies
	case request.Method != clicore.RunTestsCommandName:
		project.t.Errorf("unexpected request: %s", request.Method)
	case request.Params["CheckOnly"] == true:
		project.record("check", nil)
		result = `{"Success":true,"Status":"ReadyToRun"}`
	default:
		project.record("run", request.Params)
	}
	if err := unityipc.Write(conn, fmt.Appendf(nil, `{"jsonrpc":"2.0","id":1,"result":%s}`, result)); err != nil {
		project.t.Errorf("response: %v", err)
	}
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
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: project.unity.Addr().Network(), Address: project.unity.Addr().String()},
		ProjectRoot: project.root,
	}
	var stdout, stderr bytes.Buffer
	outcome := affectedOutcome{}
	outcome.code = runTestsWithImplicitCompile(context.Background(), connection, args, project.root, &stdout, &stderr)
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

	outcome := project.run("--affected")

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

	outcome := project.run("--affected")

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
		"AlsoAffected":  "3 EditMode tests; add --test-mode EditMode to run them",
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

	outcome := project.run("--affected", "--skip-compile")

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

			outcome := project.run(testCase.args...)

			var envelope clierrors.CLIErrorEnvelope
			if err := json.Unmarshal([]byte(outcome.stderr), &envelope); err != nil {
				t.Fatalf("stderr: %v\n%s", err, outcome.stderr)
			}
			if outcome.code != 1 || outcome.stdout != "" || !strings.Contains(envelope.Error.Message, testCase.want) {
				t.Fatalf("outcome = %+v, want a message with %q", outcome, testCase.want)
			}
			if envelope.Error.ErrorCode != clierrors.ErrorCodeInvalidArgument || len(envelope.Error.NextActions) == 0 {
				t.Fatalf("error = %+v, want an argument error with a next action", envelope.Error)
			}
			if option := envelope.Error.Details["Option"]; option != testCase.option {
				t.Fatalf("option = %v, want %s", option, testCase.option)
			}
			project.requireSteps()
		})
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
	name := strings.Repeat("N", maxAffectedClassesSize)
	project.write("Assets/Tests/DoorTests.cs", "public class "+name+" { }")

	outcome := project.run("--affected")

	project.requireSentClasses(nil)
	reason, _ := outcome.answer.Affected["WholeSuiteReason"].(string)
	if !strings.Contains(reason, "more than one request to Unity can name") {
		t.Fatalf("WholeSuiteReason = %q", reason)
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
