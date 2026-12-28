package clierrors

import (
	"fmt"

	"github.com/hatayama/unity-cli-loop/common/product"
)

// UnityServerNotRespondingError reports that a running Unity Editor accepted a
// connection but its Unity CLI Loop server did not respond in time. Both the
// dispatcher's launch-readiness wait and the runner's connection retry loop
// construct this error, and the shared CORE classifiers turn it into a CLIError.
type UnityServerNotRespondingError struct {
	ProjectRoot string
	Endpoint    string
	Cause       error
	// ForeignBatchPid is the process ID of the Unity that has the project open in batch mode without uloop having
	// started it, or zero when the Editor is any other. Such a process may be a build that never starts the server.
	ForeignBatchPid int
}

func (err UnityServerNotRespondingError) Error() string {
	if err.Cause != nil {
		return fmt.Sprintf("Unity is running but the %s server is not responding: %s", product.DisplayName, err.Cause)
	}
	return "Unity is running but the " + product.DisplayName + " server is not responding"
}

func (err UnityServerNotRespondingError) Unwrap() error {
	return err.Cause
}

// runningClause opens the message with which Unity is running.
func (err UnityServerNotRespondingError) runningClause() string {
	if err.ForeignBatchPid == 0 {
		return "Unity is running for this project"
	}
	return ForeignBatchEditorRunningText(err.ForeignBatchPid)
}

func (err UnityServerNotRespondingError) details() map[string]any {
	details := map[string]any{
		"Endpoint": err.Endpoint,
		"Cause":    err.causeText(),
	}
	if err.ForeignBatchPid != 0 {
		details["ProcessId"] = err.ForeignBatchPid
	}
	return details
}

func (err UnityServerNotRespondingError) causeText() string {
	if err.Cause == nil {
		return ""
	}
	return err.Cause.Error()
}
