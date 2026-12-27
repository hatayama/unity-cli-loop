package projectrunner

import (
	"encoding/json"
	"slices"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/tooldocs"
)

// pausePointCapturedVariablesMode controls how much of each captured variable's data the CLI
// emits. "full" (default) returns every field; "names" drops Value so agents with wide,
// field-heavy classes can pull a lightweight list first and fetch specific values afterward
// (via TryGetCapturedValue or pause-point-status) instead of paying for every value up front.
// "none" leaves the variables and their history out, for a caller that only wants the counts.
type pausePointCapturedVariablesMode string

// Defined from the tooldocs values rather than repeating the literals: the same strings are
// rendered as --captured-variables' accepted values in both option listings.
const (
	pausePointCapturedVariablesModeFull  pausePointCapturedVariablesMode = tooldocs.PausePointCapturedVariablesModeFull
	pausePointCapturedVariablesModeNames pausePointCapturedVariablesMode = tooldocs.PausePointCapturedVariablesModeNames
	pausePointCapturedVariablesModeNone  pausePointCapturedVariablesMode = tooldocs.PausePointCapturedVariablesModeNone
)

func parsePausePointCapturedVariablesMode(value string) (pausePointCapturedVariablesMode, error) {
	switch value {
	case "", string(pausePointCapturedVariablesModeFull):
		return pausePointCapturedVariablesModeFull, nil
	case string(pausePointCapturedVariablesModeNames):
		return pausePointCapturedVariablesModeNames, nil
	case string(pausePointCapturedVariablesModeNone):
		return pausePointCapturedVariablesModeNone, nil
	default:
		return "", clierrors.InvalidValueArgumentError(
			"--"+tooldocs.PausePointCapturedVariablesFlagName, value, "full, names, or none")
	}
}

// shapePausePointCapturedVariables cuts what the hits captured down to what the caller asked for: only
// the requested names, the history in a file, and as much of each variable as mode says.
func shapePausePointCapturedVariables(
	projectRoot string,
	response pausePointStatusResponse,
	mode pausePointCapturedVariablesMode,
	names []string,
	now time.Time,
) pausePointStatusResponse {
	response = filterPausePointCapturedVariablesByName(response, names)
	if mode == pausePointCapturedVariablesModeNone {
		// encodePausePointAnswer leaves the variables and the history out.
		return response
	}

	// The note also covers values that were clipped at an earlier hit, so it is set while the answer
	// still has the history.
	response = applyPausePointCapturedVariablePreviewNote(response)
	response = movePausePointHistoryToFile(projectRoot, response, now)
	if mode == pausePointCapturedVariablesModeNames {
		return stripPausePointCapturedValues(response)
	}
	return response
}

var (
	// The fields a counts-only answer leaves out whatever they hold: the variables, the history, and
	// what describes them.
	pausePointFieldsOnCapturedVariables = []string{
		"CapturedVariables", "CapturedVariableHistory", "HistoryDroppedCount",
		"MaxHistory", "MaxPreviewElements", "MaxCallerFrames",
		"CapturedVariablesTruncated", "CapturedVariablesTruncatedNote",
		"TruncatedVariableNames", "TruncatedVariableCount", "NotCapturableVariables",
	}
	// The fields whose zero, false, or empty list is an answer in itself, not a lack of one.
	pausePointFieldsThatSayZero = []string{
		"Success", "IsEnabled", "HitCount", "MethodEntryCount", "HitWhenSkippedCount",
		"AllExpectationsPassed", "TriggerFailed", "MatchingLogs",
	}
	pausePointEmptyFieldValues = []string{`""`, `[]`, `null`, `false`, `0`}
)

// encodePausePointAnswer turns an answer into JSON. The none mode is for a caller that wants the counts
// in a short answer, so there it also leaves out the fields that are empty.
func encodePausePointAnswer(answer any, mode pausePointCapturedVariablesMode) (json.RawMessage, error) {
	encoded, err := json.Marshal(answer)
	if err != nil || mode != pausePointCapturedVariablesModeNone {
		return encoded, err
	}
	fields, isObject := readResultFields(encoded)
	if !isObject {
		return encoded, nil
	}
	return writeResultFields(slices.DeleteFunc(fields, isLeftOutOfCountsOnlyAnswer)), nil
}

func isLeftOutOfCountsOnlyAnswer(field resultField) bool {
	if slices.Contains(pausePointFieldsOnCapturedVariables, field.name) {
		return true
	}
	return !slices.Contains(pausePointFieldsThatSayZero, field.name) &&
		slices.Contains(pausePointEmptyFieldValues, string(field.value))
}

// stripPausePointCapturedValues removes Value from every captured variable, leaving
// Name/Scope/TypeName as the lightweight result.
func stripPausePointCapturedValues(response pausePointStatusResponse) pausePointStatusResponse {
	response.CapturedVariables = stripPausePointCapturedVariableValues(response.CapturedVariables)

	history := make([]pausePointCapturedHistoryFrame, len(response.CapturedVariableHistory))
	for index, frame := range response.CapturedVariableHistory {
		frame.CapturedVariables = stripPausePointCapturedVariableValues(frame.CapturedVariables)
		history[index] = frame
	}
	response.CapturedVariableHistory = history

	return response
}

func stripPausePointCapturedVariableValues(variables []pausePointCapturedVariable) []pausePointCapturedVariable {
	stripped := make([]pausePointCapturedVariable, len(variables))
	for index, variable := range variables {
		variable.Value = nil
		stripped[index] = variable
	}
	return stripped
}
