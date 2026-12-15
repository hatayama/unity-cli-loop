package projectrunner

import (
	"context"
	"errors"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

const recordVideoTestThrottledStart = `{"Success":true,"ThrottledInBackground":true}`

// installRecordVideoFocusFake records "focus" and "restore" in fake.calls, in order with the requests.
func installRecordVideoFocusFake(t *testing.T, fake *recordVideoOneShotFake, focusErr error) *error {
	t.Helper()
	original := recordVideoFocusDeps
	t.Cleanup(func() { recordVideoFocusDeps = original })
	restoreCtxErr := new(error)
	recordVideoFocusDeps = func() connectionRetryDeps {
		return connectionRetryDeps{
			findRunningUnityProcess: func(context.Context, string) (*unityprocess.UnityProcess, error) {
				return &unityprocess.UnityProcess{Pid: 42}, nil
			},
			focusUnityProcess: func(context.Context, int) (unityprocess.RestoreFocusFunc, error) {
				fake.calls = append(fake.calls, "focus")
				if focusErr != nil {
					return nil, focusErr
				}
				return func(ctx context.Context) error {
					fake.calls = append(fake.calls, "restore")
					*restoreCtxErr = ctx.Err()
					return nil
				}, nil
			},
		}
	}
	return restoreCtxErr
}

// Verifies an Editor that keeps the frame rate is never brought to the front.
func TestRunRecordVideoOneShot_NotThrottled_LeavesUnityBehind(t *testing.T) {
	for name, startResponse := range map[string]string{
		"KeepsFrameRate": `{"Success":true,"ThrottledInBackground":false}`,
		"FieldMissing":   recordVideoTestSuccess,
	} {
		t.Run(name, func(t *testing.T) {
			fake := newRecordVideoOneShotFake()
			fake.startResponse = startResponse
			fake.install(t)
			installRecordVideoFocusFake(t, fake, nil)

			payload := decodeRecordVideoOneShotStdout(t, runRecordVideoOneShotForTest(context.Background(), []string{"--seconds", "3"}))

			requireRecordVideoCalls(t, fake, "start", "wait", "stop")
			if payload.OneShot.FocusWindowNote != "" {
				t.Fatalf("FocusWindowNote = %q, want none", payload.OneShot.FocusWindowNote)
			}
		})
	}
}

// Verifies a throttled Editor comes to the front before the trigger runs, gives the front back after the stop, and the
// report says so.
func TestRunRecordVideoOneShot_Throttled_FocusesBeforeTheTriggerAndRestoresAfterStop(t *testing.T) {
	fake := newRecordVideoOneShotFake()
	fake.startResponse = recordVideoTestThrottledStart
	fake.install(t)
	installRecordVideoFocusFake(t, fake, nil)

	payload := decodeRecordVideoOneShotStdout(t, runRecordVideoOneShotForTest(context.Background(),
		[]string{"--trigger", "simulate-keyboard --key C"}))

	requireRecordVideoCalls(t, fake, "start", "focus", "trigger:simulate-keyboard", "mark", "wait", "stop", "restore")
	if payload.OneShot.FocusWindowNote != recordVideoFocusedNote {
		t.Fatalf("FocusWindowNote = %q, want %q", payload.OneShot.FocusWindowNote, recordVideoFocusedNote)
	}
}

// Verifies the clip is still recorded, with a note, when Unity cannot be brought to the front.
func TestRunRecordVideoOneShot_ThrottledAndFocusFails_RecordsWithANote(t *testing.T) {
	fake := newRecordVideoOneShotFake()
	fake.startResponse = recordVideoTestThrottledStart
	fake.install(t)
	installRecordVideoFocusFake(t, fake, errors.New("refused"))

	payload := decodeRecordVideoOneShotStdout(t, runRecordVideoOneShotForTest(context.Background(), []string{"--seconds", "3"}))

	requireRecordVideoCalls(t, fake, "start", "focus", "wait", "stop")
	if payload.OneShot.FocusWindowNote != recordVideoFocusFailedNote {
		t.Fatalf("FocusWindowNote = %q, want %q", payload.OneShot.FocusWindowNote, recordVideoFocusFailedNote)
	}
}

// Verifies the front is given back on every failing exit, with a context that a cancellation cannot cut short.
func TestRunRecordVideoOneShot_Throttled_RestoresOnEveryFailure(t *testing.T) {
	cases := []struct {
		name      string
		wantCalls []string
		arm       func(fake *recordVideoOneShotFake, cancel context.CancelFunc)
	}{
		{
			name:      "Cancelled",
			wantCalls: []string{"start", "focus", "trigger:simulate-keyboard", "stop", "restore"},
			arm:       func(fake *recordVideoOneShotFake, cancel context.CancelFunc) { fake.onTrigger = cancel },
		},
		{
			name:      "TriggerFails",
			wantCalls: []string{"start", "focus", "trigger:simulate-keyboard", "stop", "restore"},
			arm:       func(fake *recordVideoOneShotFake, _ context.CancelFunc) { fake.triggerStdout = `{"Success":false}` },
		},
		{
			name:      "StopFails",
			wantCalls: []string{"start", "focus", "trigger:simulate-keyboard", "mark", "wait", "stop", "restore"},
			arm: func(fake *recordVideoOneShotFake, _ context.CancelFunc) {
				sendRecordVideoRequest = func(_ context.Context, _ unityipc.Connection, args []string, _ string) (toolExecutionResult, error) {
					fake.calls = append(fake.calls, args[len(args)-1])
					return toolExecutionResult{exitCode: 1}, errRecordVideoRequestRejected
				}
			},
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			ctx, cancel := context.WithCancel(context.Background())
			defer cancel()
			fake := newRecordVideoOneShotFake()
			fake.startResponse = recordVideoTestThrottledStart
			fake.install(t)
			restoreCtxErr := installRecordVideoFocusFake(t, fake, nil)
			testCase.arm(fake, cancel)

			run := runRecordVideoOneShotForTest(ctx, []string{"--trigger", "simulate-keyboard --key C"})

			if run.code != 1 {
				t.Fatalf("exit = %d, want 1", run.code)
			}
			requireRecordVideoCalls(t, fake, testCase.wantCalls...)
			if *restoreCtxErr != nil {
				t.Fatalf("the restore ran with a cancelled context: %v", *restoreCtxErr)
			}
		})
	}
}
