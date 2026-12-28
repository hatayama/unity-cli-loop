package projectrunner

import (
	"bytes"
	"context"
	"errors"
	"fmt"
	"net"
	"strings"
	"testing"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	busyWaitCommand = "get-logs"
	busyWaitAnswer  = `{"Success":true,"TotalCount":7}`
	// A paused Play Mode under a running command.
	busyWaitStatusPausedHolder = `{"IsBusy":true,"RunningToolName":"run-tests","RunningToolElapsedSeconds":3,` +
		`"RunningToolPhase":"Executing","HasEditorState":true,"IsPlaying":true,"IsPaused":true,"IsCompiling":false,` +
		`"IsUpdating":false,"SecondsSinceLastMainThreadTick":0.1}`
	// Changed scripts whose compile Unity holds until Play Mode ends.
	busyWaitStatusHeldCompile = `{"IsBusy":false,"HasEditorState":true,"IsPlaying":true,"IsPaused":false,"IsCompiling":true,` +
		`"IsCompileHeldUntilPlayModeEnds":true,"IsUpdating":false,"SecondsSinceLastMainThreadTick":0.1}`
)

// useBusyWait gives every command of the test the given wait, and restores the defaults afterwards.
func useBusyWait(t *testing.T, options busyWaitOptions) {
	t.Helper()
	original := busyWaitDefaults
	busyWaitDefaults = options
	t.Cleanup(func() { busyWaitDefaults = original })
}

func fastBusyWaitOptions() busyWaitOptions {
	return busyWaitOptions{
		pollInterval:   time.Millisecond,
		budget:         5 * time.Second,
		probeTimeout:   time.Second,
		resendInterval: time.Hour,
		stuckLimit:     5 * time.Second,
	}
}

// refusedBy is the busy answer of a request for busyWaitCommand while runningTool holds the Editor.
func refusedBy(runningTool string, requestedTool string) string {
	return fmt.Sprintf(`{"code":-32603,"message":"Unity is busy running '%s'.","data":{"type":"server_busy",`+
		`"runningToolName":"%s","requestedToolName":"%s","message":"busy","runningToolPhase":"Executing",`+
		`"runningToolElapsedSeconds":3}}`, runningTool, runningTool, requestedTool)
}

// acceptCommandRequest returns the connection of the next request that is a command, and answers the
// status polls of the busy wait before it with a ready Editor.
func acceptCommandRequest(listener net.Listener) (net.Conn, error) {
	for {
		conn, err := listener.Accept()
		if err != nil {
			return nil, err
		}
		request, err := readScriptedIPCRequest(conn)
		if err != nil {
			_ = conn.Close()
			return nil, err
		}
		if request.method != editorStatusBridgeCommandName {
			return conn, nil
		}
		_ = unityipc.Write(conn, []byte(`{"jsonrpc":"2.0","result":`+editorReadyRetryStatusReady+`,"id":1}`))
		_ = conn.Close()
	}
}

type busyWaitRun struct {
	stdout      string
	stderr      string
	code        int
	sends       int
	projectRoot string
}

// runScriptedBusyWait runs `uloop get-logs` as a whole command against the scripted Editor.
func runScriptedBusyWait(t *testing.T, ctx context.Context, steps []scriptedIPCStep) busyWaitRun {
	t.Helper()
	useRunningUnityProcess(t)
	listener := newLoopbackIpcListener(t)
	requests := make(chan scriptedIPCRequest, len(steps)+1)
	serverErr := make(chan error, len(steps)+1)
	go serveScriptedIPCResponses(listener, steps, requests, serverErr)
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: t.TempDir(),
	}
	var stdout, stderr bytes.Buffer
	code := runTool(withBusyWaitNotice(ctx, &stderr), connection, busyWaitCommand, map[string]any{}, &stdout, &stderr)
	// Why a short grace: the script reports a request after its last step asynchronously.
	time.Sleep(20 * time.Millisecond)
	assertServerDidNotFail(t, serverErr)
	run := busyWaitRun{stdout: stdout.String(), stderr: stderr.String(), code: code, projectRoot: connection.ProjectRoot}
	for len(requests) > 0 {
		if request := <-requests; request.method == busyWaitCommand {
			run.sends++
		}
	}
	return run
}

