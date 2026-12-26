package projectrunner

import (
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

// applyPausePointCapturedVariablesMode cuts the captured variables, history frames included, down to
// what mode asks for.
func applyPausePointCapturedVariablesMode(
	response pausePointStatusResponse,
	mode pausePointCapturedVariablesMode,
) pausePointStatusResponse {
	switch mode {
	case pausePointCapturedVariablesModeNames:
		return stripPausePointCapturedValues(response)
	case pausePointCapturedVariablesModeNone:
		return dropPausePointCapturedVariables(response)
	default:
		return response
	}
}

// dropPausePointCapturedVariables leaves out every captured variable and every history frame.
func dropPausePointCapturedVariables(response pausePointStatusResponse) pausePointStatusResponse {
	response.CapturedVariables = []pausePointCapturedVariable{}
	response.CapturedVariableHistory = []pausePointCapturedHistoryFrame{}
	// The note sends the reader to the latest hit's variables, which were just left out.
	response.CapturedVariableHistoryNote = ""
	return response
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
