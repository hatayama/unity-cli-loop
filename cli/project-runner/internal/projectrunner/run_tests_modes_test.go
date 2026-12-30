package projectrunner

import (
	"context"
	"encoding/json"
	"slices"
	"strings"
	"testing"
)

const (
	passedEditModeAnswer = `{"Success":true,"Status":"Passed","HasFailures":false,"NoTestsFound":false,"NoTestsFoundExplanation":"",` +
		`"Message":"Test execution completed with status: Passed","CompletedAt":"2026-01-01T00:00:01Z",` +
		`"TestCount":2,"PassedCount":2,"FailedCount":0,"SkippedCount":0,"InconclusiveCount":0,"XmlPath":null}`
	passedPlayModeAnswer = `{"Success":true,"Status":"Passed","HasFailures":false,"NoTestsFound":false,"NoTestsFoundExplanation":"",` +
		`"Message":"Test execution completed with status: Passed","CompletedAt":"2026-01-01T00:00:02Z",` +
		`"TestCount":3,"PassedCount":3,"FailedCount":0,"SkippedCount":0,"InconclusiveCount":0,"XmlPath":null}`
	failedEditModeAnswer = `{"Success":false,"Status":"Failed","HasFailures":true,"NoTestsFound":false,"NoTestsFoundExplanation":"",` +
		`"Message":"Test execution completed with status: Failed","CompletedAt":"2026-01-01T00:00:01Z",` +
		`"TestCount":2,"PassedCount":1,"FailedCount":1,"SkippedCount":0,"InconclusiveCount":0,"XmlPath":"edit.xml",` +
		`"FailedTests":[{"FullName":"DoorTests.Opens","Message":"Expected: True","File":"Assets/Tests/DoorTests.cs","Line":6}]}`
	failedPlayModeAnswer = `{"Success":false,"Status":"Failed","HasFailures":true,"NoTestsFound":false,"NoTestsFoundExplanation":"",` +
		`"Message":"Test execution completed with status: Failed","CompletedAt":"2026-01-01T00:00:02Z",` +
		`"TestCount":3,"PassedCount":2,"FailedCount":1,"SkippedCount":0,"InconclusiveCount":0,"XmlPath":"play.xml",` +
		`"FailedTests":[{"FullName":"DoorPlayTests.Swings","Message":"Expected: 90","File":"Assets/PlayTests/DoorPlayTests.cs","Line":9}]}`
	unmatchedAnswer = `{"Success":false,"Status":"NoTestsFound","HasFailures":false,"NoTestsFound":true,` +
		`"NoTestsFoundExplanation":"No tests were discovered for this run.",` +
		`"Message":"No tests found matching the specified filter criteria. 7 test(s) exist in this TestMode without the filter",` +
		`"CompletedAt":"2026-01-01T00:00:01Z","TestCount":0,"PassedCount":0,"FailedCount":0,"SkippedCount":0,"InconclusiveCount":0,` +
		`"XmlPath":null,"FilterType":"class","FilterValue":"DoorTests","UnfilteredTestNames":["BirdTests.Flies"],"UnfilteredTestCount":7}`
	timedOutAnswer = `{"Success":false,"Status":"ExecutionFailed","HasFailures":false,"NoTestsFound":false,"NoTestsFoundExplanation":"",` +
		`"Message":"run-tests timed out after 600 seconds.","CompletedAt":"2026-01-01T00:00:01Z",` +
		`"TestCount":0,"PassedCount":0,"FailedCount":0,"SkippedCount":0,"InconclusiveCount":0,"XmlPath":null}`
	nothingToRerunAnswer = `{"Success":true,"Status":"NothingToRerun","Message":"The EditMode run had no failed or inconclusive tests.",` +
		`"TestCount":0,"PassedCount":0,"FailedCount":0,"SkippedCount":0,"InconclusiveCount":0,"RerunTargetCount":0}`
)

