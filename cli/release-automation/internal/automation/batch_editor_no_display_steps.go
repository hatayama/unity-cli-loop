package automation

import "errors"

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
	}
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
