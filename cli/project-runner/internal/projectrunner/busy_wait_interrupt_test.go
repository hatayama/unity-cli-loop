package projectrunner

import (
	"bytes"
	"context"
	"encoding/json"
	"io"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/tooldocs"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// interruptedDuringTheWait is the error of a request sent under ctx whose wait an interrupt ended.
func interruptedDuringTheWait(ctx context.Context) clierrors.CLIError {
	interrupted, cancel := context.WithCancel(ctx)
	cancel()
	return clierrors.ClassifyError(endedBeforeItRan(interrupted), clierrors.ErrorContext{})
}

func assertReportsEarlierWork(t *testing.T, cliError clierrors.CLIError, message string, nextAction string) {
	t.Helper()
	if cliError.ErrorCode != "INTERRUPTED" || cliError.SafeToRetry {
		t.Fatalf("error = %+v, want INTERRUPTED that is not safe to retry", cliError)
	}
	if !strings.Contains(cliError.Message, message) || strings.Contains(cliError.Message, "It did not run.") {
		t.Fatalf("Message = %q, want what ran before (%q)", cliError.Message, message)
	}
	if len(cliError.NextActions) != 1 || !strings.Contains(cliError.NextActions[0], nextAction) {
		t.Fatalf("NextActions = %q, want %q", cliError.NextActions, nextAction)
	}
}

// Verifies run-tests interrupted while its test request waits says that the compile ran and no test did.
func TestInterruptedTestRequestSaysThatTheCompileRan(t *testing.T) {
	useBusyWait(t, fastBusyWaitOptions())
	useRunningUnityProcess(t)
	original := runTestsImplicitCompile
	t.Cleanup(func() { runTestsImplicitCompile = original })
	runTestsImplicitCompile = func(context.Context, unityipc.Connection, io.Writer) compileExecutionResult {
		return compileExecutionResult{result: json.RawMessage(`{"Success":true}`)}
	}
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	listener := newLoopbackIpcListener(t)
	go serveScriptedIPCResponses(listener, []scriptedIPCStep{
		// The check before the compile.
		{method: clicore.RunTestsCommandName, result: `{"Success":true,"Status":"ReadyToRun"}`},
		{method: clicore.RunTestsCommandName, rpcError: refusedBy("screenshot", clicore.RunTestsCommandName)},
		{method: editorStatusBridgeCommandName, result: busyWaitStatusBusyCompile, onServed: cancel},
	}, make(chan scriptedIPCRequest, 3), make(chan error, 3))
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: writeFakeUnityProject(t),
	}
	var stdout, stderr bytes.Buffer

	code := runTestsWithImplicitCompile(ctx, connection, []string{"--test-mode", "EditMode"}, connection.ProjectRoot, &stdout, &stderr)

	if code != 1 || stdout.Len() != 0 {
		t.Fatalf("code = %d, stdout = %q, want 1 and nothing on stdout", code, stdout.String())
	}
	assertReportsEarlierWork(t, hotReloadErrorEnvelope(t, stderr.String()).Error, "compile before the tests ran; no test ran", "--skip-compile")
}

// Verifies a one-shot recording interrupted while its stop waits says that the recording goes on and how to
// stop it.
func TestInterruptedRecordingStopSaysThatTheRecordingGoesOn(t *testing.T) {
	newRecordVideoOneShotFake().install(t)
	sendOneShotRequest = interruptedOneShotRequest

	run := runRecordVideoOneShotForTest(context.Background(), []string{"--seconds", "3"})

	assertReportsEarlierWork(t, hotReloadErrorEnvelope(t, run.stderr).Error, "goes on in Unity", "uloop record-video --action stop")
}

// Verifies a one-shot measurement interrupted while its stop waits says that the measurement goes on and how to
// end it.
func TestInterruptedMeasurementStopSaysThatTheMeasurementGoesOn(t *testing.T) {
	newProfileFake(t)
	sendOneShotRequest = interruptedOneShotRequest

	run := runProfileForTest(context.Background())

	assertReportsEarlierWork(t, hotReloadErrorEnvelope(t, run.stderr).Error, "goes on in Unity", "uloop profile --action stop")
}

func interruptedOneShotRequest(ctx context.Context, _ unityipc.Connection, _ oneShotRequest) (toolExecutionResult, error) {
	interrupted, cancel := context.WithCancel(ctx)
	cancel()
	return toolExecutionResult{exitCode: 1}, endedBeforeItRan(interrupted)
}