func (run busyWaitRun) assertAnswered(t *testing.T, wantSends int) {
	t.Helper()
	if run.code != 0 || strings.TrimSpace(run.stdout) != busyWaitAnswer || run.sends != wantSends {
		t.Fatalf("code = %d, stdout = %q, sends = %d, want 0, the command's own answer, and %d sends\nstderr=%s",
			run.code, run.stdout, run.sends, wantSends, run.stderr)
	}
}

func (run busyWaitRun) assertFailed(t *testing.T, errorCode string, wantSends int) {
	t.Helper()
	if run.code != 1 || run.stdout != "" || run.sends != wantSends || !strings.Contains(run.stderr, errorCode) {
		t.Fatalf("code = %d, stdout = %q, sends = %d, want 1, no stdout, %d sends, and %s\nstderr=%s",
			run.code, run.stdout, run.sends, wantSends, errorCode, run.stderr)
	}
}

// Verifies a command refused because another one runs waits until that one finished, through the domain
// reload it causes, then runs once and answers on stdout as if it had been sent then. stderr carries one
// line that names both commands and how to stop the running one.
func TestCommandWaitsForTheRunningOneAndThenAnswers(t *testing.T) {
	useBusyWait(t, fastBusyWaitOptions())
	run := runScriptedBusyWait(t, context.Background(), []scriptedIPCStep{
		{method: busyWaitCommand, rpcError: refusedBy("run-tests", busyWaitCommand)},
		{method: editorStatusBridgeCommandName, result: busyWaitStatusBusyCompile},
		{method: editorStatusBridgeCommandName, drop: true},
		{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusCompiling},
		{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
		{method: busyWaitCommand, result: busyWaitAnswer},
	})

	run.assertAnswered(t, 2)
	want := "uloop: 'run-tests' is running in this Editor; 'get-logs' waits for it to finish and then runs. To stop it, run `uloop cancel`"
	if !strings.HasPrefix(run.stderr, want) || strings.Count(run.stderr, "\n") != 1 {
		t.Fatalf("stderr = %q, want exactly one line that starts with %q", run.stderr, want)
	}
}

// Verifies a command whose turn another waiting command took goes on waiting instead of giving up.
func TestCommandKeepsWaitingWhenAnotherOneGetsInFirst(t *testing.T) {
	useBusyWait(t, fastBusyWaitOptions())
	run := runScriptedBusyWait(t, context.Background(), []scriptedIPCStep{
		{method: busyWaitCommand, rpcError: refusedBy("compile", busyWaitCommand)},
		{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
		{method: busyWaitCommand, rpcError: refusedBy("screenshot", busyWaitCommand)},
		{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
		{method: busyWaitCommand, result: busyWaitAnswer},
	})

	run.assertAnswered(t, 3)
}

// Verifies a request that Unity started is never sent again: a failure or a dropped connection after the
// wait is the answer, and so is a busy answer that a tool passes on from another tool it called.
func TestCommandIsNeverSentAgainOnceUnityStartedIt(t *testing.T) {
	useBusyWait(t, fastBusyWaitOptions())
	refused := scriptedIPCStep{method: busyWaitCommand, rpcError: refusedBy("compile", busyWaitCommand)}
	ready := scriptedIPCStep{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady}
	cases := map[string]struct {
		steps     []scriptedIPCStep
		errorCode string
		sends     int
	}{
		"fails after the wait": {
			steps:     []scriptedIPCStep{refused, ready, {method: busyWaitCommand, rpcError: `{"code":-32603,"message":"boom","data":{"type":"internal_error","message":"boom"}}`}},
			errorCode: "boom", sends: 2,
		},
		"dropped after the wait": {
			steps:     []scriptedIPCStep{refused, ready, {method: busyWaitCommand, drop: true}},
			errorCode: "UNITY_DISCONNECTED_AFTER_DISPATCH", sends: 2,
		},
		"another tool was refused": {
			steps:     []scriptedIPCStep{{method: busyWaitCommand, rpcError: refusedBy("compile", "screenshot")}},
			errorCode: "UNITY_SERVER_BUSY", sends: 1,
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			run := runScriptedBusyWait(t, context.Background(), testCase.steps)

			run.assertFailed(t, testCase.errorCode, testCase.sends)
		})
	}
}

// Verifies the end of the wait limit answers with the busy error, which names the command that still runs
// and says how long this one waited.
func TestCommandReportsBusyOnceTheWaitLimitIsReached(t *testing.T) {
	options := fastBusyWaitOptions()
	options.budget = 0
	useBusyWait(t, options)
	run := runScriptedBusyWait(t, context.Background(), []scriptedIPCStep{
		{method: busyWaitCommand, rpcError: refusedBy("compile", busyWaitCommand)},
		{method: editorStatusBridgeCommandName, result: busyWaitStatusBusyCompile},
		{method: busyWaitCommand, rpcError: refusedBy("run-tests", busyWaitCommand)},
	})

	run.assertFailed(t, "UNITY_SERVER_BUSY", 2)
	if !strings.Contains(run.stderr, "busy running 'run-tests'") || !strings.Contains(run.stderr, "already waited 0s") {
		t.Fatalf("stderr = %q, want the command that still runs and the time waited", run.stderr)
	}
}

// Verifies the wait gives up after stuckLimit when only another command can end the Editor's state, and
// that the budget alone would have gone on.
func TestCommandStopsWaitingWhenTheEditorIsStuck(t *testing.T) {
	cases := map[string]struct {
		refusal string
		status  string
	}{
		"paused Play Mode under the running command": {refusal: refusedBy("run-tests", busyWaitCommand), status: busyWaitStatusPausedHolder},
		"compile held until Play Mode ends":          {refusal: refusedBy(editorCompileOperationName, busyWaitCommand), status: busyWaitStatusHeldCompile},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			options := fastBusyWaitOptions()
			options.budget = time.Hour
			options.stuckLimit = 0
			useBusyWait(t, options)

			run := runScriptedBusyWait(t, context.Background(), []scriptedIPCStep{
				{method: busyWaitCommand, rpcError: testCase.refusal},
				{method: editorStatusBridgeCommandName, result: testCase.status},
				{method: busyWaitCommand, rpcError: testCase.refusal},
			})

			run.assertFailed(t, "UNITY_SERVER_BUSY", 2)
		})
	}
}

