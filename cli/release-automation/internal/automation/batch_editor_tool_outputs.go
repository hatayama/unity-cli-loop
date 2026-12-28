package automation

import (
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"io/fs"
	"os"
	"path/filepath"
	"strconv"
	"strings"
)

// BatchEditorToolOutputsOptions configures RunBatchEditorToolOutputsCheck.
type BatchEditorToolOutputsOptions struct {
	// OutputDir is the directory scripts/capture-batch-editor-tool-outputs.sh wrote.
	OutputDir string
	// SummaryPath, when set, gets the report appended after its current content (the GitHub job summary).
	SummaryPath string
	// Platform is the operating system the capture ran on, as runtime.GOOS names it. On linux the capture script also
	// restarts the Editor with no X display, so those steps are expected too.
	Platform string
}

// batchEditorCheckScenePath is the scene the capture script opens. Its overlay marks are what the capture checks
// look for.
const batchEditorCheckScenePath = "Assets/Scenes/GameViewCaptureCheckScene.unity"

// batchEditorResponse holds the fields the checks read from a command's JSON response. Each command fills only its
// own fields and leaves the rest at their zero values.
type batchEditorResponse struct {
	// Success is nil for a command whose response has no Success field, such as control-play-mode.
	Success *bool
	Message string
	Ready   bool
	Result  any
	// IsPlaying is a pointer because a missing field must fail the stop steps, which expect false.
	IsPlaying         *bool
	Screenshots       []batchEditorScreenshot
	Width             int
	Height            int
	EncodedFrameCount int
	OutputPath        string
	TimelineSheetPath string
	PassedCount       int
	FailedCount       int
	SkippedCount      int
	View              string
	CurrentWidth      int
	CurrentHeight     int
	Restarted         bool
	AlreadyRunning    bool
	NoGraphics        bool
	Current           string
	State             string
	Results           []batchEditorNamedObject
	Hierarchy         []batchEditorHierarchy
	// DisplayedCount is a pointer because the step after the clear expects zero, which a missing field must not give.
	DisplayedCount *int
	// Dialogs is a pointer because a missing field must fail, while the expected list is empty.
	Dialogs           *[]struct{ Title string }
	PressEdgeObserved bool
	Action            string
	GameViewWidth     float64
	GameViewHeight    float64
	// InjectedUnityPositionX and Y are where the click reached the game, counted from the bottom left.
	InjectedUnityPositionX  float64
	InjectedUnityPositionY  float64
	InterruptedByPausePoint bool
	// HitGameObjectName is the UI element a simulate-mouse-ui click reached, empty when it reached none.
	HitGameObjectName string
	ResumedFromPause  bool
	// IsPaused is a pointer for the same reason as IsPlaying: the resume step expects false.
	IsPaused        *bool
	Watches         []batchEditorWatch
	ClearedCount    int
	Outcome         string
	RunningToolName string
}

// batchEditorScreenshot is one capture in a screenshot response. GameViewWidth and GameViewHeight are the size that
// coordinates read off the image are sent back in, and ImageToInputOffsetY is the shift between the two.
type batchEditorScreenshot struct {
	ImagePath           string
	Width               int
	Height              int
	GameViewWidth       float64
	GameViewHeight      float64
	ImageToInputOffsetY float64
}

// batchEditorStep is one command the capture script runs, with the judgement its saved output must pass.
type batchEditorStep struct {
	name  string
	judge func(output batchEditorStepOutput) error
}

// batchEditorStepOutput is what the capture script saved from one command.
type batchEditorStepOutput struct {
	exitCode int
	stdout   string
	stderr   string
}

// batchEditorStepResult is one report row. An empty failure means the step passed.
type batchEditorStepResult struct {
	name    string
	failure string
}

