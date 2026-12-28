package dispatcher

import (
	"errors"
	"fmt"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// launchForeignBatchEditorError reports that a batch Unity uloop did not start has the project open, so launch changed
// nothing: that process may be a build or a test run.
type launchForeignBatchEditorError struct {
	pid int
}

func (err launchForeignBatchEditorError) Error() string {
	return unityprocess.ForeignBatchEditorError{Pid: err.pid}.Error()
}

func (err launchForeignBatchEditorError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	return clierrors.CLIError{
		ErrorCode: errorCodeUnityProjectAlreadyOpen,
		Phase:     clierrors.ErrorPhaseExecution,
		Message: fmt.Sprintf("A Unity process that uloop did not start (PID %d) has this project open in batch mode. "+
			"uloop does not stop, restart, or reuse it, because it may be a build or a test run.", err.pid),
		Retryable: false,
		// Launch refused before it changed anything.
		SafeToRetry: true,
		ProjectRoot: context.ProjectRoot,
		Command:     context.Command,
		NextActions: []string{
			"The other uloop commands work on it if its server answers: run `uloop status` to check.",
			clierrors.ForeignBatchEditorCloseAction,
		},
		Details: map[string]any{
			"ProcessId": err.pid,
		},
	}
}

// launchForeignBatchEditorRefusal returns the error launch ends with when the lookup met a batch Editor of another tool,
// and nil for any other answer.
func launchForeignBatchEditorRefusal(lookupErr error) error {
	var foreign unityprocess.ForeignBatchEditorError
	if !errors.As(lookupErr, &foreign) {
		return nil
	}
	return launchForeignBatchEditorError{pid: foreign.Pid}
}