// Verifies a compile held until Play Mode ends does not keep a waiting command out once the slot is free.
func TestCommandRunsWhileACompileIsHeldUntilPlayModeEnds(t *testing.T) {
	useBusyWait(t, fastBusyWaitOptions())
	run := runScriptedBusyWait(t, context.Background(), []scriptedIPCStep{
		{method: busyWaitCommand, rpcError: refusedBy("screenshot", busyWaitCommand)},
		{method: editorStatusBridgeCommandName, result: busyWaitStatusHeldCompile},
		{method: busyWaitCommand, result: busyWaitAnswer},
	})

	run.assertAnswered(t, 2)
}

// Verifies the request is sent again while execute-dynamic-code holds the Editor, but only once the
// resend interval has passed, since the Editor takes a cancelled snippet's slot back only on a request.
func TestCommandSendsAgainAtTheResendIntervalWhileASnippetHoldsTheEditor(t *testing.T) {
	refused := scriptedIPCStep{method: busyWaitCommand, rpcError: refusedBy("execute-dynamic-code", busyWaitCommand)}
	held := scriptedIPCStep{method: editorStatusBridgeCommandName, result: busyWaitStatusBusyDynamicCode}
	answered := scriptedIPCStep{method: busyWaitCommand, result: busyWaitAnswer}
	cases := map[string]struct {
		resendInterval time.Duration
		steps          []scriptedIPCStep
		sends          int
	}{
		"interval passed":     {resendInterval: 0, steps: []scriptedIPCStep{refused, held, refused, held, answered}, sends: 3},
		"interval not passed": {resendInterval: time.Hour, steps: []scriptedIPCStep{refused, held, held, {method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady}, answered}, sends: 2},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			options := fastBusyWaitOptions()
			options.resendInterval = testCase.resendInterval
			useBusyWait(t, options)

			runScriptedBusyWait(t, context.Background(), testCase.steps).assertAnswered(t, testCase.sends)
		})
	}
}