// batchEditorSteps mirrors the command order in scripts/capture-batch-editor-tool-outputs.sh. A step added there
// needs a row here; until it has one, the check fails on its saved exit code instead of ignoring it.
func batchEditorSteps() []batchEditorStep {
	return []batchEditorStep{
		{name: "launch", judge: respondsWith(checkLaunchResponse)},
		{name: "open-scene", judge: respondsWith(checkOpenSceneResponse)},
		{name: "play", judge: respondsWith(playModeCheck(true))},
		{name: "screenshot-without-view", judge: respondsWith(screenshotCheck(640, 480))},
		{name: "record-without-view", judge: respondsWith(recordingCheck(640, 480))},
		{name: "stop", judge: respondsWith(playModeCheck(false))},
		{name: "keeper-tests", judge: respondsWith(checkTestRunResponse)},
		{name: "play-again", judge: respondsWith(playModeCheck(true))},
		{name: "set-size", judge: respondsWith(gameViewSizeCheck("None", 1000, 400))},
		{name: "screenshot-at-set-size", judge: respondsWith(screenshotCheck(1000, 400))},
		{name: "record-at-set-size", judge: respondsWith(recordingCheck(1000, 400))},
		{name: "click-at-set-size", judge: respondsWith(clickCheck(clickAim{viewWidth: 1000, viewHeight: 400, x: 900, y: 300}))},
		{name: "open-view", judge: respondsWith(gameViewCheck("GameView"))},
		{name: "size-view", judge: respondsWith(gameViewSizeCheck("GameView", 800, 500))},
		{name: "screenshot-with-view", judge: respondsWith(screenshotCheck(800, 500))},
		{name: "close-view", judge: respondsWith(resultCheck("closed"))},
		{name: "screenshot-after-view-closed", judge: respondsWith(screenshotCheck(1000, 400))},
		{name: "reset-size", judge: respondsWith(gameViewSizeCheck("None", 640, 480))},
		{name: "screenshot-after-reset", judge: respondsWith(screenshotCheck(640, 480))},
		{name: "stop-again", judge: respondsWith(playModeCheck(false))},
		{name: "restart", judge: respondsWith(checkRestartResponse)},
		{name: "launch-again", judge: respondsWith(checkLaunchAgainResponse)},
		{name: "debug-optimization", judge: respondsWith(checkDebugOptimizationResponse)},
		{name: "status", judge: respondsWith(checkStatusResponse)},
		{name: "compile", judge: respondsWith(checkSucceeded)},
		{name: "list", judge: printsText("hot-reload\n")},
		{name: "sync", judge: printsText("Tools synced")},
		{name: "hello-world", judge: respondsWith(messageCheck("Hello, Batch!"))},
		{name: "method-tool", judge: respondsWith(resultCheck("[Batch 1 Batch 2]"))},
		{name: "set-size-before-first-camera", judge: respondsWith(gameViewSizeCheck("None", 1000, 400))},
		{name: "play-before-first-camera", judge: respondsWith(playModeCheck(true))},
		{name: "first-camera-size", judge: respondsWith(resultCheck("1000x400"))},
		{name: "stop-after-first-camera", judge: respondsWith(playModeCheck(false))},
		{name: "reset-size-after-first-camera", judge: respondsWith(gameViewSizeCheck("None", 640, 480))},
		{name: "open-scene-again", judge: respondsWith(checkOpenSceneResponse)},
		{name: "find-game-objects", judge: respondsWith(checkFindGameObjectsResponse)},
		{name: "get-hierarchy", judge: respondsWith(checkHierarchyResponse)},
		{name: "write-log", judge: respondsWith(checkSucceeded)},
		{name: "get-logs", judge: respondsWith(logsCheck(1))},
		{name: "clear-console", judge: respondsWith(checkSucceeded)},
		{name: "get-logs-after-clear", judge: respondsWith(logsCheck(0))},
		{name: "get-dialogs", judge: listsNoDialogs},
		{name: "screenshot-in-edit-mode", judge: respondsWith(screenshotCheck(640, 480))},
		{name: "refuse-focus-window", judge: refusesWith("runs in batch mode")},
		{name: "refuse-edit-mode-annotation", judge: refusesWith("only in Play Mode")},
		{name: "refuse-window-capture", judge: refusesWith("runs in batch mode")},
		{name: "refuse-window-recording", judge: refusesWith("runs in batch mode")},
		{name: "play-for-input", judge: respondsWith(playModeCheck(true))},
		{name: "simulate-keyboard", judge: respondsWith(checkKeyPressResponse)},
		{name: "simulate-mouse-input", judge: respondsWith(clickCheck(clickAim{viewWidth: 640, viewHeight: 480, x: 100, y: 100}))},
		{name: "pause", judge: respondsWith(pausedCheck(true))},
		{name: "enable-watch", judge: respondsWith(checkSucceeded)},
		{name: "step-frame", judge: respondsWith(pausedCheck(true))},
		{name: "get-watch-values", judge: respondsWith(checkWatchValuesResponse)},
		{name: "clear-watch", judge: respondsWith(checkClearWatchResponse)},
		{name: "resume", judge: respondsWith(checkResumeResponse)},
		{name: "no-view-after-resume", judge: respondsWith(gameViewCheck("None"))},
		{name: "stop-after-input", judge: respondsWith(playModeCheck(false))},
		{name: "clear-console-after-play", judge: respondsWith(checkSucceeded)},
		{name: "get-logs-of-empty-console", judge: respondsWith(logsCheck(0))},
		{name: "write-log-to-lose", judge: respondsWith(checkSucceeded)},
		{name: "clear-console-again", judge: respondsWith(checkSucceeded)},
		{name: "get-logs-after-lost-log", judge: respondsWith(messageCheck("The Console no longer holds"))},
		{name: "use-default-play-settings", judge: respondsWith(resultCheck("default"))},
		{name: "play-with-reload", judge: respondsWith(playModeCheck(true))},
		{name: "runs-in-background", judge: respondsWith(resultCheck("on"))},
		{name: "release-absent-pause", judge: respondsWith(resultCheck("released"))},
		{name: "no-view-after-release", judge: respondsWith(gameViewCheck("None"))},
		{name: "stop-after-reload", judge: respondsWith(playModeCheck(false))},
		{name: "write-log-after-reload", judge: respondsWith(checkSucceeded)},
		{name: "get-logs-across-reload", judge: respondsWith(laterLogsCheck(1))},
		{name: "project-setting-after-play", judge: respondsWith(resultCheck("off"))},
		{name: "restore-play-settings", judge: respondsWith(resultCheck("restored"))},
		{name: "edit-mode-tests", judge: respondsWith(testSuiteCheck(1))},
		{name: "play-mode-tests", judge: respondsWith(testSuiteCheck(minimumPlayModeTests))},
		{name: "harness-key-state-after-pause-interruption", judge: harnessPassed},
		{name: "harness-pause-point-trigger", judge: harnessPassed},
		{name: "harness-resume-play-paused-arm", judge: harnessPassed},
		{name: "harness-physics-callback-existing-instance", judge: harnessPassed},
		{name: "harness-annotated-screenshot-mismatch", judge: harnessPassed},
		{name: "harness-hot-reload", judge: harnessPassed},
		{name: "harness-hot-reload-added-member", judge: harnessPassed},
		{name: "harness-hot-reload-signature-change", judge: harnessPassed},
		{name: "harness-hot-reload-wired-value-persistence", judge: harnessPassed},
		{name: "harness-patched-method-pause-point-capture", judge: harnessPassed},
		{name: "no-view-after-harnesses", judge: respondsWith(gameViewCheck("None"))},
		{name: "cancelled-tests", judge: refusesWith("TOOL_CANCELLED")},
		{name: "cancel", judge: respondsWith(checkCancelResponse)},
	}
}

