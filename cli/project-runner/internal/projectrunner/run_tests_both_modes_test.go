package projectrunner

import (
	"encoding/json"
	"strings"
	"testing"
)

func joinForTest(t *testing.T, editMode string, playMode string) bothModesOutcome {
	t.Helper()
	joined, err := joinTestModes([]testModeResult{
		{mode: "EditMode", answer: json.RawMessage(editMode)},
		{mode: "PlayMode", answer: json.RawMessage(playMode)},
	})
	if err != nil {
		t.Fatal(err)
	}
	return readBothModes(t, mustMarshal(t, joined))
}

// Verifies which outcome and which message the answers of two modes make together.
func TestJoinTestModesDecidesTheOutcome(t *testing.T) {
	const (
		nothingAffected = `{"Success":true,"Status":"NothingAffected","Message":"The change can affect no EditMode test.","TestCount":0}`
		inconclusive    = `{"Success":false,"Status":"Inconclusive","Message":"m","TestCount":2,"PassedCount":1,"InconclusiveCount":1}`
		partlySkipped   = `{"Success":true,"Status":"Passed","Message":"m","TestCount":3,"PassedCount":1,"SkippedCount":2}`
		allSkipped      = `{"Success":false,"Status":"Skipped","Message":"Test execution completed with status: Skipped","TestCount":1,"SkippedCount":1}`
		failedTeardown  = `{"Success":false,"Status":"Failed","Message":"m","TestCount":2,"PassedCount":2,"FailedCount":0,"FailedSuites":[{"FullName":"DoorTests"}]}`
		unknown         = `{"Success":false,"Status":"Canceled","Message":"Somebody stopped it.","TestCount":0}`
		compiling       = `{"Success":false,"Status":"ExecutionFailed","Message":"Unity is compiling","TestCount":0}`
	)
	for _, testCase := range []struct {
		name        string
		editMode    string
		playMode    string
		wantSuccess bool
		wantStatus  string
		wantMessage string
	}{
		{"both pass", passedEditModeAnswer, passedPlayModeAnswer, true, "Passed", "5 tests passed: 2 EditMode, 3 PlayMode."},
		{"one fails", passedEditModeAnswer, failedPlayModeAnswer, false, "Failed", "1 of 5 tests failed: 1 PlayMode."},
		{"one has no test", unmatchedAnswer, passedPlayModeAnswer, true, "Passed", "3 tests passed: 3 PlayMode. No EditMode test was found."},
		{"neither has a test", unmatchedAnswer, unmatchedAnswer, false, "NoTestsFound", "No EditMode or PlayMode test was found; Modes says more about each."},
		{"one did not end", passedEditModeAnswer, timedOutAnswer, false, "ExecutionFailed", "PlayMode: run-tests timed out after 600 seconds. 2 tests passed: 2 EditMode."},
		{"one is inconclusive", inconclusive, passedPlayModeAnswer, false, "Inconclusive", "1 of 5 tests inconclusive: 1 EditMode."},
		{"one fails and one is inconclusive", inconclusive, failedPlayModeAnswer, false, "Failed", "1 of 5 tests failed: 1 PlayMode. 1 of 5 tests inconclusive: 1 EditMode."},
		{"some are skipped", passedEditModeAnswer, partlySkipped, true, "Passed", "3 of 5 tests passed: 2 EditMode, 1 PlayMode. 2 of 5 tests skipped: 2 PlayMode."},
		{"all of one are skipped", passedEditModeAnswer, allSkipped, true, "Passed", "2 of 3 tests passed: 2 EditMode. 1 of 3 tests skipped: 1 PlayMode."},
		{"only a teardown fails", failedTeardown, passedPlayModeAnswer, false, "Failed", "1 failure outside the tests, in FailedSuites: 1 EditMode."},
		{"nothing is affected in one", nothingAffected, passedPlayModeAnswer, true, "Passed", "3 tests passed: 3 PlayMode. The change can affect no EditMode test."},
		{"nothing is affected and no test", nothingAffected, unmatchedAnswer, true, "NothingAffected", "The change can affect no EditMode test. No PlayMode test was found."},
		{"a status of a later version", passedEditModeAnswer, unknown, false, "Canceled", "PlayMode: Somebody stopped it. 2 tests passed: 2 EditMode."},
		{"a message without a period", passedEditModeAnswer, compiling, false, "ExecutionFailed", "PlayMode: Unity is compiling. 2 tests passed: 2 EditMode."},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			answer := joinForTest(t, testCase.editMode, testCase.playMode)

			if answer.Success != testCase.wantSuccess || answer.Status != testCase.wantStatus || answer.Message != testCase.wantMessage {
				t.Fatalf("got  %v %s %q\nwant %v %s %q", answer.Success, answer.Status, answer.Message,
					testCase.wantSuccess, testCase.wantStatus, testCase.wantMessage)
			}
		})
	}
}