// bothModesOutcome is the answer for both modes as a caller reads it.
type bothModesOutcome struct {
	Success              bool
	Status               string
	Message              string
	Warning              string
	CompletedAt          string
	TestCount            int
	PassedCount          *int
	FailedCount          *int
	SkippedCount         *int
	InconclusiveCount    *int
	HasFailures          *bool
	NoTestsFound         *bool
	FailedTests          []map[string]any
	FailedSuites         []map[string]any
	InconclusiveTests    []map[string]any
	ClearedPausePointIds []string
	Modes                map[string]map[string]any
	Affected             map[string]any
	CompileNote          string
}

func readBothModes(t *testing.T, stdout string) bothModesOutcome {
	t.Helper()
	answer := bothModesOutcome{}
	if err := json.Unmarshal([]byte(stdout), &answer); err != nil {
		t.Fatalf("stdout: %v\n%s", err, stdout)
	}
	return answer
}

// Verifies which requests one command becomes: one with the options as they are for a single mode, and one for each mode
// for All, and for --affected without a mode.
func TestArgsForEachTestMode(t *testing.T) {
	both := func(rest ...string) [][]string {
		return [][]string{
			append(slices.Clone(rest), "--test-mode", "EditMode"),
			append(slices.Clone(rest), "--test-mode", "PlayMode"),
		}
	}
	for _, testCase := range []struct {
		name       string
		args       []string
		isAffected bool
		want       [][]string
	}{
		{"no mode", []string{"--rerun-failed"}, false, [][]string{{"--rerun-failed"}}},
		{"one mode", []string{"--test-mode", "PlayMode"}, false, [][]string{{"--test-mode", "PlayMode"}}},
		{"an unknown mode", []string{"--test-mode", "Both"}, false, [][]string{{"--test-mode", "Both"}}},
		{"all", []string{"--test-mode", "All", "--rerun-failed"}, false, both("--rerun-failed")},
		{"all in lowercase and inline", []string{"--test-mode=all"}, false, both()},
		{"affected without a mode", []string{"--list-only"}, true, both("--list-only")},
		{"affected with a mode", []string{"--test-mode", "EditMode"}, true, [][]string{{"--test-mode", "EditMode"}}},
		{"affected with all", []string{"--test-mode", "All"}, true, both()},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			got, err := argsForEachTestMode(testCase.args, testCase.isAffected)
			if err != nil {
				t.Fatal(err)
			}
			if mustMarshal(t, got) != mustMarshal(t, testCase.want) {
				t.Fatalf("got %v, want %v", got, testCase.want)
			}
		})
	}
}

// Verifies that a failed request for a single mode leaves its error on stderr, and nothing about the compile on stdout.
func TestRunTestsWithoutAnAnswerPrintsOnlyTheError(t *testing.T) {
	project := newAffectedProject(t)
	project.failingStep = "run"

	outcome := project.run()

	project.requireSteps("check", "compile", "run")
	if outcome.code != 1 || outcome.stdout != "" {
		t.Fatalf("outcome = %+v", outcome)
	}
	assertSingleErrorEnvelope(t, []byte(outcome.stderr), "Unity gave up")
}

// Verifies the whole way of a run in both modes: Unity checks both requests before the one compile, runs the EditMode and
// then the PlayMode tests with the other options, and the caller gets one answer.
func TestRunTestsInBothModesGivesOneAnswer(t *testing.T) {
	project := newAffectedProject(t)
	project.answers = map[string]string{"EditMode": passedEditModeAnswer, "PlayMode": passedPlayModeAnswer}

	outcome := project.run("--test-mode", "All", "--timeout-seconds", "30")

	if outcome.code != 0 || outcome.stderr != "" {
		t.Fatalf("outcome = %+v", outcome)
	}
	project.requireSteps("check", "check", "compile", "run", "run")
	project.requireRanModes("EditMode", "PlayMode")
	if project.sent["TimeoutSeconds"] != float64(30) {
		t.Fatalf("the other options must reach Unity: %v", project.sent)
	}
	answer := readBothModes(t, outcome.stdout)
	if !answer.Success || answer.Status != "Passed" || answer.Message != "5 tests passed: 2 EditMode, 3 PlayMode." {
		t.Fatalf("answer = %s", outcome.stdout)
	}
	if answer.TestCount != 5 || *answer.PassedCount != 5 || *answer.FailedCount != 0 || *answer.HasFailures || *answer.NoTestsFound {
		t.Fatalf("counts: %s", outcome.stdout)
	}
	if !strings.HasPrefix(answer.CompileNote, runTestsCompileNote) || answer.CompletedAt != "2026-01-01T00:00:02Z" {
		t.Fatalf("answer = %s", outcome.stdout)
	}
	want := `{"CompletedAt":"2026-01-01T00:00:01Z","FailedCount":0,"InconclusiveCount":0,` +
		`"Message":"Test execution completed with status: Passed","PassedCount":2,"SkippedCount":0,"Status":"Passed","TestCount":2}`
	if got := mustMarshal(t, answer.Modes["EditMode"]); got != want {
		t.Fatalf("EditMode = %s\nwant       %s", got, want)
	}
}

