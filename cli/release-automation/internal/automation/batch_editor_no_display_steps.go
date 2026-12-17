package automation

import (
	"errors"
	"fmt"
	"strings"
)

// noDisplayUIScenePath is the uGUI scene the no-display steps click in. At 640x480 its ClickButton1 covers (100, 100).
const noDisplayUIScenePath = "Assets/Scenes/SimulateMouseDemoScene.unity"

// noDisplayBatchEditorSteps mirrors the steps the capture script runs last, on Linux only. They restart the Editor
// with no X display, where launch must start it without graphics, and check that tools still work there and that a
// rendering capture says why it cannot draw.
func noDisplayBatchEditorSteps() []batchEditorStep {
	return []batchEditorStep{
		{name: "no-display-launch", judge: respondsWith(checkNoDisplayLaunchResponse)},
		{name: "no-display-compile", judge: respondsWith(checkSucceeded)},
		{name: "no-display-edit-mode-tests", judge: respondsWith(testSuiteCheck(1))},
		{name: "no-display-open-scene", judge: respondsWith(checkOpenSceneResponse)},
		{name: "no-display-play", judge: respondsWith(playModeCheck(true))},
		{name: "no-display-simulate-keyboard", judge: respondsWith(checkKeyPressResponse)},
		{name: "no-display-simulate-mouse-input", judge: respondsWith(clickCheck(clickAim{viewWidth: 640, viewHeight: 480, x: 100, y: 100}))},
		{name: "no-display-screenshot", judge: refusesWith("no graphics device")},
		{name: "no-display-stop", judge: respondsWith(playModeCheck(false))},
		{name: "no-display-open-view", judge: refusesWith("no graphics device")},
		{name: "no-display-open-ui-scene", judge: respondsWith(resultCheck(noDisplayUIScenePath))},
		{name: "no-display-play-ui", judge: respondsWith(playModeCheck(true))},
		{name: "no-display-screen-size", judge: respondsWith(resultCheck("640x480/640x480"))},
		{name: "no-display-click-ui", judge: respondsWith(uiHitCheck("ClickButton1"))},
		{name: "no-display-stop-ui", judge: respondsWith(playModeCheck(false))},
		{name: "no-display-set-size", judge: respondsWith(gameViewSizeCheck("None", 1000, 400))},
		{name: "no-display-play-at-set-size", judge: respondsWith(playModeCheck(true))},
		{name: "no-display-screen-size-at-set-size", judge: respondsWith(resultCheck("1000x400/1000x400"))},
		{name: "no-display-stop-at-set-size", judge: respondsWith(playModeCheck(false))},
		{name: "no-display-reset-size", judge: respondsWith(gameViewSizeCheck("None", 640, 480))},
		{name: "no-display-window-errors", judge: checkNoWindowErrors},
	}
}

// uiHitCheck passes a simulate-mouse-ui click that reached the named UI element.
func uiHitCheck(want string) func(batchEditorResponse) error {
	return func(response batchEditorResponse) error {
		if response.HitGameObjectName != want {
			return fmt.Errorf("the click hit %q, want %q", response.HitGameObjectName, want)
		}
		return nil
	}
}

// checkNoWindowErrors passes when the Editor started without graphics logged no window error: the capture script
// prints how many lines of its log say a window could not be created, and nothing when the log is missing.
func checkNoWindowErrors(output batchEditorStepOutput) error {
	if output.exitCode != 0 {
		return exitError(output, failureHint(output))
	}
	count := strings.TrimSpace(output.stdout)
	if count == "" {
		return errors.New("the Editor log of the restart without graphics was not saved")
	}
	if count != "0" {
		return fmt.Errorf("the Editor log has %s lines saying no graphic device is available: a tool tried to create a window", count)
	}
	return nil
}

// checkNoDisplayLaunchResponse passes a restart that reports it started the Editor without graphics: with no X display
// a Linux Editor with graphics exits at startup, so a ready Editor without that report means launch did not decide.
func checkNoDisplayLaunchResponse(response batchEditorResponse) error {
	if !response.NoGraphics {
		return errors.New("launch did not report starting the Editor without graphics")
	}
	return checkRestartResponse(response)
}

// batchEditorStepsFor lists the steps the capture script runs on platform, named as runtime.GOOS names it.
func batchEditorStepsFor(platform string) []batchEditorStep {
	steps := batchEditorSteps()
	if platform == "linux" {
		steps = append(steps, noDisplayBatchEditorSteps()...)
	}
	return steps
}
