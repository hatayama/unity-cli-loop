package projectrunner

import (
	"bytes"
	"context"
	"encoding/json"
	"io"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const screenshotTestCaptureResponse = `{"Success":true,"ScreenshotCount":1,"Screenshots":[{"ImagePath":"/shots/after.png"}]}`

// screenshotOneShotFake replaces the trigger, the delay, and the capture and records them in order.
type screenshotOneShotFake struct {
	calls           []string
	captureArgs     []string
	resolveFails    bool
	captureResponse string
	triggerStdout   string
	triggerStderr   string
	triggerExit     int
	waitDuration    time.Duration
	waitErr         error
}

func newScreenshotOneShotFake() *screenshotOneShotFake {
	return &screenshotOneShotFake{captureResponse: screenshotTestCaptureResponse, triggerStdout: `{"Success":true}`}
}

func (fake *screenshotOneShotFake) install(t *testing.T) {
	t.Helper()
	originalResolve := resolveScreenshotParams
	originalCapture := sendScreenshotCapture
	originalWait := waitForScreenshotDelay
	originalDispatch := dispatchPausePointTriggerCommand
	t.Cleanup(func() {
		resolveScreenshotParams = originalResolve
		sendScreenshotCapture = originalCapture
		waitForScreenshotDelay = originalWait
		dispatchPausePointTriggerCommand = originalDispatch
	})

	resolveScreenshotParams = func(_ unityipc.Connection, args []string, _ string, _ io.Writer) (map[string]any, bool) {
		fake.calls = append(fake.calls, "resolve")
		fake.captureArgs = args
		return map[string]any{}, !fake.resolveFails
	}
	sendScreenshotCapture = func(_ context.Context, _ unityipc.Connection, _ map[string]any, _ io.Writer) toolExecutionResult {
		fake.calls = append(fake.calls, "capture")
		return fakeToolResult(fake.captureResponse)
	}
	waitForScreenshotDelay = func(_ context.Context, duration time.Duration) error {
		fake.calls = append(fake.calls, "wait")
		fake.waitDuration = duration
		return fake.waitErr
	}
	dispatchPausePointTriggerCommand = func(
		_ context.Context, _ unityipc.Connection, command string, _ []string, _ string, stdout io.Writer, stderr io.Writer,
	) int {
		fake.calls = append(fake.calls, "trigger:"+command)
		_, _ = io.WriteString(stdout, fake.triggerStdout)
		_, _ = io.WriteString(stderr, fake.triggerStderr)
		return fake.triggerExit
	}
}

type screenshotOneShotRun struct {
	code   int
	stdout string
	stderr string
}

func runScreenshotForTest(ctx context.Context, args []string) screenshotOneShotRun {
	var stdout, stderr bytes.Buffer
	code := runScreenshotCommand(ctx, unreachableConnection("/project"), args, "/project", &stdout, &stderr)
	return screenshotOneShotRun{code: code, stdout: stdout.String(), stderr: stderr.String()}
}

func requireScreenshotCalls(t *testing.T, fake *screenshotOneShotFake, want ...string) {
	t.Helper()
	if strings.Join(fake.calls, ",") != strings.Join(want, ",") {
		t.Fatalf("calls = %v, want %v", fake.calls, want)
	}
}

// screenshotOneShotPayload decodes the capture response with the Trigger report the one-shot adds.
type screenshotOneShotPayload struct {
	Success bool `json:"Success"`
	Trigger *struct {
		Command      string                  `json:"Command"`
		DelaySeconds float64                 `json:"DelaySeconds"`
		Result       pausePointTriggerResult `json:"Result"`
	} `json:"Trigger"`
}

func decodeScreenshotOneShotPayload(t *testing.T, stdout string) screenshotOneShotPayload {
	t.Helper()
	var payload screenshotOneShotPayload
	if err := json.Unmarshal([]byte(stdout), &payload); err != nil {
		t.Fatalf("stdout is not the capture JSON: %v\n%s", err, stdout)
	}
	return payload
}

// Verifies the trigger runs first, the delay is waited after it returns, and the capture gets the
// remaining arguments without the CLI-only flags; the response names the trigger and the delay.
func TestScreenshotOneShotRunsTriggerThenDelayThenCapture(t *testing.T) {
	fake := newScreenshotOneShotFake()
	fake.install(t)

	run := runScreenshotForTest(context.Background(), []string{
		"--trigger", "simulate-keyboard --action Press --key Space",
		"--delay-seconds", "0.25",
		"--capture-mode", "rendering",
		"--output-file-name", "after",
	})

	if run.code != 0 {
		t.Fatalf("exit code = %d, stderr = %s", run.code, run.stderr)
	}
	requireScreenshotCalls(t, fake, "resolve", "trigger:simulate-keyboard", "wait", "capture")
	if fake.waitDuration != 250*time.Millisecond {
		t.Fatalf("wait = %v, want 250ms", fake.waitDuration)
	}
	if strings.Join(fake.captureArgs, " ") != "--capture-mode rendering --output-file-name after" {
		t.Fatalf("capture args = %v", fake.captureArgs)
	}
	payload := decodeScreenshotOneShotPayload(t, run.stdout)
	if !payload.Success || payload.Trigger == nil || payload.Trigger.Command != "simulate-keyboard --action Press --key Space" ||
		payload.Trigger.DelaySeconds != 0.25 {
		t.Fatalf("payload = %s", run.stdout)
	}
}

// Verifies a delay without a trigger waits and then captures, and reports the delay without a command.
func TestScreenshotOneShotWithOnlyADelayWaitsThenCaptures(t *testing.T) {
	fake := newScreenshotOneShotFake()
	fake.install(t)

	run := runScreenshotForTest(context.Background(), []string{"--delay-seconds", "2"})

	if run.code != 0 {
		t.Fatalf("exit code = %d, stderr = %s", run.code, run.stderr)
	}
	requireScreenshotCalls(t, fake, "resolve", "wait", "capture")
	payload := decodeScreenshotOneShotPayload(t, run.stdout)
	if payload.Trigger == nil || payload.Trigger.Command != "" || payload.Trigger.DelaySeconds != 2 {
		t.Fatalf("payload = %s", run.stdout)
	}
}

// Verifies a trigger that fails takes no screenshot and reports the trigger result in the error.
func TestScreenshotOneShotTakesNoScreenshotWhenTheTriggerFails(t *testing.T) {
	fake := newScreenshotOneShotFake()
	fake.triggerStdout = ""
	fake.triggerStderr = "unknown key"
	fake.triggerExit = 1
	fake.install(t)

	run := runScreenshotForTest(context.Background(), []string{"--trigger", "simulate-keyboard --action Press --key Nope"})

	if run.code == 0 {
		t.Fatal("a failed trigger returned exit code 0")
	}
	requireScreenshotCalls(t, fake, "resolve", "trigger:simulate-keyboard")
	if !strings.Contains(run.stderr, "SCREENSHOT_TRIGGER_FAILED") || !strings.Contains(run.stderr, "unknown key") {
		t.Fatalf("stderr = %s", run.stderr)
	}
}

// Verifies a trigger that reports Success:false also takes no screenshot.
func TestScreenshotOneShotTakesNoScreenshotWhenTheTriggerReportsFailure(t *testing.T) {
	fake := newScreenshotOneShotFake()
	fake.triggerStdout = `{"Success":false,"Message":"not in Play Mode"}`
	fake.install(t)

	run := runScreenshotForTest(context.Background(), []string{"--trigger", "simulate-keyboard --action Press --key Space"})

	if run.code == 0 {
		t.Fatal("a trigger that reported failure returned exit code 0")
	}
	requireScreenshotCalls(t, fake, "resolve", "trigger:simulate-keyboard")
}

// Verifies a cancelled delay takes no screenshot.
func TestScreenshotOneShotTakesNoScreenshotWhenTheDelayIsCancelled(t *testing.T) {
	fake := newScreenshotOneShotFake()
	fake.waitErr = context.Canceled
	fake.install(t)

	run := runScreenshotForTest(context.Background(), []string{"--delay-seconds", "5"})

	if run.code == 0 {
		t.Fatal("a cancelled delay returned exit code 0")
	}
	requireScreenshotCalls(t, fake, "resolve", "wait")
}

// Verifies a plain screenshot without the CLI-only flags is sent unchanged, without a wait or a Trigger report.
func TestScreenshotWithoutCLIOnlyFlagsIsThePlainCapture(t *testing.T) {
	fake := newScreenshotOneShotFake()
	fake.install(t)

	run := runScreenshotForTest(context.Background(), []string{"--window-name", "Scene"})

	if run.code != 0 {
		t.Fatalf("exit code = %d, stderr = %s", run.code, run.stderr)
	}
	requireScreenshotCalls(t, fake, "resolve", "capture")
	if strings.Join(fake.captureArgs, " ") != "--window-name Scene" {
		t.Fatalf("capture args = %v", fake.captureArgs)
	}
	if payload := decodeScreenshotOneShotPayload(t, run.stdout); payload.Trigger != nil {
		t.Fatalf("a plain capture got a Trigger report: %s", run.stdout)
	}
}

// Verifies the delay is refused outside 0 to 60 seconds, when not a number, and when empty, before
// anything runs; a screenshot trigger is refused too.
func TestScreenshotOneShotRejectsBadValuesBeforeRunningAnything(t *testing.T) {
	for name, args := range map[string][]string{
		"negative delay":     {"--delay-seconds", "-1"},
		"delay above 60":     {"--delay-seconds", "60.5"},
		"delay not a number": {"--delay-seconds", "soon"},
		"empty delay":        {"--delay-seconds", ""},
		"empty trigger":      {"--trigger", ""},
		"screenshot trigger": {"--trigger", "screenshot --capture-mode rendering"},
	} {
		t.Run(name, func(t *testing.T) {
			fake := newScreenshotOneShotFake()
			fake.install(t)

			run := runScreenshotForTest(context.Background(), args)

			if run.code == 0 {
				t.Fatalf("args %v were accepted", args)
			}
			requireScreenshotCalls(t, fake)
		})
	}
}

// Verifies the capture arguments are resolved before the trigger runs, so the time after the delay is only
// the capture request, and arguments that cannot be resolved stop the run before the trigger.
func TestScreenshotOneShotResolvesArgumentsBeforeTheTrigger(t *testing.T) {
	fake := newScreenshotOneShotFake()
	fake.resolveFails = true
	fake.install(t)

	run := runScreenshotForTest(context.Background(), []string{"--trigger", "simulate-keyboard --key Space", "--capture-mode", "rendering"})

	if run.code != 1 {
		t.Fatalf("exit code = %d, want 1", run.code)
	}
	requireScreenshotCalls(t, fake, "resolve")
}
