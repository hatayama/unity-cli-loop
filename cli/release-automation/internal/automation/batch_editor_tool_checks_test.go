package automation

import (
	"path/filepath"
	"strings"
	"testing"
)

// Each tool that answers without doing its work fails its own step and no other, with a detail naming what is wrong.
// A response can say Success and exit 0 while the tool did nothing, so these cases keep both and change only the
// field that shows the effect.
func TestBatchEditorToolChecksFailOnlyTheToolWithoutAnEffect(t *testing.T) {
	cases := []struct {
		name        string
		step        string
		old         string
		replacement string
		detail      string
	}{
		{name: "restart reused the running Editor", step: "restart", old: `"Restarted":true`, replacement: `"Restarted":false`, detail: "not restarted"},
		{name: "second launch started another Editor", step: "launch-again", old: `"AlreadyRunning":true`, replacement: `"AlreadyRunning":false`, detail: "already running"},
		{name: "restarted Editor not ready", step: "restart", old: `"Ready":true`, replacement: `"Ready":false`, detail: "did not become ready"},
		{name: "running Editor not ready", step: "launch-again", old: `"Ready":true`, replacement: `"Ready":false`, detail: "did not become ready"},
		{name: "Editor stayed in Release", step: "debug-optimization", old: `"Current":"Debug"`, replacement: `"Current":"Release"`, detail: "Release"},
		{name: "Editor busy", step: "status", old: `"State":"Ready"`, replacement: `"State":"Busy"`, detail: "Busy"},
		{name: "list without the project's tools", step: "list", old: "hot-reload\n", replacement: "", detail: "hot-reload"},
		{name: "sync wrote nothing", step: "sync", old: "Tools synced", replacement: "Nothing to do", detail: "Tools synced"},
		{name: "greeting without the name", step: "hello-world", old: "Hello, Batch!", replacement: "Hello, World!", detail: "Hello, Batch!"},
		{name: "method called without its options", step: "method-tool", old: `"Batch 1","Batch 2"`, replacement: `"Batch 1","Batch 2","Batch 3"`, detail: "[Batch 1 Batch 2]"},
		{name: "the first camera lost the set size", step: "first-camera-size", old: `"Result":"1000x400"`, replacement: `"Result":"640x480"`, detail: "want \"1000x400\""},
		{name: "another scene open", step: "open-scene-again", old: `"Result":"Assets/Scenes/GameViewCaptureCheckScene.unity"`, replacement: `"Result":""`, detail: "scene"},
		{name: "compile response without Success", step: "compile", old: `"Success":true`, replacement: `"Other":true`, detail: "no Success"},
		{name: "object not found", step: "find-game-objects", old: `"Name":"CaptureMarks"`, replacement: `"Name":"Main Camera"`, detail: "CaptureMarks"},
		{name: "object missing from the hierarchy", step: "get-hierarchy", old: `"name":"CaptureMarks"`, replacement: `"name":"Other"`, detail: "CaptureMarks"},
		{name: "log not found", step: "get-logs", old: `"DisplayedCount":1`, replacement: `"DisplayedCount":0`, detail: "0 log"},
		{name: "log still there after the clear", step: "get-logs-after-clear", old: `"DisplayedCount":0`, replacement: `"DisplayedCount":1`, detail: "1 log(s), want 0"},
		{name: "logs response without a count", step: "get-logs-after-clear", old: `"DisplayedCount":0,`, replacement: ``, detail: "no DisplayedCount"},
		{name: "unexpected dialog", step: "get-dialogs", old: `"Dialogs":[]`, replacement: `"Dialogs":[{"Title":"Unity"}]`, detail: "1 dialog"},
		{name: "dialogs response without a list", step: "get-dialogs", old: `"Dialogs":[]`, replacement: `"Other":[]`, detail: "no Dialogs"},
		{name: "key press never seen", step: "simulate-keyboard", old: `"PressEdgeObserved":true`, replacement: `"PressEdgeObserved":false`, detail: "key press"},
		{name: "another mouse action", step: "simulate-mouse-input", old: `"Action":"Click"`, replacement: `"Action":"Scroll"`, detail: "Scroll"},
		{name: "click stopped by a pause point", step: "simulate-mouse-input", old: `"InterruptedByPausePoint":false`, replacement: `"InterruptedByPausePoint":true`, detail: "interrupted"},
		{name: "click for another width", step: "simulate-mouse-input", old: `"GameViewWidth":640.0`, replacement: `"GameViewWidth":500.0`, detail: "500x480"},
		{name: "click for another height", step: "simulate-mouse-input", old: `"GameViewHeight":480.0`, replacement: `"GameViewHeight":400.0`, detail: "640x400"},
		{name: "click injected at another x", step: "simulate-mouse-input", old: `"InjectedUnityPositionX":100.0`, replacement: `"InjectedUnityPositionX":380.0`, detail: "(380, 380)"},
		{name: "click injected without the flip", step: "simulate-mouse-input", old: `"InjectedUnityPositionY":380.0`, replacement: `"InjectedUnityPositionY":100.0`, detail: "(100, 100)"},
		{name: "click at the set size placed in the default view", step: "click-at-set-size", old: `"GameViewWidth":1000.0`, replacement: `"GameViewWidth":640.0`, detail: "640x400"},
		{name: "click at the set size flipped with the default height", step: "click-at-set-size", old: `"InjectedUnityPositionY":100.0`, replacement: `"InjectedUnityPositionY":180.0`, detail: "(900, 180)"},
		{name: "width not applied", step: "set-size", old: `"CurrentWidth":1000`, replacement: `"CurrentWidth":640`, detail: "640x400"},
		{name: "height not applied", step: "set-size", old: `"CurrentHeight":400`, replacement: `"CurrentHeight":480`, detail: "1000x480"},
		{name: "capture reports another view width", step: "screenshot-at-set-size", old: `"GameViewWidth":1000.0`, replacement: `"GameViewWidth":640.0`, detail: "reports a 640x400 view"},
		{name: "capture reports another view height", step: "screenshot-at-set-size", old: `"GameViewHeight":400.0`, replacement: `"GameViewHeight":480.0`, detail: "reports a 1000x480 view"},
		{name: "capture reports an input offset", step: "screenshot-at-set-size", old: `"ImageToInputOffsetY":0`, replacement: `"ImageToInputOffsetY":21`, detail: "offset of 21"},
		{name: "view not closed", step: "close-view", old: `"Result":"closed"`, replacement: `"Result":""`, detail: "want \"closed\""},
		{name: "pause left Play Mode", step: "pause", old: `"IsPlaying":true`, replacement: `"IsPlaying":false`, detail: "IsPlaying is false"},
		{name: "step left Play Mode", step: "step-frame", old: `"IsPlaying":true`, replacement: `"IsPlaying":false`, detail: "IsPlaying is false"},
		{name: "resume left Play Mode", step: "resume", old: `"IsPlaying":true`, replacement: `"IsPlaying":false`, detail: "IsPlaying is false"},
		{name: "resume without a pause before it", step: "resume", old: `"ResumedFromPause":true`, replacement: `"ResumedFromPause":false`, detail: "was not paused"},
		{name: "Play Mode not paused", step: "pause", old: `"IsPaused":true`, replacement: `"IsPaused":false`, detail: "not paused"},
		{name: "step left the pause", step: "step-frame", old: `"IsPaused":true`, replacement: `"IsPaused":false`, detail: "not paused"},
		{name: "Play Mode still paused", step: "resume", old: `"IsPaused":false`, replacement: `"IsPaused":true`, detail: "still paused"},
		{name: "resume response without IsPaused", step: "resume", old: `"IsPaused":false,`, replacement: ``, detail: "no IsPaused"},
		{name: "resume opened a Game view", step: "no-view-after-resume", old: `"View":"None"`, replacement: `"View":"GameView"`, detail: "GameView"},
		{name: "default play settings not applied", step: "use-default-play-settings", old: `"Result":"default"`, replacement: `"Result":""`, detail: "want \"default\""},
		{name: "reload on entering Play Mode lost Run In Background", step: "runs-in-background", old: `"Result":"on"`, replacement: `"Result":"off"`, detail: "want \"on\""},
		{name: "Play Mode changed the project's setting", step: "project-setting-after-play", old: `"Result":"off"`, replacement: `"Result":"on"`, detail: "want \"off\""},
		{name: "play settings not restored", step: "restore-play-settings", old: `"Result":"restored"`, replacement: `"Result":""`, detail: "want \"restored\""},
		{name: "releasing a pause that is not there opened a Game view", step: "no-view-after-release", old: `"View":"None"`, replacement: `"View":"GameView"`, detail: "GameView"},
		{name: "a harness left a Game view", step: "no-view-after-harnesses", old: `"View":"None"`, replacement: `"View":"GameView"`, detail: "GameView"},
		{name: "no watch cleared", step: "clear-watch", old: `"ClearedCount":1`, replacement: `"ClearedCount":0`, detail: "cleared 0"},
		{name: "a test failed", step: "play-mode-tests", old: `"FailedCount":0`, replacement: `"FailedCount":2`, detail: "2 test(s) failed"},
		{name: "cancel found nothing to cancel", step: "cancel", old: `"Outcome":"Cancelled"`, replacement: `"Outcome":"NothingRunning"`, detail: "NothingRunning"},
		{name: "cancel stopped another tool", step: "cancel", old: `"RunningToolName":"run-tests"`, replacement: `"RunningToolName":"compile"`, detail: "compile"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			outputDir := prepareBatchEditorOutputs(t)
			replaceInStep(t, outputDir, testCase.step, testCase.old, testCase.replacement)

			requireOnlyFailingStep(t, outputDir, testCase.step, testCase.detail)
		})
	}
}