// RunBatchEditorToolOutputsCheck judges the outputs of one capture script run, prints a Markdown report, and returns
// the exit code: 0 when every step passed, 1 when any step failed, 2 when the outputs or the summary cannot be used.
func RunBatchEditorToolOutputsCheck(stdout io.Writer, stderr io.Writer, options BatchEditorToolOutputsOptions) int {
	info, err := os.Stat(options.OutputDir)
	if err != nil || !info.IsDir() {
		// Why not %q: it escapes every backslash, so a Windows path would no longer read as the path that was passed.
		_, _ = fmt.Fprintf(stderr, "check-batch-editor-tool-outputs: %s is not a directory of capture outputs\n", options.OutputDir)
		return 2
	}

	results := evaluateBatchEditorSteps(options.OutputDir, options.Platform)
	report := formatBatchEditorReport(readRendererLine(options.OutputDir), results)
	_, _ = fmt.Fprint(stdout, report)
	if options.SummaryPath != "" {
		if err := appendToFile(options.SummaryPath, report); err != nil {
			_, _ = fmt.Fprintln(stderr, "check-batch-editor-tool-outputs:", err)
			return 2
		}
	}
	for _, result := range results {
		if result.failure != "" {
			return 1
		}
	}
	return 0
}

func evaluateBatchEditorSteps(outputDir string, platform string) []batchEditorStepResult {
	steps := batchEditorStepsFor(platform, outputDir)
	known := make(map[string]bool, len(steps))
	results := make([]batchEditorStepResult, 0, len(steps))
	for _, step := range steps {
		known[step.name] = true
		results = append(results, batchEditorStepResult{name: step.name, failure: evaluateBatchEditorStep(outputDir, step)})
	}
	return append(results, unknownBatchEditorSteps(outputDir, known)...)
}