// Verifies an interrupt during the wait ends the command as interrupted, says that it never ran, and
// nothing is sent afterwards.
func TestInterruptEndsAWaitingCommandWithoutSendingIt(t *testing.T) {
	useBusyWait(t, fastBusyWaitOptions())
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	steps := []scriptedIPCStep{
		{method: busyWaitCommand, rpcError: refusedBy("compile", busyWaitCommand)},
		{method: editorStatusBridgeCommandName, result: busyWaitStatusBusyCompile, onServed: cancel},
	}
	for range 20 {
		steps = append(steps, scriptedIPCStep{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady})
	}

	run := runScriptedBusyWait(t, ctx, steps)

	run.assertFailed(t, "INTERRUPTED", 1)
	if !strings.Contains(run.stderr, "It did not run.") || strings.Contains(run.stderr, "may still be working") {
		t.Fatalf("stderr = %q, want an interrupt that says the command never ran", run.stderr)
	}
}

// Verifies a modal dialog ends the wait with BLOCKED_BY_DIALOG, without sending the request again.
func TestDialogEndsTheWaitOfACommand(t *testing.T) {
	useBusyWait(t, fastBusyWaitOptions())
	run := runScriptedBusyWait(t, context.Background(), []scriptedIPCStep{
		{method: busyWaitCommand, rpcError: refusedBy("compile", busyWaitCommand)},
		{method: editorStatusBridgeCommandName, result: hotReloadDialogStatusBusyWithMessageBox},
	})

	run.assertFailed(t, clierrors.ErrorCodeBlockedByDialog, 1)
}

// Verifies the wait ends soon after the Editor exits, and says that the command never ran.
func TestEditorExitEndsTheWaitOfACommand(t *testing.T) {
	listener := newLoopbackIpcListener(t)
	go serveScriptedIPCResponses(listener, []scriptedIPCStep{
		{method: busyWaitCommand, rpcError: refusedBy("compile", busyWaitCommand), onServed: func() { _ = listener.Close() }},
	}, make(chan scriptedIPCRequest, 1), make(chan error, 1))
	deps := defaultConnectionRetryDeps()
	deps.busyWait = fastBusyWaitOptions()
	deps.busyWait.budget = time.Minute
	deps.findRunningUnityProcess = noUnityProcessLookup
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: t.TempDir(),
	}

	_, err := sendWithTransientConnectionRetryWithDeps(
		context.Background(), connection, busyWaitCommand, map[string]any{}, nil, 0, deps)

	var notRunning clierrors.UnityNotRunningError
	if !errors.As(err, &notRunning) || notRunning.ExitedDuringCommand {
		t.Fatalf("err = %#v, want UnityNotRunningError for a command that never ran", err)
	}
}

