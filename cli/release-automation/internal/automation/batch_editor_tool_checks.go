package automation

import (
	"errors"
	"fmt"
	"regexp"
	"strconv"
	"strings"
)

// minimumPlayModeTests is far below the PlayMode assembly's test count (217 in December 2026), so only a filter
// that stopped matching the assembly, not a removed test, falls under it.
const minimumPlayModeTests = 100

// batchEditorObjectName is the check scene's object that the scene query steps must find.
const batchEditorObjectName = "CaptureMarks"

// batchEditorNamedObject is one GameObject in a find-game-objects result or a hierarchy.
type batchEditorNamedObject struct {
	Name string
}

// batchEditorHierarchy is one scene in a get-hierarchy response.
type batchEditorHierarchy struct {
	Roots []batchEditorNamedObject
}

// batchEditorWatch is one watch expression with the values it had, oldest first.
type batchEditorWatch struct {
	History []struct{ Value string }
}

// terminalColor matches the color codes the harnesses print around their name.
var terminalColor = regexp.MustCompile("\x1b\\[[0-9;]*m")

// refusesWith passes a command that must fail in a batch Editor, when it failed for the reason in text. The reason
// can be on either stream: a tool response goes to stdout and a CLI error to stderr.
func refusesWith(text string) func(batchEditorStepOutput) error {
	return func(output batchEditorStepOutput) error {
		if output.exitCode == 0 {
			return errors.New("exit 0, want a refusal")
		}
		if !strings.Contains(output.stdout+output.stderr, text) {
			return fmt.Errorf("the refusal does not say %q: %s", text, failureHint(output))
		}
		return nil
	}
}

// printsText passes a command that prints text instead of a JSON response.
func printsText(text string) func(batchEditorStepOutput) error {
	return func(output batchEditorStepOutput) error {
		if output.exitCode != 0 {
			return exitError(output, failureHint(output))
		}
		if !strings.Contains(output.stdout, text) {
			return fmt.Errorf("the output does not contain %q", text)
		}
		return nil
	}
}

// harnessPassed passes a regression harness that exited 0 and printed its closing "PASS:" line. A harness judges its
// own commands and exits with another code on the first mismatch.
func harnessPassed(output batchEditorStepOutput) error {
	if output.exitCode != 0 {
		return exitError(output, harnessFailureHint(output))
	}
	if !strings.Contains(output.stdout, "PASS: ") {
		return errors.New("the harness exited 0 but printed no PASS line")
	}
	return nil
}

// harnessFailureHint returns the harness's last FAIL line. Why not the last line: a harness prints the response it
// rejected and its cleanup after that line.
func harnessFailureHint(output batchEditorStepOutput) string {
	lines := strings.Split(terminalColor.ReplaceAllString(output.stdout, ""), "\n")
	for index := len(lines) - 1; index >= 0; index-- {
		if strings.Contains(lines[index], "FAIL") {
			return truncateHint(strings.TrimSpace(lines[index]))
		}
	}
	return failureHint(output)
}

func exitError(output batchEditorStepOutput, hint string) error {
	return fmt.Errorf("exit %d: %s", output.exitCode, hint)
}

// checkSucceeded is for a command whose only result is that it succeeded.
func checkSucceeded(response batchEditorResponse) error {
	if response.Success == nil {
		return errors.New("the response has no Success field")
	}
	return nil
}

func checkRestartResponse(response batchEditorResponse) error {
	if !response.Restarted {
		return errors.New("the Editor was not restarted")
	}
	return checkLaunchResponse(response)
}

func checkLaunchAgainResponse(response batchEditorResponse) error {
	if !response.AlreadyRunning {
		return errors.New("launch did not report the Editor as already running")
	}
	return checkLaunchResponse(response)
}

func checkDebugOptimizationResponse(response batchEditorResponse) error {
	if response.Current != "Debug" {
		return fmt.Errorf("code optimization is %s, want Debug", response.Current)
	}
	return nil
}

func checkStatusResponse(response batchEditorResponse) error {
	if response.State != "Ready" {
		return fmt.Errorf("the Editor is %s, want Ready: %s", response.State, response.Message)
	}
	return nil
}

func messageCheck(text string) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if !strings.Contains(response.Message, text) {
			return fmt.Errorf("the message is %q, want %q", response.Message, text)
		}
		return nil
	}
}

// resultCheck passes when what a step's C# returned, printed as Go prints it, is want.
func resultCheck(want string) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if got := fmt.Sprint(response.Result); got != want {
			return fmt.Errorf("the result is %q, want %q", got, want)
		}
		return nil
	}
}

func checkFindGameObjectsResponse(response batchEditorResponse) error {
	return requireNamedObject(response.Results)
}

func checkHierarchyResponse(response batchEditorResponse) error {
	roots := []batchEditorNamedObject{}
	for _, scene := range response.Hierarchy {
		roots = append(roots, scene.Roots...)
	}
	return requireNamedObject(roots)
}

func requireNamedObject(objects []batchEditorNamedObject) error {
	for _, object := range objects {
		if object.Name == batchEditorObjectName {
			return nil
		}
	}
	return fmt.Errorf("%s is not among the %d object(s) found", batchEditorObjectName, len(objects))
}