// Verifies a one-shot recording whose stop waited until the limit says that the recording goes on, and is
// not offered for a retry, which would record again.
func TestRecordingStopThatWaitedInVainSaysThatTheRecordingGoesOn(t *testing.T) {
	options := fastBusyWaitOptions()
	options.budget = 0
	useBusyWait(t, options)
	useRunningUnityProcess(t)
	useInstantRecordVideoWait(t)
	editor := &triggerTestEditor{busyAfter: "record-video start"}
	connection := editor.serve(t)
	var stdout, stderr bytes.Buffer

	code := runRecordVideoCommand(
		context.Background(), connection, []string{"--seconds", "1"}, connection.ProjectRoot, &stdout, &stderr)

	cliError := hotReloadErrorEnvelope(t, stderr.String()).Error
	if code != 1 || cliError.ErrorCode != "UNITY_SERVER_BUSY" || cliError.SafeToRetry || cliError.Retryable {
		t.Fatalf("code = %d, error = %+v, want UNITY_SERVER_BUSY that is not safe to retry", code, cliError)
	}
	if !strings.Contains(cliError.Message, "goes on in Unity") || len(cliError.NextActions) != 1 ||
		!strings.Contains(cliError.NextActions[0], "uloop record-video --action stop") {
		t.Fatalf("error = %+v, want the recording that goes on and the step that stops it", cliError)
	}
}

// Verifies the other commands that send a request after work of their own name that work when an interrupt
// ends the wait of that request.
func TestInterruptedLaterRequestNamesTheWorkBeforeIt(t *testing.T) {
	t.Run("screenshot after its trigger", func(t *testing.T) {
		newRecordVideoOneShotFake().install(t)
		original := sendScreenshotCapture
		t.Cleanup(func() { sendScreenshotCapture = original })
		var cliError clierrors.CLIError
		sendScreenshotCapture = func(ctx context.Context, _ unityipc.Connection, _ map[string]any, _ io.Writer) toolExecutionResult {
			cliError = interruptedDuringTheWait(ctx)
			return toolExecutionResult{exitCode: 1}
		}
		projectRoot := writeFakeUnityProject(t)

		runScreenshotCommand(context.Background(), unityipc.Connection{ProjectRoot: projectRoot},
			[]string{"--" + tooldocs.ScreenshotTriggerFlagName, "get-logs"}, projectRoot, io.Discard, io.Discard)

		assertReportsEarlierWork(t, cliError, "trigger had already run", "without --trigger")
	})
	t.Run("compile after a hot reload", func(t *testing.T) {
		original := hotReloadFallbackCompile
		t.Cleanup(func() { hotReloadFallbackCompile = original })
		var cliError clierrors.CLIError
		hotReloadFallbackCompile = func(ctx context.Context, _ unityipc.Connection, _ io.Writer) compileExecutionResult {
			cliError = interruptedDuringTheWait(ctx)
			return compileExecutionResult{exitCode: 1}
		}
		listener := newLoopbackIpcListener(t)
		go serveScriptedIPCResponses(listener, []scriptedIPCStep{{method: hotReloadCommandName, result: busyWaitFallbackRequested}},
			make(chan scriptedIPCRequest, 1), make(chan error, 1))
		connection := unityipc.Connection{
			Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
			ProjectRoot: t.TempDir(),
		}

		runHotReloadWithCompileFallback(context.Background(), connection, busyWaitParams(), io.Discard, io.Discard)

		assertReportsEarlierWork(t, cliError, "hot reload before it ran", "`uloop compile`")
	})
	t.Run("recompile after the switch to Debug", func(t *testing.T) {
		useRunningUnityProcess(t)
		deps := defaultCompileWaitDeps()
		deps.sendCompile = func(
			ctx context.Context, _ unityipc.Connection, _ string, _ map[string]any, _ unityipc.ProgressFunc, _ time.Duration,
		) (unityipc.UnitySendOutcome, error) {
			interrupted, cancel := context.WithCancel(ctx)
			cancel()
			return unityipc.UnitySendOutcome{}, endedBeforeItRan(interrupted)
		}
		var stderr bytes.Buffer

		runDebugSwitchRecompileWithDeps(context.Background(), unityipc.Connection{ProjectRoot: t.TempDir()},
			map[string]any{}, io.Discard, &stderr, deps)

		assertReportsEarlierWork(t, hotReloadErrorEnvelope(t, stderr.String()).Error, "set to Debug", "`uloop compile`")
	})
	t.Run("pause point after the switch to Debug", func(t *testing.T) {
		originalSwitch, originalRecompile := sendSetCodeOptimizationDebug, runDebugSwitchRecompile
		t.Cleanup(func() { sendSetCodeOptimizationDebug, runDebugSwitchRecompile = originalSwitch, originalRecompile })
		sendSetCodeOptimizationDebug = func(context.Context, unityipc.Connection) error { return nil }
		runDebugSwitchRecompile = func(context.Context, unityipc.Connection, map[string]any, io.Writer, io.Writer) int { return 0 }
		var cliError clierrors.CLIError
		refused := `{"Success":false,"ErrorCode":"` + pausePointReleaseCodeOptimizationErrorCode + `"}`

		completeEnableWithReleaseRecovery(context.Background(), unityipc.Connection{ProjectRoot: t.TempDir()}, io.Discard, io.Discard,
			func(ctx context.Context, writer io.Writer) int {
				cliError = interruptedDuringTheWait(ctx)
				_, _ = io.WriteString(writer, refused)
				return 1
			})

		assertReportsEarlierWork(t, cliError, "pause point was not armed", "`uloop enable-pause-point`")
	})
}