// Verifies that Unity is told in every request of a command for both modes that the other mode is covered, and never in one
// for a single mode, where its advice to try the other mode is right.
func TestRunTestsTellsUnityWhetherTheOtherModeIsCovered(t *testing.T) {
	for mode, want := range map[string]string{"All": "[true,true,true,true]", "PlayMode": "[null,null]"} {
		project := newAffectedProject(t)

		project.run("--test-mode", mode)

		if got := mustMarshal(t, project.coversOtherMode); got != want {
			t.Errorf("--test-mode %s: %s, want %s", mode, got, want)
		}
	}
}

// Verifies that the PlayMode tests run although an EditMode test failed, and that the answer lists the failures of both
// modes together, each with its mode.
func TestRunTestsInBothModesReportsTheFailuresOfBoth(t *testing.T) {
	project := newAffectedProject(t)
	project.answers = map[string]string{"EditMode": failedEditModeAnswer, "PlayMode": failedPlayModeAnswer}

	outcome := project.run("--test-mode", "All")

	project.requireRanModes("EditMode", "PlayMode")
	answer := readBothModes(t, outcome.stdout)
	if outcome.code != 1 || answer.Success || answer.Status != "Failed" ||
		answer.Message != "2 of 5 tests failed: 1 EditMode, 1 PlayMode." {
		t.Fatalf("outcome = %+v", outcome)
	}
	want := `[{"File":"Assets/Tests/DoorTests.cs","FullName":"DoorTests.Opens","Line":6,"Message":"Expected: True","TestMode":"EditMode"},` +
		`{"File":"Assets/PlayTests/DoorPlayTests.cs","FullName":"DoorPlayTests.Swings","Line":9,"Message":"Expected: 90","TestMode":"PlayMode"}]`
	if got := mustMarshal(t, answer.FailedTests); got != want {
		t.Fatalf("FailedTests = %s\nwant          %s", got, want)
	}
	editMode := answer.Modes["EditMode"]
	if editMode["FailedTests"] != nil || editMode["XmlPath"] != "edit.xml" || answer.Modes["PlayMode"]["XmlPath"] != "play.xml" {
		t.Fatalf("Modes must have the rest, and no failure twice: %s", outcome.stdout)
	}
}

// Verifies that the answer starts with the outcome, which a caller that reads only the first lines must not miss.
func TestRunTestsInBothModesStartsWithTheOutcome(t *testing.T) {
	project := newAffectedProject(t)
	project.answers = map[string]string{"EditMode": failedEditModeAnswer, "PlayMode": passedPlayModeAnswer}

	outcome := project.run("--test-mode", "All")

	compact := mustCompact(t, outcome.stdout)
	if want := `{"Success":false,"Status":"Failed","Message":"1 of 5 tests failed: 1 EditMode."`; !strings.HasPrefix(compact, want) {
		t.Fatalf("answer = %s\nwant it to start with %s", compact, want)
	}
}

func mustCompact(t *testing.T, text string) string {
	t.Helper()
	var compact strings.Builder
	for _, line := range strings.Split(text, "\n") {
		compact.WriteString(strings.TrimSpace(line))
	}
	return strings.ReplaceAll(compact.String(), `": `, `":`)
}