// A watch must be evaluated again by a stepped frame: one value is only what enable-watch read, and an unchanged
// value means that the frame did not advance.
func TestBatchEditorToolChecksNeedAWatchValueFromTheSteppedFrame(t *testing.T) {
	cases := []struct {
		name    string
		history string
		detail  string
	}{
		{name: "only the first value", history: `{"Value":"10"}`, detail: "1 value"},
		{name: "frame did not advance", history: `{"Value":"10"},{"Value":"10"}`, detail: "did not advance"},
		{name: "value that is not a number", history: `{"Value":"10"},{"Value":"none"}`, detail: "not a frame number"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			outputDir := prepareBatchEditorOutputs(t)
			writeTestFile(t, filepath.Join(outputDir, "get-watch-values.stdout"), `{"Success":true,"Watches":[{"History":[`+testCase.history+`]}]}`+"\n")

			requireOnlyFailingStep(t, outputDir, "get-watch-values", testCase.detail)
		})
	}
}

// A watch response without the registered watch fails instead of reading a history that is not there.
func TestBatchEditorToolChecksRejectAMissingWatch(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)
	writeTestFile(t, filepath.Join(outputDir, "get-watch-values.stdout"), `{"Success":true,"Watches":[]}`+"\n")

	requireOnlyFailingStep(t, outputDir, "get-watch-values", "want one watch, got 0")
}

