package clicore

import (
	"context"
	"encoding/json"
	"fmt"
	"io"

	"github.com/hatayama/unity-cli-loop/common/jsonoutput"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
	"github.com/hatayama/unity-cli-loop/common/vibelog"
)

type UnityProcess = unityprocess.UnityProcess

type RestoreFocusFunc = unityprocess.RestoreFocusFunc

type focusResponse struct {
	Success bool   `json:"Success"`
	Message string `json:"Message"`
}

const focusWindowBatchMessage = "The Unity Editor for this project runs in batch mode, which focus-window does not support. A batch Editor is not throttled while unfocused, so no command needs the focus."

type focusWindowDeps struct {
	findRunningUnityProcess func(context.Context, string) (*unityprocess.UnityProcess, error)
	focusUnityProcess       func(context.Context, int) error
}

// focusWindowResult is whether the Editor window was brought forward, with the message focus-window reports.
type focusWindowResult struct {
	focused bool
	message string
}

// RunFocusWindow runs the focus-window command: it focuses the project's Editor window and writes a JSON
// response, to stdout on success and to stderr with exit code 1 otherwise.
func RunFocusWindow(ctx context.Context, projectRoot string, stdout io.Writer, stderr io.Writer) int {
	return runFocusWindow(ctx, projectRoot, stdout, stderr, defaultFocusWindowDeps())
}

func FocusUnityProcess(ctx context.Context, pid int) error {
	return unityprocess.FocusUnityProcess(ctx, pid)
}

func FocusUnityProcessWithRestore(ctx context.Context, pid int) (RestoreFocusFunc, error) {
	return unityprocess.FocusUnityProcessWithRestore(ctx, pid)
}

func defaultFocusWindowDeps() focusWindowDeps {
	return focusWindowDeps{
		findRunningUnityProcess: unityprocess.FindAnyRunningUnityProcess,
		focusUnityProcess:       unityprocess.FocusUnityProcess,
	}
}

func runFocusWindow(ctx context.Context, projectRoot string, stdout io.Writer, stderr io.Writer, deps focusWindowDeps) int {
	result := focusProjectWindow(ctx, projectRoot, deps)
	if !result.focused {
		writeFocusResponse(stderr, false, result.message)
		return 1
	}
	writeFocusResponse(stdout, true, result.message)
	return 0
}

func focusProjectWindow(ctx context.Context, projectRoot string, deps focusWindowDeps) focusWindowResult {
	runningProcess, err := deps.findRunningUnityProcess(ctx, projectRoot)
	if err != nil {
		return focusWindowResult{message: err.Error()}
	}
	if runningProcess == nil {
		return focusWindowResult{message: "No running Unity process found for this project"}
	}
	// Why no focus attempt: a batch Editor starts without a window, so focusing would only activate the app and
	// the command would claim a window it never showed. It also runs unthrottled while unfocused, even with a
	// Game window opened in it, so nothing is lost by not focusing.
	if runningProcess.Batch {
		return focusWindowResult{message: focusWindowBatchMessage}
	}

	correlationID := vibelog.NewCLIVibeCorrelationID()
	logFocusWindowFocusAttempt(projectRoot, runningProcess.Pid, correlationID)
	if err := deps.focusUnityProcess(ctx, runningProcess.Pid); err != nil {
		logFocusWindowFocusFailure(projectRoot, runningProcess.Pid, err, correlationID)
		return focusWindowResult{message: fmt.Sprintf("Failed to focus Unity window: %s", err.Error())}
	}

	logFocusWindowFocusSuccess(projectRoot, runningProcess.Pid, correlationID)
	return focusWindowResult{focused: true, message: fmt.Sprintf("Unity Editor window focused (PID: %d)", runningProcess.Pid)}
}

func writeFocusResponse(writer io.Writer, success bool, message string) {
	response := focusResponse{
		Success: success,
		Message: message,
	}
	encoded, err := json.Marshal(response)
	// A two-field struct cannot fail to marshal; nothing better than silence is left to do if it does.
	if err != nil {
		return
	}
	_, _ = writer.Write(append(jsonoutput.FormatFor(writer, encoded), '\n'))
}

func logFocusWindowFocusAttempt(projectRoot string, pid int, correlationID string) {
	_ = vibelog.WriteCLIVibeLog(projectRoot, vibelog.CLIVibeLogEntry{
		Level:     "INFO",
		Operation: "cli_focus_window_focus_attempt",
		Message:   "Attempting to focus Unity for the focus-window command.",
		Context: map[string]any{
			"command": "focus-window",
			"pid":     pid,
		},
		CorrelationID: correlationID,
	})
}

func logFocusWindowFocusSuccess(projectRoot string, pid int, correlationID string) {
	_ = vibelog.WriteCLIVibeLog(projectRoot, vibelog.CLIVibeLogEntry{
		Level:     "INFO",
		Operation: "cli_focus_window_focus_success",
		Message:   "Focused Unity for the focus-window command.",
		Context: map[string]any{
			"command": "focus-window",
			"pid":     pid,
		},
		CorrelationID: correlationID,
	})
}

func logFocusWindowFocusFailure(projectRoot string, pid int, focusErr error, correlationID string) {
	_ = vibelog.WriteCLIVibeLog(projectRoot, vibelog.CLIVibeLogEntry{
		Level:     "WARNING",
		Operation: "cli_focus_window_focus_failed",
		Message:   "Failed to focus Unity for the focus-window command.",
		Context: map[string]any{
			"command":    "focus-window",
			"pid":        pid,
			"focusError": ErrorMessage(focusErr),
		},
		CorrelationID: correlationID,
	})
}
