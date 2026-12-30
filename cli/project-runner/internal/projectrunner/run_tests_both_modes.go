package projectrunner

import (
	"encoding/json"
	"fmt"
	"maps"
	"slices"
	"strings"
)

// Unity's values of Status (RunTestsExecutionStatus) that the answer for both modes depends on.
const (
	runTestsExecutionFailedStatus = "ExecutionFailed"
	runTestsFailedStatus          = "Failed"
	runTestsInconclusiveStatus    = "Inconclusive"
	runTestsPassedStatus          = "Passed"
	runTestsSkippedStatus         = "Skipped"
	runTestsListedStatus          = "Listed"
	runTestsNothingAffectedStatus = "NothingAffected"
	runTestsNothingToRerunStatus  = "NothingToRerun"
	runTestsNoTestsFoundStatus    = "NoTestsFound"
)

// recordedTestsGone stands for NoTestsFound in a rerun: failures were recorded, and their tests no longer exist. Unity
// answers a rerun without a recorded failure with NothingToRerun.
const recordedTestsGone = "RecordedTestsGone"

// statusesByWeight has the statuses in the order in which one of them decides the outcome of both modes. The other mode
// must not hide a failure, and a mode without tests must not hide the results of the other.
var statusesByWeight = []string{
	runTestsExecutionFailedStatus,
	runTestsFailedStatus,
	runTestsInconclusiveStatus,
	recordedTestsGone,
	runTestsPassedStatus,
	runTestsSkippedStatus,
	runTestsListedStatus,
	runTestsNothingAffectedStatus,
	runTestsNothingToRerunStatus,
	runTestsNoTestsFoundStatus,
}

// joinedTestFields are the fields that the answer for both modes has at its top and does not repeat for each mode.
var joinedTestFields = []string{
	"Success", "HasFailures", "NoTestsFound", "Warning", "FailedTests", "FailedSuites", "InconclusiveTests",
	"ClearedPausePointIds",
}

// bothModesAnswer is the one answer to a command for the tests of both modes.
type bothModesAnswer struct {
	Success     bool   `json:"Success"`
	Status      string `json:"Status"`
	Message     string `json:"Message"`
	Warning     string `json:"Warning,omitempty"`
	CompletedAt string `json:"CompletedAt,omitempty"`
	TestCount   int    `json:"TestCount"`
	*testResultCounts
	FailedTests          []json.RawMessage `json:"FailedTests,omitempty"`
	FailedSuites         []json.RawMessage `json:"FailedSuites,omitempty"`
	InconclusiveTests    []json.RawMessage `json:"InconclusiveTests,omitempty"`
	ClearedPausePointIds []string          `json:"ClearedPausePointIds,omitempty"`
	// Modes has the rest of what Unity answered for each mode.
	Modes       map[string]map[string]json.RawMessage `json:"Modes"`
	Affected    *affectedReport                       `json:"Affected,omitempty"`
	CompileNote string                                `json:"CompileNote,omitempty"`
}

// testResultCounts are the fields of a run that a list of tests does not have.
type testResultCounts struct {
	PassedCount       int  `json:"PassedCount"`
	FailedCount       int  `json:"FailedCount"`
	SkippedCount      int  `json:"SkippedCount"`
	InconclusiveCount int  `json:"InconclusiveCount"`
	HasFailures       bool `json:"HasFailures"`
	NoTestsFound      bool `json:"NoTestsFound"`
}

// testModeAnswer is Unity's answer for the tests of one mode.
type testModeAnswer struct {
	mode    string
	isRerun bool
	// fields are all fields of the answer; the ones below are those that the join reads.
	fields map[string]json.RawMessage

	Success              bool
	Status               string
	Message              string
	Warning              string
	CompletedAt          string
	TestCount            int
	PassedCount          int
	FailedCount          int
	SkippedCount         int
	InconclusiveCount    int
	HasFailures          bool
	FailedTests          []json.RawMessage
	FailedSuites         []json.RawMessage
	InconclusiveTests    []json.RawMessage
	ClearedPausePointIds []string
}

type testModeAnswers []testModeAnswer

// joinTestModes makes one answer of the results of the modes.
func joinTestModes(results []testModeResult) (bothModesAnswer, error) {
	answers := make(testModeAnswers, 0, len(results))
	joined := bothModesAnswer{Modes: map[string]map[string]json.RawMessage{}}
	for _, result := range results {
		answer, err := readTestModeAnswer(result)
		if err != nil {
			return bothModesAnswer{}, err
		}
		answers = append(answers, answer)
		if err := joined.addDetails(answer); err != nil {
			return bothModesAnswer{}, err
		}
	}

	deciding := slices.MinFunc(answers, func(first testModeAnswer, second testModeAnswer) int {
		return first.weight() - second.weight()
	})
	joined.Success = deciding.Success
	joined.Status = deciding.Status
	joined.Message = answers.describe()
	joined.TestCount = answers.total(testModeAnswer.testCount)
	joined.testResultCounts = answers.resultCounts(deciding.Status)
	for _, answer := range answers {
		joined.Modes[answer.mode] = answer.rest(deciding.Status)
	}
	return joined, nil
}

