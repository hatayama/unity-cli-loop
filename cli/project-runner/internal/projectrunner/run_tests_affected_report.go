package projectrunner

import (
	"encoding/json"
	"errors"
	"fmt"
	"strings"

	"github.com/hatayama/unity-cli-loop/project-runner/internal/affectedtests"
)

const (
	runTestsAffectedField = "Affected"
	// runTestsAffectedTestsField is Unity's answer to the classes it was sent, which the report puts into words.
	runTestsAffectedTestsField = "AffectedTests"
	// runTestsNothingAffectedStatus is Unity's Status when the classes have no test (RunTestsExecutionStatus.NothingAffected).
	runTestsNothingAffectedStatus = "NothingAffected"

	runTestsEditMode = "EditMode"
	runTestsPlayMode = "PlayMode"

	maxScriptsWithoutTests = 10
)

// affectedReport says in the answer of a run with --affected which tests ran and why those.
type affectedReport struct {
	ComparedWith       string   `json:"ComparedWith"`
	ChangedFiles       int      `json:"ChangedFiles"`
	Selected           string   `json:"Selected,omitempty"`
	AlsoAffected       string   `json:"AlsoAffected,omitempty"`
	WholeSuiteReason   string   `json:"WholeSuiteReason,omitempty"`
	NoTestReaches      []string `json:"NoTestReaches,omitempty"`
	NoTestReachesCount int      `json:"NoTestReachesCount,omitempty"`
}

// affectedTestCounts is how the sent classes match the tests that exist. A result that Unity recovered after a domain
// reload has none.
type affectedTestCounts struct {
	SelectedCount  int
	TotalCount     int
	OtherModeCount int
	Classes        []string
}

// describe replaces Unity's counts in the answer by the report.
func (run affectedTestsRun) describe(
	answer json.RawMessage,
	changes affectedtests.Changes,
	selection affectedtests.Selection,
	testMode string,
) (json.RawMessage, error) {
	fields := map[string]json.RawMessage{}
	if err := json.Unmarshal(answer, &fields); err != nil {
		return nil, err
	}
	if fields == nil {
		return nil, errors.New("run-tests response must be a JSON object")
	}
	known := struct {
		Status        string
		AffectedTests *affectedTestCounts
	}{}
	if err := json.Unmarshal(answer, &known); err != nil {
		return nil, err
	}

	report := affectedReport{
		ComparedWith:     changes.ComparedWith(),
		ChangedFiles:     changes.FileCount(),
		WholeSuiteReason: selection.WholeSuiteReason,
	}
	if known.AffectedTests != nil {
		report.setCounts(*known.AffectedTests, testMode)
		report.setScriptsWithoutTests(selection.ScriptsWithoutTests(known.AffectedTests.Classes))
	}
	delete(fields, runTestsAffectedTestsField)
	if err := setField(fields, runTestsAffectedField, report); err != nil {
		return nil, err
	}
	if known.Status == runTestsNothingAffectedStatus && changes.FileCount() == 0 {
		if err := setField(fields, "Message", run.describeNoChange(changes.ComparedWith())); err != nil {
			return nil, err
		}
	}
	return json.Marshal(fields)
}

func (report *affectedReport) setCounts(counts affectedTestCounts, testMode string) {
	report.Selected = fmt.Sprintf("%d of %d %s tests", counts.SelectedCount, counts.TotalCount, testMode)
	if counts.OtherModeCount == 0 {
		return
	}
	otherMode := runTestsPlayMode
	if testMode == runTestsPlayMode {
		otherMode = runTestsEditMode
	}
	report.AlsoAffected = fmt.Sprintf("%s; add --test-mode %s to run them", countTests(counts.OtherModeCount, otherMode), otherMode)
}

func (report *affectedReport) setScriptsWithoutTests(scripts []string) {
	if len(scripts) > maxScriptsWithoutTests {
		report.NoTestReachesCount = len(scripts)
		scripts = scripts[:maxScriptsWithoutTests]
	}
	report.NoTestReaches = scripts
}

func countTests(count int, testMode string) string {
	if count == 1 {
		return fmt.Sprintf("1 %s test", testMode)
	}
	return fmt.Sprintf("%d %s tests", count, testMode)
}

func (run affectedTestsRun) describeNoChange(comparedWith string) string {
	message := fmt.Sprintf("No file differs from %s, so there is no test to run.", comparedWith)
	if run.since != "" {
		return message
	}
	return message + " To cover commits too, pass --since with the branch or commit to compare with."
}

// testModeOf returns the mode of a request the way Unity spells it.
func testModeOf(params map[string]any) string {
	if mode, isSet := params[runTestsTestModeParam].(string); isSet && strings.EqualFold(mode, runTestsPlayMode) {
		return runTestsPlayMode
	}
	return runTestsEditMode
}

func setField(fields map[string]json.RawMessage, name string, value any) error {
	encoded, err := json.Marshal(value)
	if err != nil {
		return err
	}
	fields[name] = encoded
	return nil
}
