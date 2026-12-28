package automation

import (
	"bytes"
	"encoding/json"
	"image"
	"image/color"
	"image/png"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

// batchEditorFixtureDir holds the responses of a real batch Editor run of
// scripts/capture-batch-editor-tool-outputs.sh, with machine paths replaced by placeholders.
const batchEditorFixtureDir = "testdata/batch_editor_tool_outputs"

var batchEditorStepNames = []string{
	"launch", "open-scene", "play", "screenshot-without-view", "record-without-view", "stop", "keeper-tests",
	"play-again", "set-size", "screenshot-at-set-size", "record-at-set-size", "click-at-set-size",
	"open-view", "size-view", "screenshot-with-view", "close-view", "screenshot-after-view-closed",
	"reset-size", "screenshot-after-reset", "stop-again",
	"restart", "launch-again", "debug-optimization", "status", "compile", "list", "sync", "hello-world", "method-tool",
	"set-size-before-first-camera", "play-before-first-camera", "first-camera-size", "stop-after-first-camera",
	"reset-size-after-first-camera", "open-scene-again",
	"find-game-objects", "get-hierarchy", "write-log", "get-logs", "clear-console", "get-logs-after-clear",
	"get-dialogs",
	"screenshot-in-edit-mode", "refuse-focus-window", "refuse-edit-mode-annotation", "refuse-window-capture", "refuse-window-recording",
	"play-for-input", "simulate-keyboard", "simulate-mouse-input", "pause", "enable-watch", "step-frame",
	"get-watch-values", "clear-watch", "resume", "no-view-after-resume", "stop-after-input",
	"clear-console-after-play", "get-logs-of-empty-console", "write-log-to-lose", "clear-console-again", "get-logs-after-lost-log",
	"use-default-play-settings", "play-with-reload", "runs-in-background", "release-absent-pause",
	"no-view-after-release", "stop-after-reload", "write-log-after-reload", "get-logs-across-reload",
	"project-setting-after-play", "restore-play-settings", "edit-mode-tests", "play-mode-tests",
	"harness-key-state-after-pause-interruption", "harness-pause-point-trigger", "harness-resume-play-paused-arm",
	"harness-physics-callback-existing-instance", "harness-annotated-screenshot-mismatch", "harness-hot-reload",
	"harness-hot-reload-added-member", "harness-hot-reload-signature-change",
	"harness-hot-reload-wired-value-persistence", "harness-patched-method-pause-point-capture",
	"no-view-after-harnesses", "cancelled-tests", "cancel",
}

var (
	skyColor   = color.NRGBA{R: 110, G: 140, B: 185, A: 255}
	redColor   = color.NRGBA{R: 255, A: 255}
	greenColor = color.NRGBA{G: 255, A: 255}
	blackColor = color.NRGBA{A: 255}
)

// prepareBatchEditorOutputs copies the fixture responses into a temp output directory, points their file paths at
// a temp project root, and writes the images, video, and Editor log those responses name, so every step passes
// until a test breaks one.
func prepareBatchEditorOutputs(t *testing.T) string {
	t.Helper()
	projectRoot := filepath.ToSlash(t.TempDir())
	outputDir := t.TempDir()
	entries, err := os.ReadDir(batchEditorFixtureDir)
	if err != nil {
		t.Fatal(err)
	}
	for _, entry := range entries {
		content, err := os.ReadFile(filepath.Join(batchEditorFixtureDir, entry.Name()))
		if err != nil {
			t.Fatal(err)
		}
		replaced := strings.ReplaceAll(string(content), "<PROJECT_ROOT>", projectRoot)
		replaced = strings.ReplaceAll(replaced, "<OUTPUT_DIR>", filepath.ToSlash(outputDir))
		writeTestFile(t, filepath.Join(outputDir, entry.Name()), replaced)
	}

	for _, step := range []string{
		"screenshot-without-view", "screenshot-at-set-size", "screenshot-with-view", "screenshot-after-view-closed",
		"screenshot-after-reset", "screenshot-in-edit-mode",
	} {
		var response struct {
			Screenshots []struct {
				ImagePath string
				Width     int
				Height    int
			}
		}
		readStepResponse(t, outputDir, step, &response)
		shot := response.Screenshots[0]
		writeCaptureImage(t, shot.ImagePath, markedCapture(shot.Width, shot.Height, shot.Width, shot.Height))
	}

	for _, step := range []string{"record-without-view", "record-at-set-size"} {
		var recording struct {
			OutputPath        string
			TimelineSheetPath string
		}
		readStepResponse(t, outputDir, step, &recording)
		writeTestFile(t, recording.OutputPath, "video bytes")
		writeCaptureImage(t, recording.TimelineSheetPath, markedCapture(320, 240, 320, 240))
	}
	writeTestFile(t, filepath.Join(outputDir, "unity-editor.log"), "GfxDevice: creating device client\nRenderer: llvmpipe (LLVM 15.0.7, 256 bits)\n")
	return outputDir
}

func writeTestFile(t *testing.T, path string, content string) {
	t.Helper()
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(path, []byte(content), 0o644); err != nil {
		t.Fatal(err)
	}
}

func readStepResponse(t *testing.T, outputDir string, step string, response any) {
	t.Helper()
	content, err := os.ReadFile(filepath.Join(outputDir, step+".stdout"))
	if err != nil {
		t.Fatal(err)
	}
	if err := json.Unmarshal(content, response); err != nil {
		t.Fatalf("fixture %s is not JSON: %v", step, err)
	}
}

// markedCapture draws a width x height capture with the check scene's marks placed for a markWidth x markHeight
// frame: the red square 20 px from the top-right corner and the green bar 20 px from the bottom-left corner.
func markedCapture(width int, height int, markWidth int, markHeight int) *image.NRGBA {
	capture := filledImage(width, height, skyColor)
	fillRect(capture, image.Rect(markWidth-120, 20, markWidth-20, 120), redColor)
	fillRect(capture, image.Rect(20, markHeight-80, 180, markHeight-20), greenColor)
	return capture
}

func filledImage(width int, height int, fill color.NRGBA) *image.NRGBA {
	filled := image.NewNRGBA(image.Rect(0, 0, width, height))
	fillRect(filled, filled.Bounds(), fill)
	return filled
}

func fillRect(target *image.NRGBA, area image.Rectangle, fill color.NRGBA) {
	clipped := area.Intersect(target.Bounds())
	for y := clipped.Min.Y; y < clipped.Max.Y; y++ {
		for x := clipped.Min.X; x < clipped.Max.X; x++ {
			target.SetNRGBA(x, y, fill)
		}
	}
}

// flippedVertically returns source upside down, as an OpenGL Editor captured the check scene before the flip fix.
func flippedVertically(source *image.NRGBA) *image.NRGBA {
	bounds := source.Bounds()
	flipped := image.NewNRGBA(bounds)
	for y := bounds.Min.Y; y < bounds.Max.Y; y++ {
		for x := bounds.Min.X; x < bounds.Max.X; x++ {
			flipped.SetNRGBA(x, bounds.Max.Y-1-(y-bounds.Min.Y), source.NRGBAAt(x, y))
		}
	}
	return flipped
}

// mirrored returns source flipped left to right.
func mirrored(source *image.NRGBA) *image.NRGBA {
	bounds := source.Bounds()
	flipped := image.NewNRGBA(bounds)
	for y := bounds.Min.Y; y < bounds.Max.Y; y++ {
		for x := bounds.Min.X; x < bounds.Max.X; x++ {
			flipped.SetNRGBA(bounds.Max.X-1-(x-bounds.Min.X), y, source.NRGBAAt(x, y))
		}
	}
	return flipped
}

// writeTimelineSheet replaces the recording's timeline sheet with sheet.
func writeTimelineSheet(t *testing.T, outputDir string, sheet image.Image) {
	t.Helper()
	var recording struct{ TimelineSheetPath string }
	readStepResponse(t, outputDir, "record-without-view", &recording)
	writeCaptureImage(t, recording.TimelineSheetPath, sheet)
}

func writeCaptureImage(t *testing.T, path string, capture image.Image) {
	t.Helper()
	var encoded bytes.Buffer
	if err := png.Encode(&encoded, capture); err != nil {
		t.Fatal(err)
	}
	writeTestFile(t, path, encoded.String())
}

// replaceInStep edits one saved response and fails when the text to replace is missing, so a fixture change
// cannot silently turn a breaking case into a passing one.
func replaceInStep(t *testing.T, outputDir string, step string, old string, replacement string) {
	t.Helper()
	path := filepath.Join(outputDir, step+".stdout")
	content, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(content), old) {
		t.Fatalf("%s response does not contain %q", step, old)
	}
	writeTestFile(t, path, strings.Replace(string(content), old, replacement, 1))
}