func evaluateBatchEditorStep(outputDir string, step batchEditorStep) string {
	exitCode, failure := readStepExitCode(outputDir, step.name)
	if failure != "" {
		return failure
	}
	// Why a missing file is read as empty: the exit code already says the command ran, and an empty response then
	// fails as not JSON, which says more than a file error.
	stdout, _ := os.ReadFile(filepath.Join(outputDir, step.name+".stdout"))
	stderr, _ := os.ReadFile(filepath.Join(outputDir, step.name+".stderr"))
	output := batchEditorStepOutput{exitCode: exitCode, stdout: string(stdout), stderr: string(stderr)}
	if err := step.judge(output); err != nil {
		return err.Error()
	}
	return ""
}

// respondsWith passes a command that exited 0 with a JSON response that check accepts.
func respondsWith(check func(batchEditorResponse) error) func(batchEditorStepOutput) error {
	return func(output batchEditorStepOutput) error {
		if output.exitCode != 0 {
			return exitError(output, failureHint(output))
		}
		var response batchEditorResponse
		if err := decodeLastJSONLine(output.stdout, &response); err != nil {
			return err
		}
		if response.Success != nil && !*response.Success {
			return errors.New("the command reported a failure: " + truncateHint(response.Message))
		}
		return check(response)
	}
}

// readStepExitCode returns the saved exit code, or a failure text when the step never ran or the code is unreadable.
func readStepExitCode(outputDir string, stepName string) (int, string) {
	content, err := os.ReadFile(filepath.Join(outputDir, stepName+".exit"))
	if errors.Is(err, fs.ErrNotExist) {
		return 0, "not run: no exit code was saved"
	}
	if err != nil {
		return 0, "exit code unreadable: " + err.Error()
	}
	exitCode, err := strconv.Atoi(strings.TrimSpace(string(content)))
	if err != nil {
		return 0, fmt.Sprintf("exit code unreadable: %q", strings.TrimSpace(string(content)))
	}
	return exitCode, ""
}

// unknownBatchEditorSteps fails every saved step that batchEditorSteps does not list, so a step added to the capture
// script without a check cannot pass unnoticed.
func unknownBatchEditorSteps(outputDir string, known map[string]bool) []batchEditorStepResult {
	exitFiles, _ := filepath.Glob(filepath.Join(outputDir, "*.exit"))
	results := []batchEditorStepResult{}
	for _, exitFile := range exitFiles {
		name := strings.TrimSuffix(filepath.Base(exitFile), ".exit")
		if known[name] {
			continue
		}
		results = append(results, batchEditorStepResult{name: name, failure: "no check for this step: add it to batchEditorSteps"})
	}
	return results
}

// failureHint names why a command failed: its response's Message when it has one, otherwise the first line it
// wrote to stderr.
func failureHint(output batchEditorStepOutput) string {
	var response batchEditorResponse
	if decodeLastJSONLine(output.stdout, &response) == nil && response.Message != "" {
		return truncateHint(response.Message)
	}
	for _, line := range strings.Split(output.stderr, "\n") {
		if strings.TrimSpace(line) != "" {
			return truncateHint(strings.TrimSpace(line))
		}
	}
	return "no response and no stderr output"
}

func truncateHint(hint string) string {
	const maxHintLength = 200
	if len(hint) <= maxHintLength {
		return hint
	}
	return hint[:maxHintLength] + "..."
}

// decodeLastJSONLine decodes the last non-empty line of output. Why the last line: launch prints progress lines
// before its JSON response; every other command prints only the response.
func decodeLastJSONLine(output string, response *batchEditorResponse) error {
	lines := strings.Split(strings.TrimSpace(output), "\n")
	last := strings.TrimSpace(lines[len(lines)-1])
	if err := json.Unmarshal([]byte(last), response); err != nil {
		return fmt.Errorf("response is not JSON: %q", truncateHint(last))
	}
	return nil
}

func checkLaunchResponse(response batchEditorResponse) error {
	if !response.Ready {
		return fmt.Errorf("the Editor did not become ready: %s", response.Message)
	}
	return nil
}

func checkOpenSceneResponse(response batchEditorResponse) error {
	if response.Result != batchEditorCheckScenePath {
		return fmt.Errorf("the open scene is %q, want %q", response.Result, batchEditorCheckScenePath)
	}
	return nil
}

func playModeCheck(wantPlaying bool) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if response.IsPlaying == nil {
			return errors.New("the response has no IsPlaying field")
		}
		if *response.IsPlaying == wantPlaying {
			return nil
		}
		if wantPlaying {
			return errors.New("the Editor did not enter Play Mode (IsPlaying is false)")
		}
		return errors.New("the Editor did not leave Play Mode (IsPlaying is true)")
	}
}