// Verifies that a mode that Unity refuses ends the command before the compile and before the other mode runs, with
// Unity's answer as it is.
func TestRunTestsInBothModesStopsWhenUnityRefusesOne(t *testing.T) {
	refused := `{"Success":false,"Status":"ExecutionFailed","Message":"refused"}`
	for _, testCase := range []struct {
		mode  string
		args  []string
		steps []string
	}{
		{"EditMode", nil, []string{"check"}},
		{"PlayMode", nil, []string{"check", "check"}},
		{"PlayMode", []string{"--skip-compile"}, []string{"check", "check"}},
	} {
		t.Run(testCase.mode+strings.Join(testCase.args, ""), func(t *testing.T) {
			project := newAffectedProject(t)
			project.checks = map[string]string{testCase.mode: refused}

			outcome := project.run(append(testCase.args, "--test-mode", "All")...)

			project.requireSteps(testCase.steps...)
			if outcome.code != 1 || mustCompact(t, outcome.stdout) != refused {
				t.Fatalf("outcome = %+v", outcome)
			}
		})
	}
}

// Verifies that --skip-compile leaves out the compile in both modes, and that the answer claims none.
func TestRunTestsInBothModesSkipsTheCompileOnRequest(t *testing.T) {
	project := newAffectedProject(t)
	project.answers = map[string]string{"EditMode": passedEditModeAnswer, "PlayMode": passedPlayModeAnswer}

	outcome := project.run("--test-mode", "All", "--skip-compile")

	project.requireSteps("check", "check", "run", "run")
	if answer := readBothModes(t, outcome.stdout); outcome.code != 0 || answer.CompileNote != "" {
		t.Fatalf("outcome = %+v", outcome)
	}
}

// Verifies that a rerun without a failure in either mode is answered without a compile, and that a failure in one of them
// is enough to go on.
func TestRunTestsInBothModesRerunsWhatEitherModeHas(t *testing.T) {
	for _, testCase := range []struct {
		name        string
		playMode    string
		steps       []string
		wantStatus  string
		wantMessage string
	}{
		{
			"nothing in either", nothingToRerunAnswer,
			[]string{"check", "check"},
			"NothingToRerun",
			"The EditMode run had no failed or inconclusive tests.",
		},
		{
			"something in one", `{"Success":true,"Status":"ReadyToRun"}`,
			[]string{"check", "check", "compile", "run", "run"},
			"Passed",
			"3 tests passed: 3 PlayMode. The EditMode run had no failed or inconclusive tests.",
		},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			project := newAffectedProject(t)
			project.checks = map[string]string{"EditMode": nothingToRerunAnswer, "PlayMode": testCase.playMode}
			project.answers = map[string]string{"EditMode": nothingToRerunAnswer, "PlayMode": passedPlayModeAnswer}

			outcome := project.run("--rerun-failed", "--test-mode", "All")

			project.requireSteps(testCase.steps...)
			answer := readBothModes(t, outcome.stdout)
			if outcome.code != 0 || answer.Status != testCase.wantStatus || answer.Message != testCase.wantMessage {
				t.Fatalf("outcome = %+v", outcome)
			}
		})
	}
}

// Verifies that a rerun whose recorded tests are gone is not hidden by the other mode, also when Unity recovered the
// answer after a domain reload and does not say that it was a rerun.
func TestRunTestsInBothModesFailsWhenTheTestsToRerunAreGone(t *testing.T) {
	for name, playMode := range map[string]string{
		"as Unity answers":                `{"Success":false,"Status":"NoTestsFound","Message":"None of the 2 recorded tests exist any more.","TestCount":0,"RerunTargetCount":2}`,
		"recovered after a domain reload": unmatchedAnswer,
	} {
		t.Run(name, func(t *testing.T) {
			project := newAffectedProject(t)
			project.answers = map[string]string{"EditMode": passedEditModeAnswer, "PlayMode": playMode}

			outcome := project.run("--rerun-failed", "--test-mode", "All")

			answer := readBothModes(t, outcome.stdout)
			want := "2 tests passed: 2 EditMode. None of the PlayMode tests to rerun exist any more; run again without --rerun-failed."
			if outcome.code != 1 || answer.Success || answer.Status != "NoTestsFound" || answer.Message != want {
				t.Fatalf("outcome = %+v", outcome)
			}
			if answer.Modes["PlayMode"]["Message"] == nil {
				t.Fatalf("Unity's message must stay: %s", outcome.stdout)
			}
		})
	}
}