func screenshotPath(t *testing.T, outputDir string, step string) string {
	t.Helper()
	var response struct {
		Screenshots []struct{ ImagePath string }
	}
	readStepResponse(t, outputDir, step, &response)
	return response.Screenshots[0].ImagePath
}

func runBatchEditorCheck(t *testing.T, options BatchEditorToolOutputsOptions) (int, string, string) {
	t.Helper()
	var stdout bytes.Buffer
	var stderr bytes.Buffer
	code := RunBatchEditorToolOutputsCheck(&stdout, &stderr, options)
	return code, stdout.String(), stderr.String()
}

// reportRow returns the report's table row for step, or an empty string when the step has no row.
func reportRow(report string, step string) string {
	for _, line := range strings.Split(report, "\n") {
		if strings.HasPrefix(line, "| "+step+" |") {
			return line
		}
	}
	return ""
}

// The check passes the responses of a real batch Editor run whose captures show the scene's marks, and the report
// names every step and the renderer the Editor used.
func TestBatchEditorToolOutputsCheckPassesRealRun(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)

	code, report, stderr := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir})

	if code != 0 {
		t.Fatalf("exit code = %d, want 0\nreport:\n%s\nstderr:\n%s", code, report, stderr)
	}
	for _, step := range batchEditorStepNames {
		if !strings.HasPrefix(reportRow(report, step), "| "+step+" | pass |") {
			t.Fatalf("step %s did not pass:\n%s", step, report)
		}
	}
	if !strings.Contains(report, "Renderer: llvmpipe (LLVM 15.0.7, 256 bits)") {
		t.Fatalf("report does not name the renderer:\n%s", report)
	}
}

