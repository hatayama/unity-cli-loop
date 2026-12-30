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

// describe takes Unity's counts out of the answers, and returns them as a report for the caller.
func (run affectedTestsRun) describe(
	results []testModeResult,
	changes affectedtests.Changes,
	selection affectedtests.Selection,
) (*affectedReport, error) {
	report := &affectedReport{
		ComparedWith:     changes.ComparedWith(),
		ChangedFiles:     changes.FileCount(),
		WholeSuiteReason: selection.WholeSuiteReason,
	}
	countsPerMode := map[string]*affectedTestCounts{}
	for index := range results {
		counts, err := run.takeCounts(&results[index], changes)
		if err != nil {
			return nil, err
		}
		if counts != nil || results[index].hasEnded() {
			countsPerMode[results[index].mode] = counts
		}
		if counts != nil {
			// The classes of one answer are those of both modes.
			report.setScriptsWithoutTests(selection.ScriptsWithoutTests(counts.Classes))
		}
	}
	report.setCounts(countsPerMode)
	return report, nil
}

// takeCounts moves the counts out of an answer; nil when it has none. When no file changed, it also has the answer say so.
func (run affectedTestsRun) takeCounts(result *testModeResult, changes affectedtests.Changes) (*affectedTestCounts, error) {
	if len(result.answer) == 0 {
		return nil, nil
	}
	fields := map[string]json.RawMessage{}
	if err := json.Unmarshal(result.answer, &fields); err != nil {
		return nil, err
	}
	if fields == nil {
		return nil, errors.New("run-tests response must be a JSON object")
	}
	known := struct{ AffectedTests *affectedTestCounts }{}
	if err := json.Unmarshal(result.answer, &known); err != nil {
		return nil, err
	}
	delete(fields, runTestsAffectedTestsField)
	if result.status() == runTestsNothingAffectedStatus && changes.FileCount() == 0 {
		if err := setField(fields, "Message", run.describeNoChange(changes.ComparedWith())); err != nil {
			return nil, err
		}
	}
	answer, err := json.Marshal(fields)
	result.answer = answer
	return known.AffectedTests, err
}

// setCounts says how many tests of the modes in countsPerMode were selected, and how many the change can affect in a mode
// that is not there, because it did not run. A mode without counts is one whose result Unity recovered after a domain
// reload; the other mode knows its number.
func (report *affectedReport) setCounts(countsPerMode map[string]*affectedTestCounts) {
	selected := []string{}
	for _, modes := range [][2]string{{runTestsEditMode, runTestsPlayMode}, {runTestsPlayMode, runTestsEditMode}} {
		mode, otherMode := modes[0], modes[1]
		own, hasRun := countsPerMode[mode]
		other := countsPerMode[otherMode]
		switch {
		case own != nil:
			selected = append(selected, fmt.Sprintf("%d of %d %s tests", own.SelectedCount, own.TotalCount, mode))
		case hasRun && other != nil:
			selected = append(selected, countTests(other.OtherModeCount, mode))
		case other != nil && other.OtherModeCount > 0:
			report.AlsoAffected = fmt.Sprintf("%s; run again with --test-mode %s", countTests(other.OtherModeCount, mode), mode)
		}
	}
	report.Selected = strings.Join(selected, " and ")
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

func setField(fields map[string]json.RawMessage, name string, value any) error {
	encoded, err := json.Marshal(value)
	if err != nil {
		return err
	}
	fields[name] = encoded
	return nil
}