// A test filter that matches fewer tests than the suite holds fails, so a renamed assembly cannot pass by running
// almost nothing.
func TestBatchEditorToolChecksNeedTheWholeTestSuite(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)
	writeTestFile(t, filepath.Join(outputDir, "play-mode-tests.stdout"), `{"Success":true,"PassedCount":3,"FailedCount":0}`+"\n")

	requireOnlyFailingStep(t, outputDir, "play-mode-tests", "only 3 test(s) passed")
}

// A command that prints text instead of JSON is judged by its exit code too: output left from before the failure must
// not pass the step.
func TestBatchEditorToolChecksFailATextCommandThatExitedWithAnError(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)
	writeTestFile(t, filepath.Join(outputDir, "list.exit"), "1\n")
	writeTestFile(t, filepath.Join(outputDir, "list.stderr"), "Error: the tool list is incomplete\n")

	requireOnlyFailingStep(t, outputDir, "list", "exit 1: Error: the tool list is incomplete")
}

// A command that must refuse in a batch Editor fails its step both when it succeeds and when it fails for another
// reason, such as an Editor that does not answer.
func TestBatchEditorToolChecksNeedTheExpectedRefusal(t *testing.T) {
	cases := []struct {
		name   string
		exit   string
		stderr string
		detail string
	}{
		{name: "succeeded", exit: "0\n", stderr: "", detail: "exit 0, want a refusal"},
		{name: "failed for another reason", exit: "1\n", stderr: "Error: Unity is not reachable\n", detail: "Error: Unity is not reachable"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			outputDir := prepareBatchEditorOutputs(t)
			writeTestFile(t, filepath.Join(outputDir, "refuse-focus-window.exit"), testCase.exit)
			writeTestFile(t, filepath.Join(outputDir, "refuse-focus-window.stderr"), testCase.stderr)

			requireOnlyFailingStep(t, outputDir, "refuse-focus-window", testCase.detail)
		})
	}
}