// Each broken step fails the check and is the only failing row, with a detail naming what broke, so one run shows
// exactly which tool misbehaved.
func TestBatchEditorToolOutputsCheckFailsOnlyTheBrokenStep(t *testing.T) {
	cases := []struct {
		name    string
		step    string
		breakIt func(t *testing.T, outputDir string)
		detail  string
	}{
		{
			name: "screenshot response at a stale width",
			step: "screenshot-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "screenshot-without-view", `"Width":640,"Height":480`, `"Width":800,"Height":480`)
			},
			detail: "capture is 800x480",
		},
		{
			name: "screenshot response at a stale height",
			step: "screenshot-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "screenshot-without-view", `"Width":640,"Height":480`, `"Width":640,"Height":600`)
			},
			detail: "capture is 640x600",
		},
		{
			name: "upside-down capture",
			step: "screenshot-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeCaptureImage(t, screenshotPath(t, outputDir, "screenshot-without-view"), flippedVertically(markedCapture(640, 480, 640, 480)))
			},
			detail: "red mark",
		},
		{
			name: "black capture",
			step: "screenshot-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeCaptureImage(t, screenshotPath(t, outputDir, "screenshot-without-view"), filledImage(640, 480, blackColor))
			},
			detail: "red mark",
		},
		{
			name: "capture framed for the windowless size inside a larger view",
			step: "screenshot-with-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeCaptureImage(t, screenshotPath(t, outputDir, "screenshot-with-view"), markedCapture(800, 500, 640, 480))
			},
			detail: "red mark",
		},
		{
			name: "recording without frames",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "record-without-view", `"EncodedFrameCount":61`, `"EncodedFrameCount":0`)
			},
			detail: "frames",
		},
		{
			name: "black recording",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				var recording struct{ TimelineSheetPath string }
				readStepResponse(t, outputDir, "record-without-view", &recording)
				writeCaptureImage(t, recording.TimelineSheetPath, filledImage(320, 240, blackColor))
			},
			detail: "timeline",
		},
		{
			name: "keeper test ignored itself",
			step: "keeper-tests",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "keeper-tests", `"PassedCount":3`, `"PassedCount":0`)
				replaceInStep(t, outputDir, "keeper-tests", `"SkippedCount":0`, `"SkippedCount":1`)
			},
			detail: "skipped",
		},
		{
			name: "cleared log not told",
			step: "get-logs-after-lost-log",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "get-logs-after-lost-log", `"Message":"The Console no longer holds`, `"Unsaid":"The Console no longer holds`)
			},
			detail: "no longer holds",
		},
		{
			name: "position lost by a reload",
			step: "get-logs-across-reload",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "get-logs-across-reload", `{"TotalCount"`, `{"Message":"The Console no longer holds the logs up to that position","TotalCount"`)
			},
			detail: "position did not hold",
		},
		{
			name: "later log not found",
			step: "get-logs-across-reload",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "get-logs-across-reload", `"DisplayedCount":1`, `"DisplayedCount":0`)
			},
			detail: "found 0 log(s), want 1",
		},
		{
			name: "Game view left open",
			step: "reset-size",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "reset-size", `"View":"None"`, `"View":"GameView"`)
			},
			detail: "GameView",
		},
		{
			name: "size change that opened a window",
			step: "set-size",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "set-size", `"View":"None"`, `"View":"GameView"`)
			},
			detail: "GameView",
		},
		{
			name: "recording still at the default size",
			step: "record-at-set-size",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "record-at-set-size", `"Width":1000`, `"Width":640`)
			},
			detail: "recording is 640x400",
		},
		{
			name: "scene not opened",
			step: "open-scene",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "open-scene", `"Result":"Assets/Scenes/GameViewCaptureCheckScene.unity"`, `"Result":""`)
			},
			detail: "scene",
		},
		{
			name: "Play Mode not entered",
			step: "play-again",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "play-again", `"IsPlaying":true`, `"IsPlaying":false`)
			},
			detail: "Play Mode",
		},
		{
			name: "command exited with an error",
			step: "play",
			breakIt: func(t *testing.T, outputDir string) {
				writeTestFile(t, filepath.Join(outputDir, "play.exit"), "1\n")
			},
			detail: "exit 1",
		},
		{
			name: "step never ran",
			step: "stop-again",
			breakIt: func(t *testing.T, outputDir string) {
				for _, suffix := range []string{".exit", ".stdout"} {
					if err := os.Remove(filepath.Join(outputDir, "stop-again"+suffix)); err != nil {
						t.Fatal(err)
					}
				}
			},
			detail: "not run",
		},
		{
			name: "step the check does not know",
			step: "extra-step",
			breakIt: func(t *testing.T, outputDir string) {
				writeTestFile(t, filepath.Join(outputDir, "extra-step.exit"), "0\n")
			},
			detail: "no check",
		},
		{
			name: "Editor never became ready",
			step: "launch",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "launch", `"Ready":true`, `"Ready":false`)
			},
			detail: "ready",
		},
		{
			name: "Play Mode not left",
			step: "stop",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "stop", `"IsPlaying":false`, `"IsPlaying":true`)
			},
			detail: "did not leave Play Mode",
		},
		{
			name: "recording at a stale size",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "record-without-view", `"Width":640}`, `"Width":800}`)
			},
			detail: "800x480",
		},
		{
			name: "recording at a stale height",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "record-without-view", `"Height":480,`, `"Height":600,`)
			},
			detail: "recording is 640x600",
		},
		{
			name: "recording with an empty video file",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				var recording struct{ OutputPath string }
				readStepResponse(t, outputDir, "record-without-view", &recording)
				writeTestFile(t, recording.OutputPath, "")
			},
			detail: "missing or empty",
		},
		{
			name: "upside-down recording",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeTimelineSheet(t, outputDir, flippedVertically(markedCapture(320, 240, 320, 240)))
			},
			detail: "upside down or mirrored",
		},
		{
			name: "mirrored recording",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeTimelineSheet(t, outputDir, mirrored(markedCapture(320, 240, 320, 240)))
			},
			detail: "upside down or mirrored",
		},
		{
			name: "recording without the red mark",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				sheet := markedCapture(320, 240, 320, 240)
				fillRect(sheet, image.Rect(200, 20, 300, 120), skyColor)
				writeTimelineSheet(t, outputDir, sheet)
			},
			detail: "shows 0 red",
		},
		{
			name: "recording without the green mark",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				sheet := markedCapture(320, 240, 320, 240)
				fillRect(sheet, image.Rect(20, 160, 180, 220), skyColor)
				writeTimelineSheet(t, outputDir, sheet)
			},
			detail: "and 0 green",
		},
		{
			name: "stop response without IsPlaying",
			step: "stop",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "stop", `"IsPlaying":false,`, ``)
			},
			detail: "no IsPlaying",
		},
		{
			name: "recording without a video file",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				var recording struct{ OutputPath string }
				readStepResponse(t, outputDir, "record-without-view", &recording)
				if err := os.Remove(recording.OutputPath); err != nil {
					t.Fatal(err)
				}
			},
			detail: "video file",
		},
		{
			name: "keeper test failed",
			step: "keeper-tests",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "keeper-tests", `"FailedCount":0`, `"FailedCount":1`)
			},
			detail: "1 test(s) failed",
		},
		{
			name: "keeper test filter matched nothing",
			step: "keeper-tests",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "keeper-tests", `"PassedCount":3`, `"PassedCount":0`)
			},
			detail: "no test ran",
		},
		{
			name: "image file wider than the response says",
			step: "screenshot-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeCaptureImage(t, screenshotPath(t, outputDir, "screenshot-without-view"), markedCapture(800, 480, 800, 480))
			},
			detail: "image file is 800x480",
		},
		{
			name: "image file taller than the response says",
			step: "screenshot-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeCaptureImage(t, screenshotPath(t, outputDir, "screenshot-without-view"), markedCapture(640, 600, 640, 600))
			},
			detail: "image file is 640x600",
		},
		{
			name: "screenshot response with two images",
			step: "screenshot-after-view-closed",
			breakIt: func(t *testing.T, outputDir string) {
				shot := `{"ImagePath":"capture.png","Width":640,"Height":480}`
				writeTestFile(t, filepath.Join(outputDir, "screenshot-after-view-closed.stdout"), `{"Success":true,"Screenshots":[`+shot+`,`+shot+`]}`+"\n")
			},
			detail: "want one screenshot, got 2",
		},
		{
			name: "capture laid out for a taller frame",
			step: "screenshot-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeCaptureImage(t, screenshotPath(t, outputDir, "screenshot-without-view"), markedCapture(640, 480, 640, 600))
			},
			detail: "green mark",
		},
		{
			name: "overlay drawn at a larger scale",
			step: "screenshot-after-reset",
			breakIt: func(t *testing.T, outputDir string) {
				capture := markedCapture(640, 480, 640, 480)
				fillRect(capture, image.Rect(400, 20, 620, 240), redColor)
				writeCaptureImage(t, screenshotPath(t, outputDir, "screenshot-after-reset"), capture)
			},
			detail: "reaches",
		},
		{
			name: "overlay drawn without the cameras",
			step: "screenshot-at-set-size",
			breakIt: func(t *testing.T, outputDir string) {
				capture := filledImage(1000, 400, blackColor)
				fillRect(capture, image.Rect(880, 20, 980, 120), redColor)
				fillRect(capture, image.Rect(20, 320, 180, 380), greenColor)
				writeCaptureImage(t, screenshotPath(t, outputDir, "screenshot-at-set-size"), capture)
			},
			detail: "background",
		},
		{
			name: "capture file missing",
			step: "screenshot-after-view-closed",
			breakIt: func(t *testing.T, outputDir string) {
				if err := os.Remove(screenshotPath(t, outputDir, "screenshot-after-view-closed")); err != nil {
					t.Fatal(err)
				}
			},
			detail: "cannot be opened",
		},
		{
			name: "response that is not JSON",
			step: "open-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeTestFile(t, filepath.Join(outputDir, "open-view.stdout"), "Game view opened\n")
			},
			detail: "not JSON",
		},
		{
			name: "failed command that explains itself only on stderr",
			step: "close-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeTestFile(t, filepath.Join(outputDir, "close-view.exit"), "1\n")
				writeTestFile(t, filepath.Join(outputDir, "close-view.stdout"), "")
				writeTestFile(t, filepath.Join(outputDir, "close-view.stderr"), "\nError: the Game view could not be closed\n")
			},
			detail: "exit 1: Error: the Game view could not be closed",
		},
		{
			name: "failed command that wrote nothing",
			step: "open-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeTestFile(t, filepath.Join(outputDir, "open-view.exit"), "3\n")
				writeTestFile(t, filepath.Join(outputDir, "open-view.stdout"), "")
			},
			detail: "exit 3: no response and no stderr output",
		},
		{
			name: "exit code that is not a number",
			step: "play",
			breakIt: func(t *testing.T, outputDir string) {
				writeTestFile(t, filepath.Join(outputDir, "play.exit"), "killed\n")
			},
			detail: "exit code unreadable",
		},
		{
			name: "command that reported a failure with exit 0",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				replaceInStep(t, outputDir, "record-without-view", `"Success":true`, `"Success":false`)
			},
			detail: "reported a failure: Recording stopped.",
		},
		{
			name: "screenshot response without an image",
			step: "screenshot-with-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeTestFile(t, filepath.Join(outputDir, "screenshot-with-view.stdout"), `{"Success":true,"Screenshots":[]}`+"\n")
			},
			detail: "want one screenshot, got 0",
		},
		{
			name: "capture file that is not a PNG",
			step: "screenshot-with-view",
			breakIt: func(t *testing.T, outputDir string) {
				writeTestFile(t, screenshotPath(t, outputDir, "screenshot-with-view"), "truncated")
			},
			detail: "not a readable PNG",
		},
		{
			name: "recording without a timeline sheet",
			step: "record-without-view",
			breakIt: func(t *testing.T, outputDir string) {
				var recording struct{ TimelineSheetPath string }
				readStepResponse(t, outputDir, "record-without-view", &recording)
				if err := os.Remove(recording.TimelineSheetPath); err != nil {
					t.Fatal(err)
				}
			},
			detail: "cannot be opened",
		},
	}

	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			outputDir := prepareBatchEditorOutputs(t)
			testCase.breakIt(t, outputDir)

			code, report, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir})

			if code != 1 {
				t.Fatalf("exit code = %d, want 1\n%s", code, report)
			}
			row := reportRow(report, testCase.step)
			if !strings.HasPrefix(row, "| "+testCase.step+" | fail |") || !strings.Contains(row, testCase.detail) {
				t.Fatalf("row for %s = %q, want a failure naming %q\n%s", testCase.step, row, testCase.detail, report)
			}
			if failures := strings.Count(report, " | fail |"); failures != 1 {
				t.Fatalf("%d failing rows, want only %s\n%s", failures, testCase.step, report)
			}
		})
	}
}

