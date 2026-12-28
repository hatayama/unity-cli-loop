package automation

import (
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"testing"
)

var noDisplayStepNames = []string{
	"no-display-launch", "no-display-compile", "no-display-edit-mode-tests", "no-display-open-scene", "no-display-play",
	"no-display-simulate-keyboard", "no-display-simulate-mouse-input", "no-display-screenshot", "no-display-stop",
	"no-display-open-view", "no-display-open-ui-scene", "no-display-play-ui", "no-display-screen-size",
	"no-display-click-ui", "no-display-stop-ui", "no-display-set-size", "no-display-play-at-set-size",
	"no-display-screen-size-at-set-size", "no-display-stop-at-set-size", "no-display-reset-size",
	"no-display-window-errors",
}

// noDisplayStepOutput is what one no-display step saves: its exit code and the response it printed.
type noDisplayStepOutput struct {
	exitCode int
	stdout   string
}

// noDisplayStepOutputs returns the outputs of a Linux run whose Editor started without graphics as it should.
func noDisplayStepOutputs() map[string]noDisplayStepOutput {
	return map[string]noDisplayStepOutput{
		"no-display-launch": {stdout: "Editor mode: batch (no window, no graphics: there is no X display)\n" +
			`{"Success":true,"Ready":true,"Restarted":true,"NoGraphics":true,"Message":"Unity CLI Loop is ready."}`},
		"no-display-compile":           {stdout: `{"ErrorCount":0,"Success":true}`},
		"no-display-edit-mode-tests":   {stdout: `{"FailedCount":0,"PassedCount":11,"Status":"Passed","Success":true}`},
		"no-display-simulate-keyboard": {stdout: `{"Action":"Press","KeyName":"Space","PressEdgeObserved":true,"Success":true}`},
		"no-display-simulate-mouse-input": {stdout: `{"Action":"Click","GameViewWidth":640.0,"GameViewHeight":480.0,` +
			`"InjectedUnityPositionX":100.0,"InjectedUnityPositionY":380.0,"Success":true}`},
		"no-display-open-scene": {stdout: `{"Result":"Assets/Scenes/GameViewCaptureCheckScene.unity","Success":true}`},
		"no-display-play":       {stdout: `{"IsPlaying":true,"IsPaused":false}`},
		"no-display-screenshot": {exitCode: 1, stdout: `{"Screenshots":[],"Message":"This batch Editor has no graphics device, so no camera can render.","Success":false}`},
		"no-display-stop":       {stdout: `{"IsPlaying":false,"IsPaused":false}`},
		"no-display-open-view": {exitCode: 1, stdout: `{"PreviousView":"None","View":"None","Changed":false,` +
			`"Message":"This batch Editor has no graphics device, so it cannot show a Game view or the Simulator.","Success":false}`},
		"no-display-open-ui-scene":           {stdout: `{"Result":"Assets/Scenes/SimulateMouseDemoScene.unity","Success":true}`},
		"no-display-play-ui":                 {stdout: `{"IsPlaying":true,"IsPaused":false}`},
		"no-display-screen-size":             {stdout: `{"Result":"640x480/640x480","Success":true}`},
		"no-display-click-ui":                {stdout: `{"Action":"Click","HitGameObjectName":"ClickButton1","Success":true}`},
		"no-display-stop-ui":                 {stdout: `{"IsPlaying":false,"IsPaused":false}`},
		"no-display-set-size":                {stdout: `{"View":"None","CurrentWidth":1000,"CurrentHeight":400,"Success":true}`},
		"no-display-play-at-set-size":        {stdout: `{"IsPlaying":true,"IsPaused":false}`},
		"no-display-screen-size-at-set-size": {stdout: `{"Result":"1000x400/1000x400","Success":true}`},
		"no-display-stop-at-set-size":        {stdout: `{"IsPlaying":false,"IsPaused":false}`},
		"no-display-reset-size":              {stdout: `{"View":"None","CurrentWidth":640,"CurrentHeight":480,"Success":true}`},
		"no-display-window-errors":           {stdout: "0"},
	}
}