// Verifies that the PlayMode tests stay out when the EditMode run did not end, because Unity may still be busy with it,
// and that the answer says so.
func TestRunTestsInBothModesStopsAfterAModeThatDidNotEnd(t *testing.T) {
	project := newAffectedProject(t)
	project.answers = map[string]string{"EditMode": timedOutAnswer}

	outcome := project.run("--test-mode", "All")

	project.requireSteps("check", "check", "compile", "run")
	answer := readBothModes(t, outcome.stdout)
	if outcome.code != 1 || answer.Status != "ExecutionFailed" ||
		answer.Message != "EditMode: run-tests timed out after 600 seconds. The PlayMode tests were left out." {
		t.Fatalf("outcome = %+v", outcome)
	}
}

// Verifies that the results of the EditMode tests reach the caller when the PlayMode request fails, whose error is on
// stderr.
func TestRunTestsInBothModesKeepsTheFirstResultsWhenTheSecondRequestFails(t *testing.T) {
	project := newAffectedProject(t)
	project.answers = map[string]string{"EditMode": failedEditModeAnswer}
	project.failingStep, project.failingMode = "run", "PlayMode"

	outcome := project.run("--test-mode", "All")

	project.requireSteps("check", "check", "compile", "run", "run")
	answer := readBothModes(t, outcome.stdout)
	if outcome.code != 1 || !strings.Contains(outcome.stderr, "Unity gave up") || answer.Status != "ExecutionFailed" ||
		answer.Message != "PlayMode: the request failed; see the error on stderr. 1 of 2 tests failed: 1 EditMode." {
		t.Fatalf("outcome = %+v", outcome)
	}
	if len(answer.FailedTests) != 1 || !strings.HasPrefix(answer.CompileNote, runTestsCompileNote) {
		t.Fatalf("stdout = %s", outcome.stdout)
	}
}

// Verifies that a failed EditMode request ends the command with its error only.
func TestRunTestsInBothModesEndsWhenTheFirstRequestFails(t *testing.T) {
	project := newAffectedProject(t)
	project.failingStep, project.failingMode = "run", "EditMode"

	outcome := project.run("--test-mode", "All")

	project.requireSteps("check", "check", "compile", "run")
	if outcome.code != 1 || outcome.stdout != "" || strings.Count(outcome.stderr, `"ErrorCode"`) != 1 {
		t.Fatalf("outcome = %+v", outcome)
	}
}

// Verifies that an interrupt while the PlayMode request waits says that the EditMode tests ran.
func TestRunTestsInBothModesInterruptedBetweenThemSaysWhatRan(t *testing.T) {
	useBusyWait(t, fastBusyWaitOptions())
	useRunningUnityProcess(t)
	project := newAffectedProject(t)
	project.answers = map[string]string{"EditMode": passedEditModeAnswer}
	project.failingStep, project.failingMode, project.failure = "run", "PlayMode", refusedBy("screenshot", "run-tests")
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	project.onWait = cancel

	outcome := project.runUnder(ctx, "--test-mode", "All")

	assertReportsEarlierWork(t, hotReloadErrorEnvelope(t, outcome.stderr).Error, "The EditMode tests ran; no PlayMode test ran", "--test-mode PlayMode")
	if answer := readBothModes(t, outcome.stdout); *answer.PassedCount != 2 {
		t.Fatalf("stdout = %s", outcome.stdout)
	}
}