func logsCheck(wantCount int) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if response.DisplayedCount == nil {
			return errors.New("the response has no DisplayedCount field")
		}
		if *response.DisplayedCount != wantCount {
			return fmt.Errorf("found %d log(s), want %d", *response.DisplayedCount, wantCount)
		}
		return nil
	}
}

// laterLogsCheck passes get-logs --after when it found wantCount logs and says nothing about its position, which it does
// only when the Console lost logs.
func laterLogsCheck(wantCount int) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if response.Message != "" {
			return fmt.Errorf("the position did not hold: %q", response.Message)
		}
		return logsCheck(wantCount)(response)
	}
}

// listsNoDialogs passes get-dialogs when it finds no dialog, or when it refuses because of the platform: it cannot
// look into Unity's windows on Linux.
func listsNoDialogs(output batchEditorStepOutput) error {
	if refusesWith("supported only on macOS and Windows")(output) == nil {
		return nil
	}
	return respondsWith(checkDialogsResponse)(output)
}

func checkDialogsResponse(response batchEditorResponse) error {
	if response.Dialogs == nil {
		return errors.New("the response has no Dialogs field")
	}
	if len(*response.Dialogs) != 0 {
		return fmt.Errorf("%d dialog(s) reported, but a batch Editor shows none", len(*response.Dialogs))
	}
	return nil
}

func checkKeyPressResponse(response batchEditorResponse) error {
	if !response.PressEdgeObserved {
		return errors.New("the game never saw the key press")
	}
	return nil
}

// clickAim is where the capture script clicks: x and y from the top left of a viewWidth x viewHeight view.
type clickAim struct {
	viewWidth  float64
	viewHeight float64
	x          float64
	y          float64
}

// clickCheck passes a click that reached the game where the capture script aimed. The game counts y from the bottom.
func clickCheck(aim clickAim) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if response.Action != "Click" {
			return fmt.Errorf("the action was %q, want Click", response.Action)
		}
		if response.InterruptedByPausePoint {
			return errors.New("a pause point interrupted the click")
		}
		if response.GameViewWidth != aim.viewWidth || response.GameViewHeight != aim.viewHeight {
			return fmt.Errorf("the click was placed in a %gx%g view, want %gx%g", response.GameViewWidth, response.GameViewHeight, aim.viewWidth, aim.viewHeight)
		}
		wantY := aim.viewHeight - aim.y
		if response.InjectedUnityPositionX != aim.x || response.InjectedUnityPositionY != wantY {
			return fmt.Errorf("the click reached the game at (%g, %g), want (%g, %g)", response.InjectedUnityPositionX, response.InjectedUnityPositionY, aim.x, wantY)
		}
		return nil
	}
}

// checkResumeResponse also asks whether there was a pause to end: Resume starts Play Mode when none is running, so
// the state alone would pass after a failed play or pause step.
func checkResumeResponse(response batchEditorResponse) error {
	if err := pausedCheck(false)(response); err != nil {
		return err
	}
	if !response.ResumedFromPause {
		return errors.New("the game was not paused before the resume")
	}
	return nil
}

func pausedCheck(wantPaused bool) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if response.IsPaused == nil {
			return errors.New("the response has no IsPaused field")
		}
		if *response.IsPaused != wantPaused {
			if wantPaused {
				return errors.New("the game is not paused")
			}
			return errors.New("the game is still paused")
		}
		return playModeCheck(true)(response)
	}
}

// checkWatchValuesResponse passes when the stepped frame evaluated the frame count again and it had advanced.
func checkWatchValuesResponse(response batchEditorResponse) error {
	if len(response.Watches) != 1 {
		return fmt.Errorf("want one watch, got %d", len(response.Watches))
	}
	history := response.Watches[0].History
	if len(history) < 2 {
		return fmt.Errorf("the watch has %d value(s), want one more from the stepped frame", len(history))
	}
	first, firstErr := strconv.Atoi(history[0].Value)
	last, lastErr := strconv.Atoi(history[len(history)-1].Value)
	if firstErr != nil || lastErr != nil {
		return fmt.Errorf("a watch value is not a frame number: %q to %q", history[0].Value, history[len(history)-1].Value)
	}
	if last <= first {
		return fmt.Errorf("the watched frame count did not advance: %d to %d", first, last)
	}
	return nil
}

func checkClearWatchResponse(response batchEditorResponse) error {
	if response.ClearedCount != 1 {
		return fmt.Errorf("cleared %d watch(es), want 1", response.ClearedCount)
	}
	return nil
}

// testSuiteCheck fails on a failed test and on fewer than minimumPassed passed tests. It allows skipped tests,
// because some tests ignore themselves on platforms they do not cover.
func testSuiteCheck(minimumPassed int) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if response.FailedCount > 0 {
			return fmt.Errorf("%d test(s) failed: %s", response.FailedCount, response.Message)
		}
		if response.PassedCount < minimumPassed {
			return fmt.Errorf("only %d test(s) passed, want at least %d: the filter no longer matches the suite", response.PassedCount, minimumPassed)
		}
		return nil
	}
}

func checkCancelResponse(response batchEditorResponse) error {
	if response.Outcome != "Cancelled" {
		return fmt.Errorf("the cancel ended as %s, want Cancelled", response.Outcome)
	}
	if response.RunningToolName != "run-tests" {
		return fmt.Errorf("the cancel stopped %s, want run-tests", response.RunningToolName)
	}
	return nil
}