// unity6000_3LogLine and unity2022_3LogLine are the first lines of Editor logs from the Unity versions on either side
// of the one that started applying windowless sizes without a graphics device.
const (
	unity6000_3LogLine = "Unity Editor version:    6000.3.15f1 (c1aa84e375f6)\n"
	unity2022_3LogLine = "Unity Editor version:    2022.3.62f3 (96770f904ca7)\n"
)

// noDisplayStepOutputsOnUnity2022 returns the outputs of a Linux run on Unity 2022.3, which keeps an Editor without
// graphics at 640x480: the size change is refused and Play Mode stays at that size.
func noDisplayStepOutputsOnUnity2022() map[string]noDisplayStepOutput {
	outputs := noDisplayStepOutputs()
	outputs["no-display-set-size"] = noDisplayStepOutput{exitCode: 1, stdout: `{"View":"None","CurrentWidth":640,"CurrentHeight":480,` +
		`"Message":"This batch Editor has no graphics device, and this Unity version keeps Play Mode at 640x480 there.","Success":false}`}
	outputs["no-display-screen-size-at-set-size"] = noDisplayStepOutput{stdout: `{"Result":"640x480/640x480","Success":true}`}
	return outputs
}

// writeNoDisplaySteps saves the outputs, and an Editor log of Unity 6000.3 for the restart without graphics.
func writeNoDisplaySteps(t *testing.T, outputDir string, outputs map[string]noDisplayStepOutput) {
	t.Helper()
	writeNoDisplayEditorLog(t, outputDir, unity6000_3LogLine)
	for name, output := range outputs {
		if err := os.WriteFile(filepath.Join(outputDir, name+".exit"), []byte(strconv.Itoa(output.exitCode)+"\n"), 0o644); err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(filepath.Join(outputDir, name+".stdout"), []byte(output.stdout+"\n"), 0o644); err != nil {
			t.Fatal(err)
		}
	}
}

func writeNoDisplayEditorLog(t *testing.T, outputDir string, content string) {
	t.Helper()
	if err := os.WriteFile(filepath.Join(outputDir, "unity-editor-no-display.log"), []byte(content), 0o644); err != nil {
		t.Fatal(err)
	}
}

// A Linux run passes when its Editor restarted without graphics, tools worked there, and the rendering capture
// refused for want of a graphics device.
func TestBatchEditorToolOutputsCheckPassesLinuxRunWithoutDisplay(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)
	writeNoDisplaySteps(t, outputDir, noDisplayStepOutputs())

	code, report, stderr := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir, Platform: "linux"})

	if code != 0 {
		t.Fatalf("exit code = %d, want 0\nreport:\n%s\nstderr:\n%s", code, report, stderr)
	}
	for _, step := range noDisplayStepNames {
		if !strings.HasPrefix(reportRow(report, step), "| "+step+" | pass |") {
			t.Fatalf("step %s did not pass:\n%s", step, report)
		}
	}
}