// Verifies that --affected without a mode runs the affected tests of both modes, and that the answer says how many of each
// mode those are and sends nobody to the other mode.
func TestRunTestsAffectedRunsBothModes(t *testing.T) {
	project := newAffectedProject(t)
	counted := func(answer string, counts string) string {
		return strings.TrimSuffix(answer, "}") + `,"AffectedTests":{` + counts + `,"Classes":["DoorTests, Game.Tests"]}}`
	}
	project.answers = map[string]string{
		"EditMode": counted(passedEditModeAnswer, `"SelectedCount":2,"TotalCount":4,"OtherModeCount":3`),
		"PlayMode": counted(passedPlayModeAnswer, `"SelectedCount":3,"TotalCount":5,"OtherModeCount":2`),
	}
	project.write("Assets/Game/Door.cs", "public class Door { int width; }")

	outcome := project.run("--affected")

	project.requireSteps("check", "check", "compile", "assemblies", "run", "run")
	project.requireRanModes("EditMode", "PlayMode")
	project.requireSentClasses([]any{"DoorTests, Game.Tests"})
	requireAffected(t, outcome, map[string]any{
		"ComparedWith": "HEAD", "ChangedFiles": 1, "Selected": "2 of 4 EditMode tests and 3 of 5 PlayMode tests",
	})
	answer := readBothModes(t, outcome.stdout)
	if outcome.code != 0 || answer.TestCount != 5 || strings.Contains(outcome.stdout, "AffectedTests") {
		t.Fatalf("outcome = %+v", outcome)
	}
}

// Verifies that --affected without a changed file says so once for both modes, and compiles nothing.
func TestRunTestsAffectedWithoutAChangeAnswersOnceForBothModes(t *testing.T) {
	project := newAffectedProject(t)
	project.answer = `{"Success":true,"Status":"NothingAffected","Message":"The change can affect no test of this mode.",` +
		`"AffectedTests":{"SelectedCount":0,"TotalCount":2,"OtherModeCount":0,"Classes":[]}}`

	outcome := project.run("--affected")

	project.requireSteps("run", "run")
	want := "No file differs from HEAD, so there is no test to run. " +
		"To cover commits too, pass --since with the branch or commit to compare with."
	if answer := readBothModes(t, outcome.stdout); outcome.code != 0 || answer.Status != "NothingAffected" || answer.Message != want {
		t.Fatalf("outcome = %+v", outcome)
	}
}

// Verifies that the affected PlayMode tests are named and not counted as selected when they did not run: left out after an
// EditMode run that did not end, or because their own request failed or was refused.
func TestRunTestsAffectedNamesTheTestsOfTheModeThatDidNotRun(t *testing.T) {
	const counts = `,"AffectedTests":{"SelectedCount":2,"TotalCount":4,"OtherModeCount":3,"Classes":["DoorTests, Game.Tests"]}}`
	for _, testCase := range []struct {
		name        string
		editMode    string
		playMode    string
		failingStep string
	}{
		{"left out", timedOutAnswer, "", ""},
		{"the request failed", passedEditModeAnswer, "", "run"},
		{"refused", passedEditModeAnswer, `{"Success":false,"Status":"ExecutionFailed","Message":"refused"}`, ""},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			project := newAffectedProject(t)
			project.answers = map[string]string{
				"EditMode": strings.TrimSuffix(testCase.editMode, "}") + counts,
				"PlayMode": testCase.playMode,
			}
			project.failingStep, project.failingMode = testCase.failingStep, "PlayMode"
			project.write("Assets/Game/Door.cs", "public class Door { int width; }")

			outcome := project.run("--affected")

			requireAffected(t, outcome, map[string]any{
				"ComparedWith": "HEAD", "ChangedFiles": 1, "Selected": "2 of 4 EditMode tests",
				"AlsoAffected": "3 PlayMode tests; run again with --test-mode PlayMode",
			})
		})
	}
}

// Verifies that a PlayMode result that was recovered after a domain reload, which has no counts, does not look like tests
// that were left out.
func TestRunTestsAffectedCountsARecoveredModeByWhatTheOtherModeSaw(t *testing.T) {
	project := newAffectedProject(t)
	project.answers = map[string]string{
		"EditMode": strings.TrimSuffix(passedEditModeAnswer, "}") +
			`,"AffectedTests":{"SelectedCount":2,"TotalCount":4,"OtherModeCount":3,"Classes":["DoorTests, Game.Tests"]}}`,
		"PlayMode": passedPlayModeAnswer,
	}
	project.write("Assets/Game/Door.cs", "public class Door { int width; }")

	outcome := project.run("--affected")

	requireAffected(t, outcome, map[string]any{
		"ComparedWith": "HEAD", "ChangedFiles": 1, "Selected": "2 of 4 EditMode tests and 3 PlayMode tests",
	})
}