// An output directory that is missing or is a file is a usage error, not a failed run, so the caller can tell a
// broken workflow from a broken tool.
func TestBatchEditorToolOutputsCheckRejectsUnusableOutputDir(t *testing.T) {
	cases := []struct {
		name        string
		outputDirAt func(t *testing.T) string
	}{
		{
			// The backslash makes this case fail on every OS when the message escapes the path, which %q does to
			// every Windows path: the message must name the directory exactly as the caller passed it.
			name: "missing",
			outputDirAt: func(t *testing.T) string {
				return filepath.Join(t.TempDir(), `missing\outputs`)
			},
		},
		{
			name: "a file",
			outputDirAt: func(t *testing.T) string {
				path := filepath.Join(t.TempDir(), "outputs.txt")
				writeTestFile(t, path, "not a directory")
				return path
			},
		},
	}

	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			outputDir := testCase.outputDirAt(t)

			code, _, stderr := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir})

			if code != 2 {
				t.Fatalf("exit code = %d, want 2", code)
			}
			if !strings.Contains(stderr, outputDir) {
				t.Fatalf("stderr does not name the directory: %q", stderr)
			}
		})
	}
}

// With a summary path the report is appended after what the file already holds, so it lands in the GitHub job
// summary next to other steps' output.
func TestBatchEditorToolOutputsCheckAppendsReportToSummary(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)
	summaryPath := filepath.Join(t.TempDir(), "summary.md")
	writeTestFile(t, summaryPath, "earlier step\n")

	code, report, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir, SummaryPath: summaryPath})

	if code != 0 {
		t.Fatalf("exit code = %d, want 0\n%s", code, report)
	}
	summary, err := os.ReadFile(summaryPath)
	if err != nil {
		t.Fatal(err)
	}
	if string(summary) != "earlier step\n"+report {
		t.Fatalf("summary = %q, want the earlier content followed by the report", summary)
	}
}