// A Linux run fails each no-display step that went wrong, and only that one, with a detail naming what broke.
func TestBatchEditorToolOutputsCheckFailsBrokenNoDisplayStep(t *testing.T) {
	cases := []struct {
		name   string
		step   string
		output noDisplayStepOutput
		detail string
	}{
		{
			name: "launch that kept graphics",
			step: "no-display-launch",
			output: noDisplayStepOutput{
				stdout: `{"Success":true,"Ready":true,"Restarted":true,"Message":"Unity CLI Loop is ready."}`,
			},
			detail: "without graphics",
		},
		{
			name: "launch that did not restart",
			step: "no-display-launch",
			output: noDisplayStepOutput{
				stdout: `{"Success":true,"Ready":true,"AlreadyRunning":true,"NoGraphics":true,"Message":"Unity CLI Loop is ready."}`,
			},
			detail: "not restarted",
		},
		{
			name:   "rendering capture that succeeded",
			step:   "no-display-screenshot",
			output: noDisplayStepOutput{stdout: `{"Screenshots":[{"ImagePath":"a.png"}],"Success":true}`},
			detail: "want a refusal",
		},
		{
			name:   "rendering capture refused for another reason",
			step:   "no-display-screenshot",
			output: noDisplayStepOutput{exitCode: 1, stdout: `{"Message":"PlayMode rendering did not produce an image.","Success":false}`},
			detail: "no graphics device",
		},
		{
			name:   "key press the game never saw",
			step:   "no-display-simulate-keyboard",
			output: noDisplayStepOutput{stdout: `{"Action":"Press","KeyName":"Space","PressEdgeObserved":false,"Success":true}`},
			detail: "never saw the key press",
		},
		{
			name:   "input that timed out",
			step:   "no-display-simulate-mouse-input",
			output: noDisplayStepOutput{exitCode: 1, stdout: `{"Message":"Mouse input timed out while waiting for Unity Editor update.","Action":"Click","Success":false}`},
			detail: "timed out",
		},
		{
			name:   "Game view that opened",
			step:   "no-display-open-view",
			output: noDisplayStepOutput{stdout: `{"PreviousView":"None","View":"GameView","Changed":true,"Success":true}`},
			detail: "want a refusal",
		},
		{
			name:   "screen 0 pixels wide",
			step:   "no-display-screen-size",
			output: noDisplayStepOutput{stdout: `{"Result":"0x480/0x1","Success":true}`},
			detail: "want \"640x480/640x480\"",
		},
		{
			name:   "camera that kept another size",
			step:   "no-display-screen-size-at-set-size",
			output: noDisplayStepOutput{stdout: `{"Result":"1000x400/640x480","Success":true}`},
			detail: "want \"1000x400/1000x400\"",
		},
		{
			name:   "UI click that hit nothing",
			step:   "no-display-click-ui",
			output: noDisplayStepOutput{stdout: `{"Action":"Click","Message":"no UI element hit","Success":true}`},
			detail: "want \"ClickButton1\"",
		},
		{
			name:   "size change that opened a Game view",
			step:   "no-display-set-size",
			output: noDisplayStepOutput{stdout: `{"View":"GameView","CurrentWidth":1000,"CurrentHeight":400,"Success":true}`},
			detail: "GameView",
		},
		{
			name:   "reset that lost the size",
			step:   "no-display-reset-size",
			output: noDisplayStepOutput{stdout: `{"View":"None","CurrentWidth":0,"CurrentHeight":0,"Success":true}`},
			detail: "0x0",
		},
		{
			name:   "Editor log with window errors",
			step:   "no-display-window-errors",
			output: noDisplayStepOutput{stdout: "2"},
			detail: "tried to create a window",
		},
		{
			name:   "Editor log that was not saved",
			step:   "no-display-window-errors",
			output: noDisplayStepOutput{stdout: ""},
			detail: "was not saved",
		},
		{
			name:   "Play Mode that did not start",
			step:   "no-display-play",
			output: noDisplayStepOutput{stdout: `{"IsPlaying":false,"IsPaused":false}`},
			detail: "did not enter Play Mode",
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			outputDir := prepareBatchEditorOutputs(t)
			outputs := noDisplayStepOutputs()
			outputs[testCase.step] = testCase.output
			writeNoDisplaySteps(t, outputDir, outputs)

			code, report, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir, Platform: "linux"})

			if code != 1 {
				t.Fatalf("exit code = %d, want 1\n%s", code, report)
			}
			row := reportRow(report, testCase.step)
			if !strings.Contains(row, "| fail |") || !strings.Contains(row, testCase.detail) {
				t.Fatalf("row for %s does not fail with %q: %q", testCase.step, testCase.detail, row)
			}
			if failures := strings.Count(report, "| fail |"); failures != 1 {
				t.Fatalf("%d failing rows, want 1:\n%s", failures, report)
			}
		})
	}
}

