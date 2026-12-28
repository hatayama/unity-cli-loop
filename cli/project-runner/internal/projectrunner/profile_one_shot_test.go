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

const profileTestAnswer = `{"Message":"Recorded 5.0 s of Play Mode, 1364 frames.","MedianMs":0.05,"Success":true}`

// newProfileFake reuses the fake of the shared one-shot requests.
func newProfileFake(t *testing.T) *recordVideoOneShotFake {
	t.Helper()
	fake := newRecordVideoOneShotFake()
	fake.stopResponse = profileTestAnswer
	fake.install(t)
	return fake
}

func runProfileForTest(ctx context.Context, args ...string) recordVideoOneShotRun {
	var stdout, stderr bytes.Buffer
	code := runSchemaToolCommand(ctx, unreachableConnection("/project"), "profile", args, "/project", &stdout, &stderr)
	return recordVideoOneShotRun{code: code, stdout: stdout.String(), stderr: stderr.String()}
}

// Verifies profile without --action measures for --seconds, five by default, and prints Unity's answer as it is, and
// that the options for Unity go with the start.
func TestRunProfile_WithoutAction_MeasuresWaitsAndAnswers(t *testing.T) {
	cases := map[string]struct {
		args      []string
		wantWait  time.Duration
		wantStart string
	}{
		"Default": {args: nil, wantWait: 5, wantStart: "--action start"},
		"Seconds": {args: []string{"--seconds", "2", "--compare"}, wantWait: 2, wantStart: "--compare --action start"},
		"Lines":   {args: []string{"--lines", "Spiker.Update"}, wantWait: 5, wantStart: "--lines Spiker.Update --action start"},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			fake := newProfileFake(t)

			run := runProfileForTest(context.Background(), testCase.args...)

			requireRecordVideoCalls(t, fake, "start", "wait", "stop")
			if fake.waitDuration != testCase.wantWait*time.Second {
				t.Fatalf("waited %v, want %v s", fake.waitDuration, testCase.wantWait)
			}
			if got := strings.Join(fake.startArgs, " "); got != testCase.wantStart {
				t.Fatalf("start args = %q, want %q", got, testCase.wantStart)
			}
			if run.code != 0 || !jsonEqual(t, run.stdout, profileTestAnswer) {
				t.Fatalf("run = %+v, want Unity's answer unchanged", run)
			}
			if _, isMarked := fake.stopParams["Interrupted"]; isMarked {
				t.Fatalf("stop params = %v, want no mark on a whole measurement", fake.stopParams)
			}
		})
	}
}

// Verifies a trigger runs after the start and before the wait, and the answer has what it returned.
func TestRunProfile_Trigger_RunsAfterTheStart(t *testing.T) {
	fake := newProfileFake(t)

	run := runProfileForTest(context.Background(), "--trigger", "simulate-keyboard --action Press --key Space")

	requireRecordVideoCalls(t, fake, "start", "trigger:simulate-keyboard", "wait", "stop")
	answer := struct {
		Message string
		Trigger struct {
			Command string
			Result  struct{ Completed bool }
		}
	}{}
	if err := json.Unmarshal([]byte(run.stdout), &answer); err != nil || run.code != 0 {
		t.Fatalf("run = %+v, err = %v", run, err)
	}
	if answer.Message == "" || !strings.Contains(answer.Trigger.Command, "simulate-keyboard") || !answer.Trigger.Result.Completed {
		t.Fatalf("answer = %+v", answer)
	}
}

