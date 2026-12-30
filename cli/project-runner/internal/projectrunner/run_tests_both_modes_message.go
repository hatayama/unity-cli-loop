package projectrunner

import (
	"fmt"
	"slices"
	"strings"
)

// describe says in a few sentences how the tests of the modes went.
func (answers testModeAnswers) describe() string {
	sentences := []string{}
	add := func(sentence string) {
		// Not every message of Unity ends with a period, and the next sentence follows it here.
		sentence = strings.TrimSuffix(sentence, ".") + "."
		if sentence != "." && !slices.Contains(sentences, sentence) {
			sentences = append(sentences, sentence)
		}
	}
	for _, answer := range answers {
		if answer.weight() <= slices.Index(statusesByWeight, runTestsExecutionFailedStatus) {
			add(answer.mode + ": " + answer.Message)
		}
	}
	for _, sentence := range answers.describeResults() {
		add(sentence)
	}
	for _, answer := range answers {
		switch {
		case answer.areRecordedTestsGone():
			add(fmt.Sprintf("None of the %s tests to rerun exist any more; run again without --rerun-failed.", answer.mode))
		case answer.Status == runTestsNothingAffectedStatus, answer.Status == runTestsNothingToRerunStatus:
			add(answer.Message)
		}
	}
	add(answers.describeModesWithoutTests())
	return strings.Join(sentences, " ")
}

func (answers testModeAnswers) describeResults() []string {
	if slices.ContainsFunc(answers, func(answer testModeAnswer) bool { return answer.Status == runTestsListedStatus }) {
		return []string{fmt.Sprintf("Listed %d tests: %s. None were run.",
			answers.total(testModeAnswer.testCount), answers.perMode(testModeAnswer.testCount))}
	}
	sentences := []string{answers.share("failed", testModeAnswer.failedCount)}
	if count := answers.total(testModeAnswer.failedSuiteCount); count > 0 {
		noun := "failures"
		if count == 1 {
			noun = "failure"
		}
		sentences = append(sentences, fmt.Sprintf("%d %s outside the tests, in FailedSuites: %s.",
			count, noun, answers.perMode(testModeAnswer.failedSuiteCount)))
	}
	sentences = append(sentences, answers.share("inconclusive", testModeAnswer.inconclusiveCount))
	if strings.Join(sentences, "") == "" {
		sentences = append(sentences, answers.share("passed", testModeAnswer.passedCount))
	}
	return append(sentences, answers.share("skipped", testModeAnswer.skippedCount))
}

func (answers testModeAnswers) describeModesWithoutTests() string {
	modes := []string{}
	for _, answer := range answers {
		if answer.hasNoTest() {
			modes = append(modes, answer.mode)
		}
	}
	if len(modes) == 0 {
		return ""
	}
	sentence := fmt.Sprintf("No %s test was found", strings.Join(modes, " or "))
	if len(modes) == len(answers) {
		return sentence + "; Modes says more about each."
	}
	return sentence + "."
}

// share says how many of all tests went one way, such as "2 of 5 tests failed: 1 EditMode, 1 PlayMode."; empty for none.
func (answers testModeAnswers) share(outcome string, count func(testModeAnswer) int) string {
	found, all := answers.total(count), answers.total(testModeAnswer.testCount)
	if found == 0 {
		return ""
	}
	amount := fmt.Sprintf("%d of %d", found, all)
	if found == all {
		amount = fmt.Sprintf("%d", all)
	}
	noun := "tests"
	if all == 1 {
		noun = "test"
	}
	return fmt.Sprintf("%s %s %s: %s.", amount, noun, outcome, answers.perMode(count))
}

func (answers testModeAnswers) total(count func(testModeAnswer) int) int {
	total := 0
	for _, answer := range answers {
		total += count(answer)
	}
	return total
}

func (answers testModeAnswers) perMode(count func(testModeAnswer) int) string {
	counts := []string{}
	for _, answer := range answers {
		if own := count(answer); own > 0 {
			counts = append(counts, fmt.Sprintf("%d %s", own, answer.mode))
		}
	}
	return strings.Join(counts, ", ")
}

func (answer testModeAnswer) testCount() int         { return answer.TestCount }
func (answer testModeAnswer) passedCount() int       { return answer.PassedCount }
func (answer testModeAnswer) failedCount() int       { return answer.FailedCount }
func (answer testModeAnswer) skippedCount() int      { return answer.SkippedCount }
func (answer testModeAnswer) inconclusiveCount() int { return answer.InconclusiveCount }
func (answer testModeAnswer) failedSuiteCount() int  { return len(answer.FailedSuites) }