// get-dialogs cannot look into Unity's windows on Linux, so there its platform refusal passes. Any other failure, such
// as an Editor that does not answer, still fails the step.
func TestBatchEditorToolChecksAcceptOnlyThePlatformRefusalFromGetDialogs(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)
	writeTestFile(t, filepath.Join(outputDir, "get-dialogs.exit"), "1\n")
	writeTestFile(t, filepath.Join(outputDir, "get-dialogs.stdout"), "")
	writeTestFile(t, filepath.Join(outputDir, "get-dialogs.stderr"),
		`{"Success":false,"Error":{"ErrorCode":"DIALOG_NOT_ANSWERABLE","Message":"looking for dialogs in Unity's windows is supported only on macOS and Windows"}}`+"\n")

	code, report, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir})
	if code != 0 {
		t.Fatalf("exit code = %d, want 0\n%s", code, report)
	}

	writeTestFile(t, filepath.Join(outputDir, "get-dialogs.stderr"), "Error: Unity is not reachable\n")

	requireOnlyFailingStep(t, outputDir, "get-dialogs", "Error: Unity is not reachable")
}

// A failed harness is reported with its own FAIL line, without the terminal colors. Its last line can be something
// else, such as the response it dumped, and stderr can hold a notice that has nothing to do with the failure.
func TestBatchEditorToolChecksReportTheHarnessFailLine(t *testing.T) {
	outputDir := prepareBatchEditorOutputs(t)
	writeTestFile(t, filepath.Join(outputDir, "harness-hot-reload.exit"), "1\n")
	writeTestFile(t, filepath.Join(outputDir, "harness-hot-reload.stdout"),
		"\x1b[36m[hot-reload]\x1b[0m Starting Play Mode...\n\x1b[36m[hot-reload]\x1b[0m FAIL: expected PatchedTotal>=1\n{\"Success\":true}\n")
	writeTestFile(t, filepath.Join(outputDir, "harness-hot-reload.stderr"), "waiting for the Editor\n")

	requireOnlyFailingStep(t, outputDir, "harness-hot-reload", "exit 1: [hot-reload] FAIL: expected PatchedTotal>=1 |")
}

// A harness that stops without a verdict fails: on exit 0 because it never printed PASS, and on another exit code
// with the first stderr line as the reason.
func TestBatchEditorToolChecksRejectAHarnessWithoutAVerdict(t *testing.T) {
	cases := []struct {
		name   string
		exit   string
		stderr string
		detail string
	}{
		{name: "exit 0 without PASS", exit: "0\n", stderr: "", detail: "no PASS line"},
		{name: "stopped before the first check", exit: "2\n", stderr: "Unsupported platform: Linux\n", detail: "exit 2: Unsupported platform: Linux"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			outputDir := prepareBatchEditorOutputs(t)
			writeTestFile(t, filepath.Join(outputDir, "harness-hot-reload.exit"), testCase.exit)
			writeTestFile(t, filepath.Join(outputDir, "harness-hot-reload.stdout"), "[hot-reload] Starting Play Mode...\n")
			writeTestFile(t, filepath.Join(outputDir, "harness-hot-reload.stderr"), testCase.stderr)

			requireOnlyFailingStep(t, outputDir, "harness-hot-reload", testCase.detail)
		})
	}
}

// requireOnlyFailingStep runs the check and fails the test unless step is the only failing row and its detail
// contains the expected text.
func requireOnlyFailingStep(t *testing.T, outputDir string, step string, detail string) {
	t.Helper()
	code, report, _ := runBatchEditorCheck(t, BatchEditorToolOutputsOptions{OutputDir: outputDir})
	if code != 1 {
		t.Fatalf("exit code = %d, want 1\n%s", code, report)
	}
	row := reportRow(report, step)
	if !strings.HasPrefix(row, "| "+step+" | fail |") || !strings.Contains(row, detail) {
		t.Fatalf("row for %s = %q, want a failure naming %q\n%s", step, row, detail, report)
	}
	if failures := strings.Count(report, " | fail |"); failures != 1 {
		t.Fatalf("%d failing rows, want only %s\n%s", failures, step, report)
	}
}
