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
	}
}

func writeNoDisplaySteps(t *testing.T, outputDir string, outputs map[string]noDisplayStepOutput) {
	t.Helper()
	for name, output := range outputs {
		if err := os.WriteFile(filepath.Join(outputDir, name+".exit"), []byte(strconv.Itoa(output.exitCode)+"\n"), 0o644); err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(filepath.Join(outputDir, name+".stdout"), []byte(output.stdout+"\n"), 0o644); err != nil {
			t.Fatal(err)
		}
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
			output: noDisplayStepOutput{exitCode: 1, stdout: `{"Message":"Rendering screenshots require PlayMode.","Success":false}`},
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