// Verifies that a mode without a test takes one line when the other mode has something to say, and that its advice stays
// when neither has a test.
func TestJoinTestModesKeepsTheAdviceOnlyWhenNoTestWasFound(t *testing.T) {
	short := joinForTest(t, unmatchedAnswer, passedPlayModeAnswer).Modes["EditMode"]
	if got := mustMarshal(t, short); got != `{"Status":"NoTestsFound","TestCount":0}` {
		t.Fatalf("EditMode = %s", got)
	}

	full := joinForTest(t, unmatchedAnswer, unmatchedAnswer).Modes["EditMode"]
	if full["UnfilteredTestCount"] != float64(7) || full["Message"] == nil || full["NoTestsFoundExplanation"] == nil {
		t.Fatalf("EditMode = %s", mustMarshal(t, full))
	}
}

// Verifies that a list for both modes counts the tests, gives each list, and has no fields about results.
func TestJoinTestModesOfLists(t *testing.T) {
	list := func(mode string, path string) string {
		return `{"Success":true,"Status":"Listed","Message":"Listed 2 ` + mode + ` test(s); none were run.","TestCount":2,` +
			`"Categories":[{"Name":"Smoke","TestCount":1}],"TestNames":["A.B","A.C"],"ListPath":"` + path + `"}`
	}

	answer := joinForTest(t, list("EditMode", "edit.json"), list("PlayMode", "play.json"))

	if !answer.Success || answer.Status != "Listed" || answer.TestCount != 4 ||
		answer.Message != "Listed 4 tests: 2 EditMode, 2 PlayMode. None were run." {
		t.Fatalf("answer = %+v", answer)
	}
	if answer.PassedCount != nil || answer.HasFailures != nil || answer.NoTestsFound != nil {
		t.Fatalf("a list has no results: %+v", answer)
	}
	if answer.Modes["EditMode"]["ListPath"] != "edit.json" || answer.Modes["PlayMode"]["TestNames"] == nil {
		t.Fatalf("Modes = %+v", answer.Modes)
	}
}

// Verifies that a warning both modes give appears once, and that different ones both appear.
func TestJoinTestModesGivesEachWarningOnce(t *testing.T) {
	warn := func(answer string, warning string) string {
		return strings.TrimSuffix(answer, "}") + `,"Warning":"` + warning + `"}`
	}

	same := joinForTest(t, warn(passedEditModeAnswer, "Patches were live."), warn(passedPlayModeAnswer, "Patches were live."))
	different := joinForTest(t, warn(passedEditModeAnswer, "Patches were live."), warn(passedPlayModeAnswer, "It reloaded."))

	if same.Warning != "Patches were live." || different.Warning != "Patches were live. It reloaded." {
		t.Fatalf("warnings = %q and %q", same.Warning, different.Warning)
	}
	if same.Modes["EditMode"]["Warning"] != nil {
		t.Fatalf("Modes must not repeat the warning: %+v", same.Modes)
	}
}

// Verifies that the pause points that either mode cleared are named, also those of a mode without a test, whose advice is
// left out.
func TestJoinTestModesNamesTheClearedPausePointsOfBoth(t *testing.T) {
	cleared := func(answer string, id string) string {
		return strings.TrimSuffix(answer, "}") + `,"ClearedPausePointIds":["` + id + `"]}`
	}

	answer := joinForTest(t, cleared(unmatchedAnswer, "door"), cleared(passedPlayModeAnswer, "bird"))

	if got := mustMarshal(t, answer.ClearedPausePointIds); got != `["door","bird"]` {
		t.Fatalf("ClearedPausePointIds = %s", got)
	}
	if answer.Modes["PlayMode"]["ClearedPausePointIds"] != nil {
		t.Fatalf("Modes must not repeat them: %+v", answer.Modes)
	}
}

// Verifies that the inconclusive tests and the failed suites of both modes come together too.
func TestJoinTestModesListsInconclusiveTestsAndFailedSuites(t *testing.T) {
	answer := joinForTest(t,
		`{"Success":false,"Status":"Inconclusive","TestCount":1,"InconclusiveCount":1,"InconclusiveTests":[{"FullName":"A.B","Message":"no device"}]}`,
		`{"Success":false,"Status":"Failed","TestCount":1,"PassedCount":1,"FailedSuites":[{"FullName":"C","Message":"teardown"}]}`)

	if got := mustMarshal(t, answer.InconclusiveTests); got != `[{"FullName":"A.B","Message":"no device","TestMode":"EditMode"}]` {
		t.Fatalf("InconclusiveTests = %s", got)
	}
	if got := mustMarshal(t, answer.FailedSuites); got != `[{"FullName":"C","Message":"teardown","TestMode":"PlayMode"}]` {
		t.Fatalf("FailedSuites = %s", got)
	}
	if len(answer.Modes["EditMode"]) == 0 || answer.Modes["EditMode"]["InconclusiveTests"] != nil {
		t.Fatalf("Modes = %+v", answer.Modes)
	}
}

// Verifies that an answer that is no JSON object is an error and not an empty result.
func TestJoinTestModesRefusesAnAnswerThatIsNoObject(t *testing.T) {
	_, err := joinTestModes([]testModeResult{{mode: "EditMode", answer: json.RawMessage(`null`)}})
	if err == nil {
		t.Fatal("expected an error")
	}
}