// Verifies the message says that a trigger ran game code between two frames, where the measurement does not see it, and
// only for a trigger that does and a measurement of frames; --lines measures its method wherever it runs.
func TestRunProfile_TriggerOutsideTheFrames_IsNamedInTheMessage(t *testing.T) {
	cases := []struct {
		args []string
		want bool
	}{
		{args: []string{"--trigger", "simulate-mouse-ui --action Click --x 1 --y 1"}, want: true},
		{args: []string{"--trigger", "execute-dynamic-code --code 'Game.Open();'"}, want: true},
		{args: []string{"--trigger", "simulate-mouse-input --action Click --x 1 --y 1"}, want: false},
		{args: []string{"--trigger", "execute-dynamic-code --code 'Game.Open();'", "--lines", "Game.Open"}, want: false},
	}
	for _, testCase := range cases {
		t.Run(strings.Join(testCase.args, " "), func(t *testing.T) {
			newProfileFake(t)

			run := runProfileForTest(context.Background(), testCase.args...)

			answer := struct{ Message string }{}
			if err := json.Unmarshal([]byte(run.stdout), &answer); err != nil {
				t.Fatalf("run = %+v, err = %v", run, err)
			}
			if !strings.HasPrefix(answer.Message, "Recorded 5.0 s of Play Mode, 1364 frames.") ||
				strings.Contains(answer.Message, profileTriggerBetweenFramesNote) != testCase.want {
				t.Fatalf("Message = %q, want the note: %v", answer.Message, testCase.want)
			}
		})
	}
}

// Verifies a failed trigger and an interrupt end the measurement at once with a request the caller's cancellation does
// not reach, tell Unity that it was cut short, and report the failure with the measurement attached.
func TestRunProfile_FailedTriggerOrInterrupt_EndsTheMeasurement(t *testing.T) {
	cases := map[string]struct {
		args      []string
		interrupt bool
		wantCode  string
		wantCalls []string
	}{
		"FailedTrigger": {
			args:      []string{"--trigger", "execute-dynamic-code --code 'Game.Open();'"},
			wantCode:  profileTriggerFailedErrorCode,
			wantCalls: []string{"start", "trigger:execute-dynamic-code", "stop"},
		},
		"Interrupt": {
			interrupt: true,
			wantCode:  profileCancelledErrorCode,
			wantCalls: []string{"start", "wait", "stop"},
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			fake := newProfileFake(t)
			fake.triggerStdout = `{"Success":false,"Message":"no such key"}`
			ctx, cancel := context.WithCancel(context.Background())
			defer cancel()
			fake.onWait = func(ctx context.Context) error {
				if testCase.interrupt {
					cancel()
				}
				return ctx.Err()
			}

			run := runProfileForTest(ctx, testCase.args...)

			requireRecordVideoCalls(t, fake, testCase.wantCalls...)
			if fake.stopCtxErr != nil {
				t.Fatalf("the stop was sent with a cancelled context: %v", fake.stopCtxErr)
			}
			if fake.stopParams["Interrupted"] != true {
				t.Fatalf("stop params = %v, want Interrupted, or --compare reads this measurement later", fake.stopParams)
			}
			cliError := hotReloadErrorEnvelope(t, run.stderr).Error
			measurement, _ := cliError.Details["Measurement"].(map[string]any)
			if run.code != 1 || cliError.ErrorCode != testCase.wantCode || measurement["MedianMs"] != 0.05 {
				t.Fatalf("run = %+v, want %s with the measurement", run, testCase.wantCode)
			}
			if message, _ := measurement["Message"].(string); strings.Contains(message, profileTriggerBetweenFramesNote) {
				t.Fatalf("Message = %q, but a failed trigger ran no game code", message)
			}
		})
	}
}

// Verifies a start Unity refuses and a measurement without a result are printed as Unity wrote them, with a failing
// exit code; after a refused start nothing else is sent.
func TestRunProfile_FailureOfUnity_IsPrintedAsItIs(t *testing.T) {
	const refusal = `{"Message":"Play Mode is not active.","Success":false}`
	for name, atStart := range map[string]bool{"Start": true, "Stop": false} {
		t.Run(name, func(t *testing.T) {
			fake := newProfileFake(t)
			wantCalls := []string{"start", "wait", "stop"}
			fake.stopResponse = refusal
			if atStart {
				fake.startResponse = refusal
				wantCalls = []string{"start"}
			}

			run := runProfileForTest(context.Background())

			requireRecordVideoCalls(t, fake, wantCalls...)
			if run.code != 1 || !jsonEqual(t, run.stdout, refusal) {
				t.Fatalf("run = %+v, want the refusal and exit 1", run)
			}
		})
	}
}