func screenshotCheck(width int, height int) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if len(response.Screenshots) != 1 {
			return fmt.Errorf("want one screenshot, got %d", len(response.Screenshots))
		}
		shot := response.Screenshots[0]
		if shot.Width != width || shot.Height != height {
			return fmt.Errorf("capture is %dx%d, want %dx%d", shot.Width, shot.Height, width, height)
		}
		if shot.GameViewWidth != float64(width) || shot.GameViewHeight != float64(height) {
			return fmt.Errorf("the capture reports a %gx%g view, want %dx%d", shot.GameViewWidth, shot.GameViewHeight, width, height)
		}
		if shot.ImageToInputOffsetY != 0 {
			return fmt.Errorf("the capture reports an input offset of %g, want 0", shot.ImageToInputOffsetY)
		}
		return checkCaptureMarks(shot.ImagePath, width, height)
	}
}

func recordingCheck(width int, height int) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if response.Width != width || response.Height != height {
			return fmt.Errorf("recording is %dx%d, want %dx%d", response.Width, response.Height, width, height)
		}
		if response.EncodedFrameCount <= 0 {
			return errors.New("the recording encoded no frames")
		}
		if info, err := os.Stat(response.OutputPath); err != nil || info.Size() == 0 {
			return fmt.Errorf("video file %s is missing or empty", response.OutputPath)
		}
		return checkTimelineSheetMarks(response.TimelineSheetPath)
	}
}

func checkTestRunResponse(response batchEditorResponse) error {
	if response.FailedCount > 0 {
		return fmt.Errorf("%d test(s) failed: %s", response.FailedCount, response.Message)
	}
	// Why skipped tests fail the step: the keeper test ignores itself where the Editor does not keep the windowless
	// size, and an ignored test does not fail the run.
	if response.SkippedCount > 0 {
		return fmt.Errorf("%d test(s) skipped: the Editor did not keep the windowless size", response.SkippedCount)
	}
	if response.PassedCount < 1 {
		return errors.New("no test ran")
	}
	return nil
}

func gameViewCheck(wantView string) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if response.View != wantView {
			return fmt.Errorf("the Play Mode view is %s, want %s", response.View, wantView)
		}
		return nil
	}
}

// gameViewSizeCheck passes a set-game-view-size response that left wantView showing at width x height.
func gameViewSizeCheck(wantView string, width int, height int) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if err := gameViewCheck(wantView)(response); err != nil {
			return err
		}
		if response.CurrentWidth != width || response.CurrentHeight != height {
			return fmt.Errorf("the size is %dx%d, want %dx%d", response.CurrentWidth, response.CurrentHeight, width, height)
		}
		return nil
	}
}

// readRendererLine returns the Editor log's Renderer line, which names the graphics device the captures came from.
func readRendererLine(outputDir string) string {
	content, err := os.ReadFile(filepath.Join(outputDir, "unity-editor.log"))
	if err != nil {
		return "Renderer: unknown (no Editor log was saved)"
	}
	for _, line := range strings.Split(string(content), "\n") {
		if index := strings.Index(line, "Renderer:"); index >= 0 {
			return strings.TrimSpace(line[index:])
		}
	}
	return "Renderer: unknown (the Editor log has no Renderer line)"
}

func formatBatchEditorReport(renderer string, results []batchEditorStepResult) string {
	var report strings.Builder
	report.WriteString("## Batch Editor tool outputs\n\n")
	report.WriteString(renderer + "\n\n")
	report.WriteString("| Step | Result | Detail |\n|---|---|---|\n")
	passed := 0
	for _, result := range results {
		status := "fail"
		if result.failure == "" {
			status = "pass"
			passed++
		}
		_, _ = fmt.Fprintf(&report, "| %s | %s | %s |\n", result.name, status, escapeTableCell(result.failure))
	}
	_, _ = fmt.Fprintf(&report, "\n%d of %d steps passed.\n", passed, len(results))
	return report.String()
}

func escapeTableCell(text string) string {
	return strings.ReplaceAll(strings.ReplaceAll(text, "|", `\|`), "\n", " ")
}

func appendToFile(path string, content string) error {
	file, err := os.OpenFile(path, os.O_APPEND|os.O_CREATE|os.O_WRONLY, 0o644)
	if err != nil {
		return err
	}
	_, writeErr := file.WriteString(content)
	return errors.Join(writeErr, file.Close())
}