// A Linux run that never ran the no-display steps fails them as not run, so the capture script cannot drop them
// unnoticed; a run on another platform does not expect them.
func TestBatchEditorToolOutputsCheckExpectsNoDisplayStepsOnlyOnLinux(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)

	linuxCode, linuxReport, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir, Platform: "linux"})
	macCode, macReport, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir, Platform: "darwin"})

	if linuxCode != 1 {
		t.Fatalf("Linux exit code = %d, want 1\n%s", linuxCode, linuxReport)
	}
	for _, step := range noDisplayStepNames {
		if !strings.Contains(reportRow(linuxReport, step), "not run") {
			t.Fatalf("Linux report does not fail %s as not run:\n%s", step, linuxReport)
		}
	}
	if macCode != 0 {
		t.Fatalf("macOS exit code = %d, want 0\n%s", macCode, macReport)
	}
	if strings.Contains(macReport, "no-display-") {
		t.Fatalf("macOS report lists the no-display steps:\n%s", macReport)
	}
}

// A Linux run on Unity 2022.3 passes when the size change was refused and Play Mode kept 640x480, and fails when the
// size change reported success, since that size never reaches Play Mode there.
func TestBatchEditorToolOutputsCheckExpectsKeptSizeOnUnity2022(t *testing.T) {
	refusedDir := prepareBatchEditorOutputs(t)
	writeNoDisplaySteps(t, refusedDir, noDisplayStepOutputsOnUnity2022())
	writeNoDisplayEditorLog(t, refusedDir, unity2022_3LogLine)
	changedDir := prepareBatchEditorOutputs(t)
	writeNoDisplaySteps(t, changedDir, noDisplayStepOutputs())
	writeNoDisplayEditorLog(t, changedDir, unity2022_3LogLine)

	refusedCode, refusedReport, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: refusedDir, Platform: "linux"})
	changedCode, changedReport, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: changedDir, Platform: "linux"})

	if refusedCode != 0 {
		t.Fatalf("exit code with the refusal = %d, want 0\n%s", refusedCode, refusedReport)
	}
	if changedCode != 1 {
		t.Fatalf("exit code with the change = %d, want 1\n%s", changedCode, changedReport)
	}
	if row := reportRow(changedReport, "no-display-set-size"); !strings.Contains(row, "want a refusal") {
		t.Fatalf("set-size row does not fail as a missing refusal: %q", row)
	}
	if row := reportRow(changedReport, "no-display-screen-size-at-set-size"); !strings.Contains(row, `want "640x480/640x480"`) {
		t.Fatalf("size row does not expect the kept size: %q", row)
	}
}

// A Linux run on Unity 6000.3 fails when the size change was refused, since that version applies it.
func TestBatchEditorToolOutputsCheckExpectsSizeChangeOnUnity6000_3(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)
	writeNoDisplaySteps(t, outputDir, noDisplayStepOutputsOnUnity2022())

	code, report, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir, Platform: "linux"})

	if code != 1 {
		t.Fatalf("exit code = %d, want 1\n%s", code, report)
	}
	if row := reportRow(report, "no-display-set-size"); !strings.Contains(row, "| fail |") {
		t.Fatalf("set-size row does not fail: %q", row)
	}
}

// A Linux run whose Editor log names no Unity version fails the size steps with that reason instead of guessing
// which size the Editor should have.
func TestBatchEditorToolOutputsCheckFailsSizeStepsWithoutUnityVersion(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)
	writeNoDisplaySteps(t, outputDir, noDisplayStepOutputs())
	writeNoDisplayEditorLog(t, outputDir, "GfxDevice: creating device client\n")

	code, report, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir, Platform: "linux"})

	if code != 1 {
		t.Fatalf("exit code = %d, want 1\n%s", code, report)
	}
	for _, step := range []string{"no-display-set-size", "no-display-screen-size-at-set-size"} {
		if row := reportRow(report, step); !strings.Contains(row, "names no Unity version") {
			t.Fatalf("row for %s does not name the missing version: %q", step, row)
		}
	}
}
