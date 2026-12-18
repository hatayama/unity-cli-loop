package automation

import (
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"regexp"
	"strconv"
	"strings"
)

// noDisplayUIScenePath is the uGUI scene the no-display steps click in. At 640x480 its ClickButton1 covers (100, 100).
const noDisplayUIScenePath = "Assets/Scenes/SimulateMouseDemoScene.unity"

// noDisplayEditorLog is the log of the Editor the no-display steps restart without graphics.
const noDisplayEditorLog = "unity-editor-no-display.log"

// unityEditorVersionLine matches the first line of an Editor log, which names the Unity version.
var unityEditorVersionLine = regexp.MustCompile(`Unity Editor version:\s+(\d+)\.(\d+)\.`)

// noDisplaySizeJudges judges the steps that change the windowless size of the Editor without graphics. Whether the
// size can change there depends on the Unity version: 6000.3 and later apply it, earlier versions keep 640x480.
type noDisplaySizeJudges struct {
	setSize       func(batchEditorStepOutput) error
	sizeAfterPlay func(batchEditorStepOutput) error
}

// noDisplaySizeJudgesFor chooses the size judges from the Unity version in the Editor log, or fails them all with
// the reason the version could not be read.
func noDisplaySizeJudgesFor(outputDir string) noDisplaySizeJudges {
	major, minor, err := readNoDisplayUnityVersion(outputDir)
	if err != nil {
		failure := func(batchEditorStepOutput) error { return err }
		return noDisplaySizeJudges{setSize: failure, sizeAfterPlay: failure}
	}
	if major > 6000 || (major == 6000 && minor >= 3) {
		return noDisplaySizeJudges{
			setSize:       respondsWith(gameViewSizeCheck("None", 1000, 400)),
			sizeAfterPlay: respondsWith(resultCheck("1000x400/1000x400")),
		}
	}
	return noDisplaySizeJudges{
		setSize:       refusesWith("no graphics device"),
		sizeAfterPlay: respondsWith(resultCheck("640x480/640x480")),
	}
}

// readNoDisplayUnityVersion returns the major and minor Unity version from the log of the Editor without graphics.
func readNoDisplayUnityVersion(outputDir string) (int, int, error) {
	content, err := os.ReadFile(filepath.Join(outputDir, noDisplayEditorLog))
	if err != nil {
		return 0, 0, errors.New("the Editor log of the restart without graphics was not saved, so the Unity version is unknown")
	}
	match := unityEditorVersionLine.FindStringSubmatch(string(content))
	if match == nil {
		return 0, 0, errors.New("the Editor log of the restart without graphics names no Unity version")
	}
	// Why ignore the errors: the pattern admits only digits, and Unity versions fit an int.
	major, _ := strconv.Atoi(match[1])
	minor, _ := strconv.Atoi(match[2])
	return major, minor, nil
}

// noDisplayBatchEditorSteps mirrors the steps the capture script runs last, on Linux only. They restart the Editor
// with no X display, where launch must start it without graphics, and check that tools still work there and that a
// rendering capture says why it cannot draw.
func noDisplayBatchEditorSteps(sizes noDisplaySizeJudges) []batchEditorStep {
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
		{name: "no-display-set-size", judge: sizes.setSize},
		{name: "no-display-play-at-set-size", judge: respondsWith(playModeCheck(true))},
		{name: "no-display-screen-size-at-set-size", judge: sizes.sizeAfterPlay},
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

// batchEditorStepsFor lists the steps the capture script runs on platform, named as runtime.GOOS names it, judged
// for the Unity version whose outputs are in outputDir.
func batchEditorStepsFor(platform string, outputDir string) []batchEditorStep {
	steps := batchEditorSteps()
	if platform == "linux" {
		steps = append(steps, noDisplayBatchEditorSteps(noDisplaySizeJudgesFor(outputDir))...)
	}
	return steps
}