// Verifies the log carries one start and one end entry of a wait, under the ID of the command's request.
func TestBusyWaitWritesItsVibeLogEntries(t *testing.T) {
	enableCliVibeLog(t)
	useBusyWait(t, fastBusyWaitOptions())
	run := runScriptedBusyWait(t, context.Background(), []scriptedIPCStep{
		{method: busyWaitCommand, rpcError: refusedBy("compile", busyWaitCommand)},
		{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
		{method: busyWaitCommand, result: busyWaitAnswer},
	})
	run.assertAnswered(t, 2)

	logContent := readOnlyCliVibeLog(t, run.projectRoot)
	sent := singleCliVibeEntry(t, logContent, "cli_tool_request_sent")
	started := singleCliVibeEntry(t, logContent, busyWaitStartedOperation)
	complete := singleCliVibeEntry(t, logContent, busyWaitCompleteOperation)
	assertSharedCliVibeCorrelationID(t, sent, started)
	assertSharedCliVibeCorrelationID(t, sent, complete)
	assertCliVibeContextValues(t, cliVibeEntryContext(t, started), map[string]any{
		"command": busyWaitCommand, "running_tool_name": "compile", "running_tool_phase": "Executing",
		"running_tool_elapsed_seconds": float64(3),
	})
	assertCliVibeContextValues(t, cliVibeEntryContext(t, complete), map[string]any{
		"command": busyWaitCommand, "resends": float64(1), "result": "answered",
	})
}

// Verifies the waiting line offers `uloop cancel` where it can stop the running command, and says so where
// it cannot.
func TestBusyWaitNoticeSaysHowToStopTheRunningCommand(t *testing.T) {
	cases := map[string]string{
		"execute-dynamic-code":         "To stop it, run `uloop cancel`.",
		"compile":                      "only when it was started with --no-wait-for-domain-reload",
		"run-tests":                    "not possible for a PlayMode run",
		editorCompileOperationName:     "ends by itself",
		editorAssetUpdateOperationName: "ends by itself",
	}
	for runningTool, want := range cases {
		var stderr bytes.Buffer

		announceBusyWait(withBusyWaitNotice(context.Background(), &stderr), busyWaitCommand, runningTool, false, nil)

		if !strings.Contains(stderr.String(), want) {
			t.Errorf("notice for %q = %q, want it to contain %q", runningTool, stderr.String(), want)
		}
	}
}

// Verifies the waiting line of a compile that Unity holds until Play Mode ends says so and names the command
// that ends Play Mode, while an import beside such a compile still ends by itself.
func TestBusyWaitNoticeSaysHowToStartAHeldCompile(t *testing.T) {
	cases := map[string]struct {
		holder  string
		want    string
		without string
	}{
		"held compile":            {holder: editorCompileOperationName, want: "`uloop control-play-mode --action Stop`", without: "ends by itself"},
		"import beside a compile": {holder: editorAssetUpdateOperationName, want: "ends by itself", without: "control-play-mode"},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			useBusyWait(t, fastBusyWaitOptions())
			refusal := strings.Replace(refusedBy(testCase.holder, busyWaitCommand),
				`"message":"busy",`, `"message":"busy","isCompileHeldUntilPlayModeEnds":true,`, 1)

			run := runScriptedBusyWait(t, context.Background(), []scriptedIPCStep{
				{method: busyWaitCommand, rpcError: refusal},
				{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
				{method: busyWaitCommand, result: busyWaitAnswer},
			})

			run.assertAnswered(t, 2)
			if !strings.Contains(run.stderr, testCase.want) || strings.Contains(run.stderr, testCase.without) {
				t.Fatalf("stderr = %q, want %q and not %q", run.stderr, testCase.want, testCase.without)
			}
		})
	}
}

// Verifies a trigger that still waits when the pause-point wait settles is reported as never run, and that
// it is not sent once the Editor is free.
func TestTriggerStillWaitingIsCalledOffWhenThePausePointWaitSettles(t *testing.T) {
	signal := &busyWaitSignal{}
	signal.waitFor("compile")

	result := (&pausePointTriggerHandle{
		command: "simulate-keyboard", done: make(chan *pausePointTriggerResult), busyWait: signal,
	}).join()

	if result.Completed || !strings.Contains(result.Explanation, "'compile'") || !strings.Contains(result.Explanation, "never run") {
		t.Fatalf("result = %+v, want a trigger that never ran because of 'compile'", result)
	}
	if signal.claimSend() {
		t.Fatal("a trigger that was called off must not be sent")
	}
}