// A summary that cannot be written is a usage error even when every step passed, so the workflow does not report a
// success whose report went nowhere.
func TestBatchEditorToolOutputsCheckRejectsUnwritableSummary(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)
	summaryPath := filepath.Join(t.TempDir(), "missing", "summary.md")

	code, _, stderr := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir, SummaryPath: summaryPath})

	if code != 2 {
		t.Fatalf("exit code = %d, want 2", code)
	}
	if !strings.Contains(stderr, summaryPath) {
		t.Fatalf("stderr does not name the summary file: %q", stderr)
	}
}

// When the Editor log names no renderer, the report still has a Renderer line saying why the renderer is unknown,
// so a reader of the job summary is not left guessing which graphics device the captures came from. A macOS
// Editor log has no Renderer line.
func TestBatchEditorToolOutputsCheckReportsUnknownRenderer(t *testing.T) {
	cases := []struct {
		name    string
		editLog func(t *testing.T, logPath string)
		want    string
	}{
		{
			name: "no Editor log",
			editLog: func(t *testing.T, logPath string) {
				if err := os.Remove(logPath); err != nil {
					t.Fatal(err)
				}
			},
			want: "Renderer: unknown (no Editor log was saved)",
		},
		{
			name: "Editor log without a Renderer line",
			editLog: func(t *testing.T, logPath string) {
				writeTestFile(t, logPath, "GfxDevice: creating device client\n")
			},
			want: "Renderer: unknown (the Editor log has no Renderer line)",
		},
	}

	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			outputDir := prepareBatchEditorOutputs(t)
			testCase.editLog(t, filepath.Join(outputDir, "unity-editor.log"))

			code, report, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir})

			if code != 0 {
				t.Fatalf("exit code = %d, want 0\n%s", code, report)
			}
			if !strings.Contains(report, testCase.want) {
				t.Fatalf("report does not contain %q:\n%s", testCase.want, report)
			}
		})
	}
}