// Verifies an Editor too slow behind other windows is in front only while it is measured, and the answer says so.
func TestRunProfile_Throttled_BringsUnityToTheFrontMeanwhile(t *testing.T) {
	fake := newProfileFake(t)
	fake.startResponse = recordVideoTestThrottledStart
	installRecordVideoFocusFake(t, fake, nil)

	run := runProfileForTest(context.Background())

	requireRecordVideoCalls(t, fake, "start", "focus", "wait", "stop", "restore")
	if !strings.Contains(run.stdout, "brought it to the front while measuring") {
		t.Fatalf("stdout = %s", run.stdout)
	}
}

// Verifies --action start and stop are the plain tool call.
func TestRunProfile_WithAction_IsThePlainCall(t *testing.T) {
	root := t.TempDir()
	server := startFakeUnityResultServer(t, root, "profile", profileTestAnswer)
	var stdout, stderr bytes.Buffer

	code := runSchemaToolCommand(context.Background(), server.connection, "profile", []string{"--action", "stop"}, root, &stdout, &stderr)

	if sent := server.receivedRequest(t); sent["Action"] != "stop" {
		t.Fatalf("sent %#v, want Action stop", sent)
	}
	if code != 0 || !jsonEqual(t, stdout.String(), profileTestAnswer) {
		t.Fatalf("code = %d, stdout = %s, stderr = %s", code, stdout.String(), stderr.String())
	}
}

// Verifies flags that cannot work are refused by name before anything is sent.
func TestRunProfile_InvalidFlags_SendNothing(t *testing.T) {
	cases := map[string]struct {
		args []string
		want string
	}{
		"TooLong":           {[]string{"--seconds", "61"}, "--seconds must be an integer from 1 to 60"},
		"Zero":              {[]string{"--seconds=0"}, "--seconds must be an integer from 1 to 60"},
		"NoNumber":          {[]string{"--seconds", "soon"}, "--seconds must be an integer from 1 to 60"},
		"SecondsWithAction": {[]string{"--action", "start", "--seconds", "5"}, "--seconds measures and answers in one command"},
		"TriggerWithAction": {[]string{"--trigger", "get-logs", "--action=stop"}, "--trigger measures and answers in one command"},
		"Nested":            {[]string{"--trigger", "profile --seconds 1"}, "--trigger cannot run profile inside its own measurement"},
		"PausingTrigger":    {[]string{"--trigger", "enable-pause-point --file A.cs --line 1 --await"}, "must use --mode trace"},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			fake := newProfileFake(t)

			run := runProfileForTest(context.Background(), testCase.args...)

			requireRecordVideoCalls(t, fake)
			if run.code != 1 || !strings.Contains(run.stderr, testCase.want) {
				t.Fatalf("run = %+v, want %q", run, testCase.want)
			}
		})
	}
}

// Verifies a dialog that keeps the stop from running is reported as a measurement that goes on, with the way to get it.
func TestRunProfile_DialogBlocksTheStop_SaysHowToGetTheMeasurement(t *testing.T) {
	newProfileFake(t)
	sendOneShotRequest = func(context.Context, unityipc.Connection, oneShotRequest) (toolExecutionResult, error) {
		dialogs := []statusDialog{commandDialogPlayerStoppedDialog()}
		return toolExecutionResult{exitCode: 1}, notSentBlockedByDialog("profile", dialogs, true)
	}

	run := runProfileForTest(context.Background())

	if run.code != 1 || !strings.Contains(run.stderr, "ends by itself after 60 s") ||
		!strings.Contains(run.stderr, "uloop profile --action stop") {
		t.Fatalf("run = %+v", run)
	}
}

func jsonEqual(t *testing.T, got string, want string) bool {
	t.Helper()
	normalize := func(text string) string {
		var value any
		if err := json.NewDecoder(strings.NewReader(text)).Decode(&value); err != nil && err != io.EOF {
			t.Fatalf("not JSON: %v\n%s", err, text)
		}
		encoded, err := json.Marshal(value)
		if err != nil {
			t.Fatal(err)
		}
		return string(encoded)
	}
	return normalize(got) == normalize(want)
}