func readTestModeAnswer(result testModeResult) (testModeAnswer, error) {
	raw := result.answer
	if len(raw) == 0 {
		raw = json.RawMessage(`{"Status":"` + runTestsExecutionFailedStatus + `","Message":"the request failed; see the error on stderr."}`)
	}
	answer := testModeAnswer{mode: result.mode, isRerun: result.isRerun}
	if err := json.Unmarshal(raw, &answer.fields); err != nil {
		return testModeAnswer{}, err
	}
	if answer.fields == nil {
		return testModeAnswer{}, fmt.Errorf("the response of Unity for the %s tests must be a JSON object", result.mode)
	}
	if err := json.Unmarshal(raw, &answer); err != nil {
		return testModeAnswer{}, err
	}
	return answer, nil
}

// addDetails puts what a mode reports about single tests and pause points into the common lists, and each warning in once.
func (joined *bothModesAnswer) addDetails(answer testModeAnswer) error {
	for _, details := range []struct {
		of   []json.RawMessage
		into *[]json.RawMessage
	}{
		{answer.FailedTests, &joined.FailedTests},
		{answer.FailedSuites, &joined.FailedSuites},
		{answer.InconclusiveTests, &joined.InconclusiveTests},
	} {
		for _, detail := range details.of {
			named, err := attachToResponse(detail, runTestsTestModeParam, answer.mode)
			if err != nil {
				return err
			}
			*details.into = append(*details.into, named)
		}
	}
	joined.ClearedPausePointIds = append(joined.ClearedPausePointIds, answer.ClearedPausePointIds...)
	if !strings.Contains(joined.Warning, answer.Warning) {
		joined.Warning = strings.TrimSpace(joined.Warning + " " + answer.Warning)
	}
	if answer.CompletedAt != "" {
		joined.CompletedAt = answer.CompletedAt
	}
	return nil
}

// weight is the place of the answer among statusesByWeight. A status that is not there comes from a later version of the
// package and decides first, because nobody here knows that it is harmless.
func (answer testModeAnswer) weight() int {
	if answer.areRecordedTestsGone() {
		return slices.Index(statusesByWeight, recordedTestsGone)
	}
	return slices.Index(statusesByWeight, answer.Status)
}

// Why the request decides and not a field of the answer: a result that Unity recovered after a domain reload does not say
// that it was a rerun.
func (answer testModeAnswer) areRecordedTestsGone() bool {
	return answer.isRerun && answer.Status == runTestsNoTestsFoundStatus
}

func (answer testModeAnswer) hasNoTest() bool {
	return !answer.isRerun && answer.Status == runTestsNoTestsFoundStatus
}

// rest is what the common fields leave of the answer. The advice for a mode without tests stays only when the command
// found none at all, because it would fill the answer about the tests of the other mode.
func (answer testModeAnswer) rest(decidingStatus string) map[string]json.RawMessage {
	if answer.hasNoTest() && decidingStatus != runTestsNoTestsFoundStatus {
		return map[string]json.RawMessage{"Status": answer.fields["Status"], "TestCount": answer.fields["TestCount"]}
	}
	rest := maps.Clone(answer.fields)
	maps.DeleteFunc(rest, func(name string, value json.RawMessage) bool {
		isEmpty := slices.Contains([]string{"null", `""`, "[]"}, string(value))
		return isEmpty || slices.Contains(joinedTestFields, name)
	})
	return rest
}

// resultCounts adds up the results; nil for lists of tests, which have none.
func (answers testModeAnswers) resultCounts(decidingStatus string) *testResultCounts {
	hasResults := slices.ContainsFunc(answers, func(answer testModeAnswer) bool { return answer.fields["PassedCount"] != nil })
	if !hasResults {
		return nil
	}
	return &testResultCounts{
		PassedCount:       answers.total(testModeAnswer.passedCount),
		FailedCount:       answers.total(testModeAnswer.failedCount),
		SkippedCount:      answers.total(testModeAnswer.skippedCount),
		InconclusiveCount: answers.total(testModeAnswer.inconclusiveCount),
		HasFailures:       slices.ContainsFunc(answers, func(answer testModeAnswer) bool { return answer.HasFailures }),
		NoTestsFound:      decidingStatus == runTestsNoTestsFoundStatus,
	}
}
