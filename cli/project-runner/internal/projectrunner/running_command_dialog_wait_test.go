package projectrunner

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// --- compile (fresh wait and attach wait) ---

func compileDialogWaitDeps(look *fakeDialogLook, answered bool) compileWaitDeps {
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		if answered {
			return compileStatusResponse{IsCompiling: true}, nil
		}
		return compileStatusResponse{}, errors.New("status query timed out")
	})
	deps.dialogWatch = look.deps()
	return deps
}

func compileDialogWaitOptions(t *testing.T) compileCompletionOptions {
	return compileCompletionOptions{
		connection:   compileWaitTestConnection(t),
		requestID:    "compile_dialog",
		timeout:      300 * time.Millisecond,
		pollInterval: time.Millisecond,
	}
}

// Verifies the compile wait stops with BLOCKED_BY_DIALOG once its polls go unanswered and a dialog is
// found, pointing the next uloop compile at the compile still running.
func TestCompileWaitStopsWhenADialogHoldsUnity(t *testing.T) {
	look := newFakeDialogLook(commandDialogPlayerStoppedDialog())

	_, completed, _, err := waitForCompileCompletionWithDeps(context.Background(), compileDialogWaitOptions(t), compileDialogWaitDeps(look, false))

	if completed {
		t.Fatal("the wait must not complete")
	}
	assertStartedBlockedByDialog(t, classifyStartedDialogError(t, err, clicore.CompileCommandName), compileDialogClosedNextAction, true)
}

// Verifies the compile attach wait stops the same way.
func TestCompileAttachWaitStopsWhenADialogHoldsUnity(t *testing.T) {
	look := newFakeDialogLook(commandDialogPlayerStoppedDialog())

	_, outcome, _, err := waitForAttachedCompileCompletion(context.Background(), compileDialogWaitOptions(t), compileDialogWaitDeps(look, false))

	if outcome != attachWaitFailed {
		t.Fatalf("outcome = %v, want attachWaitFailed", outcome)
	}
	assertStartedBlockedByDialog(t, classifyStartedDialogError(t, err, clicore.CompileCommandName), compileDialogClosedNextAction, true)
}

// Verifies the compile wait ends as before, at its timeout, when the look finds no dialog or fails,
// and never looks while its polls are answered.
func TestCompileWaitKeepsWaitingWithoutADialog(t *testing.T) {
	cases := []struct {
		name      string
		look      *fakeDialogLook
		answered  bool
		wantLooks bool
	}{
		{name: "no dialog", look: newFakeDialogLook(), wantLooks: true},
		{name: "look failed", look: &fakeDialogLook{err: errors.New("osascript failed"), step: time.Second}, wantLooks: true},
		{name: "answered polls", look: newFakeDialogLook(commandDialogPlayerStoppedDialog()), answered: true},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			_, completed, _, err := waitForCompileCompletionWithDeps(context.Background(), compileDialogWaitOptions(t),
				compileDialogWaitDeps(testCase.look, testCase.answered))

			if completed || err != nil {
				t.Fatalf("completed = %v, err = %v, want the timeout", completed, err)
			}
			if looked := testCase.look.calls > 0; looked != testCase.wantLooks {
				t.Fatalf("looked %d times, want looks = %v", testCase.look.calls, testCase.wantLooks)
			}
		})
	}
}

// Verifies a fresh compile stopped by a dialog keeps its request, so the next uloop compile reattaches
// to the compile still running as the guidance says, and that other failures keep nothing.
func TestCompileStoppedByADialogKeepsTheRequestForTheNextCompile(t *testing.T) {
	projectRoot := t.TempDir()
	persistCompilePendingRecordWhenBlockedByDialog(projectRoot, "compile_other", errors.New("other failure"), io.Discard)
	if _, found := readCompilePendingRecord(projectRoot); found {
		t.Fatal("another failure must not keep the request")
	}

	blocked := startedCommandBlockedByDialog(clicore.CompileCommandName, []statusDialog{commandDialogPlayerStoppedDialog()}, true, true)
	persistCompilePendingRecordWhenBlockedByDialog(projectRoot, "compile_dialog", blocked, io.Discard)

	record, found := readCompilePendingRecord(projectRoot)
	if !found || record.RequestID != "compile_dialog" {
		t.Fatalf("record = %#v, found = %v, want the stopped compile's request", record, found)
	}
}

// --- control-play-mode ---

// Verifies the play mode wait stops with BLOCKED_BY_DIALOG and points at --action Status.
func TestControlPlayModeWaitStopsWhenADialogHoldsUnity(t *testing.T) {
	connection := unansweredIPCConnection(t)
	exitWatch := clicore.NewUnityExitWatch(connection.ProjectRoot, connection.Endpoint.Address, runningUnityProcessLookup, time.Now)

	_, completed, err := waitForControlPlayModeState(context.Background(), connection, "Play", 5*time.Second, exitWatch,
		newFakeDialogLook(commandDialogPlayerStoppedDialog()).deps())

	if completed {
		t.Fatal("the wait must not complete")
	}
	assertStartedBlockedByDialog(t, classifyStartedDialogError(t, err, controlPlayModeCommandName), controlPlayModeDialogClosedNextAction, true)
}

// --- run-tests ---

// Verifies the run-tests result wait stops with BLOCKED_BY_DIALOG and does not offer a rerun, which
// would start a second suite.
func TestRunTestsWaitStopsWhenADialogHoldsUnity(t *testing.T) {
	unanswered := func(context.Context, unityipc.Connection, string) (runTestsStatusResponse, error) {
		return runTestsStatusResponse{}, errors.New("status query timed out")
	}

	_, completed, err := waitForRunTestsResult(context.Background(), compileWaitTestConnection(t), "run_tests_dialog",
		5*time.Second, time.Millisecond, unanswered, newFakeDialogLook(commandDialogPlayerStoppedDialog()).deps())

	if completed {
		t.Fatal("the wait must not complete")
	}
	assertStartedBlockedByDialog(t, classifyStartedDialogError(t, err, clicore.RunTestsCommandName), startedCommandDialogClosedNextAction, false)
}

// --- pause point ---

// Verifies the pause-point wait stops with BLOCKED_BY_DIALOG named after the command that waited.
func TestPausePointWaitStopsWhenADialogHoldsUnity(t *testing.T) {
	useUnityProcessLookup(t, runningUnityProcessLookup)
	options := waitForPausePointOptions{
		id:          "pause_point_dialog",
		timeout:     5 * time.Second,
		dialogWatch: newFakeDialogLook(commandDialogPlayerStoppedDialog()).deps(),
	}

	_, _, _, _, err := waitForPausePointStatus(context.Background(), unansweredIPCConnection(t), options, pausePointWaitSideEffects{baselineDecided: true})

	assertStartedBlockedByDialog(t, classifyStartedDialogError(t, err, clicore.PausePointAwaitCommandName),
		`After the dialog is closed, run uloop pause-point-status --id pause_point_dialog to see whether the marker was hit; `+
			`if it is still waiting, run uloop await-pause-point --id pause_point_dialog again without --trigger.`, false)
	if cliError := clierrors.ClassifyError(err, clierrors.ErrorContext{}); cliError.Details[pausePointDialogIDDetailKey] != "pause_point_dialog" {
		t.Fatalf("Details = %#v, want the marker id", cliError.Details)
	}
	if cliError := clierrors.ClassifyError(err, clierrors.ErrorContext{}); !strings.Contains(cliError.Message, "uloop "+clicore.PausePointAwaitCommandName+" stopped waiting") {
		t.Fatalf("Message = %q, want it to name %s", cliError.Message, clicore.PausePointAwaitCommandName)
	}
}

// Verifies the pause-point --trigger command's send looks for a dialog at the pause-point interval,
// because a pause point holds the main thread on purpose while it runs, and that a trigger run without
// a pause point (record-video's) keeps the ordinary interval.
func TestPausePointTriggerLooksAtThePausePointInterval(t *testing.T) {
	var interval time.Duration
	original := dispatchPausePointTriggerCommand
	dispatchPausePointTriggerCommand = func(ctx context.Context, _ unityipc.Connection, _ string, _ []string, _ string, _ io.Writer, _ io.Writer) int {
		interval = heartbeatDialogInterval(ctx)
		return 0
	}
	t.Cleanup(func() { dispatchPausePointTriggerCommand = original })
	connection := unansweredIPCConnection(t)

	startPausePointTrigger(context.Background(), connection, "", "get-logs", nil).join()
	if interval != pausePointDialogWatchInterval {
		t.Fatalf("pause-point trigger interval = %v, want %v", interval, pausePointDialogWatchInterval)
	}

	runPausePointTriggerSync(context.Background(), connection, "", "get-logs", nil, "get-logs")
	if interval != dialogWatchInterval {
		t.Fatalf("trigger interval without a pause point = %v, want %v", interval, dialogWatchInterval)
	}
}

// --- hot-reload ---

// Verifies hot-reload's settle wait also stops on an Editor older than Unity 6000.7, which reports no
// dialogs: the reported main-thread stall leads to a look at Unity's windows.
func TestRunHotReloadStopsTheSettleWaitWhenAnOlderEditorStalls(t *testing.T) {
	look := newFakeDialogLook(commandDialogPlayerStoppedDialog())
	options := fastEditorReadyWaitOptions()
	options.dialogWatch = look.deps()
	useFastEditorReadyWait(t, options)
	stalledWithoutDialogs := `{"IsBusy":false,"HasEditorState":true,"IsCompiling":false,"IsUpdating":false,` +
		`"SecondsSinceLastMainThreadTick":12}`

	run := runScriptedHotReload(t, context.Background(), t.TempDir(), map[string]any{},
		[]scriptedIPCStep{
			{method: hotReloadCommandName, result: editorReadyRetryFirstRefused},
			{method: editorStatusBridgeCommandName, result: stalledWithoutDialogs},
		},
		editorReadyRetryNoCompile())

	assertSettleWaitStoppedOnDialog(t, run)
	_ = assertBlockedByDialogError(t, run.stderr, []statusDialog{commandDialogPlayerStoppedDialog()})
	if look.calls != 1 {
		t.Fatalf("looked %d times, want 1", look.calls)
	}
}

// --- the response wait (heartbeats) ---

type heartbeatScript struct {
	stallSeconds float64
	beats        int
	// toolCodeStarted makes the heartbeats say the request's tool code has started; without it they
	// carry no such field, as from a Unity package that does not report it.
	toolCodeStarted bool
	// finish answers the request after the heartbeats; otherwise the server waits for the client to
	// hang up.
	finish bool
	// together sends the heartbeats and the answer in one write, so the answer is already read when
	// the watch acts on the last heartbeat.
	together bool
	// failure makes the answer a JSON-RPC error.
	failure bool
	// hangUp closes the connection after the frames instead of waiting for the client to hang up.
	hangUp bool
}

// serveHeartbeats accepts one request, accepts it, and sends heartbeats reporting stallSeconds.
// Why newLoopbackIpcListener: the client dials only named pipes on Windows, so a TCP listener
// there is never reached and the send retries until the test's deadline.
func serveHeartbeats(t *testing.T, script heartbeatScript) unityipc.Connection {
	t.Helper()
	listener := newLoopbackIpcListener(t)
	go func() {
		conn, acceptErr := listener.Accept()
		if acceptErr != nil {
			return
		}
		defer func() { _ = conn.Close() }()
		if _, readErr := readScriptedIPCRequest(conn); readErr != nil {
			return
		}
		frames := []string{`{"jsonrpc":"2.0","result":{"accepted":true},"uloop":{"phase":"accepted","heartbeatIntervalSeconds":1},"id":1}`}
		started := ""
		if script.toolCodeStarted {
			started = `,"toolCodeStarted":true`
		}
		for range script.beats {
			frames = append(frames, fmt.Sprintf(
				`{"jsonrpc":"2.0","id":1,"result":{"alive":true},"uloop":{"phase":"heartbeat","mainThreadStallSeconds":%g%s}}`, script.stallSeconds, started))
		}
		if script.finish {
			frames = append(frames, `{"jsonrpc":"2.0","result":{"Success":true},"id":1}`)
		}
		if script.failure {
			frames = append(frames, `{"jsonrpc":"2.0","error":{"code":-32000,"message":"tool failed"},"id":1}`)
		}
		var together bytes.Buffer
		if script.together {
			for _, frame := range frames[1:] {
				_ = unityipc.Write(&together, []byte(frame))
			}
			frames = frames[:1]
		}
		for _, frame := range frames {
			if writeErr := unityipc.Write(conn, []byte(frame)); writeErr != nil {
				return
			}
		}
		if together.Len() > 0 {
			if _, writeErr := conn.Write(together.Bytes()); writeErr != nil {
				return
			}
		}
		if script.hangUp {
			return
		}
		_, _ = io.Copy(io.Discard, conn)
	}()
	return unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: t.TempDir(),
	}
}

func heartbeatDialogRetryDeps(look *fakeDialogLook) connectionRetryDeps {
	deps := defaultConnectionRetryDeps()
	deps.findRunningUnityProcess = runningUnityProcessLookup
	deps.focusUnityProcess = func(context.Context, int) (clicore.RestoreFocusFunc, error) {
		return nil, errors.New("focus is not part of this test")
	}
	deps.dialogWatch = look.deps()
	return deps
}

func sendWithHeartbeats(t *testing.T, ctx context.Context, method string, script heartbeatScript, look *fakeDialogLook) (unityipc.UnitySendOutcome, error) {
	t.Helper()
	ctx, cancel := context.WithTimeout(ctx, 10*time.Second)
	defer cancel()
	return sendWithTransientConnectionRetryWithDeps(ctx, serveHeartbeats(t, script), method, map[string]any{}, nil, 0, heartbeatDialogRetryDeps(look))
}

// Verifies a wait that ends without Unity's answer while a look still runs waits for that look, so a
// dialog it finds is reported instead of the lost connection it caused.
func TestSendReportsTheDialogALookInProgressFindsWhenTheWaitEndsWithoutAnAnswer(t *testing.T) {
	look := newFakeDialogLook(commandDialogPlayerStoppedDialog())
	deps := heartbeatDialogRetryDeps(look)
	findDialog := deps.dialogWatch.probeEditorStatus
	deps.dialogWatch.probeEditorStatus = func(ctx context.Context, connection unityipc.Connection) (statusReport, error) {
		time.Sleep(300 * time.Millisecond)
		return findDialog(ctx, connection)
	}
	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()
	connection := serveHeartbeats(t, heartbeatScript{stallSeconds: 2, beats: 1, toolCodeStarted: true, hangUp: true})

	_, err := sendWithTransientConnectionRetryWithDeps(ctx, connection, "get-logs", map[string]any{}, nil, 0, deps)

	cliError := classifyStartedDialogError(t, err, "get-logs")
	wantMessage := blockedByDialogMessage([]statusDialog{commandDialogPlayerStoppedDialog()}) + " " + heartbeatStoppedSentence("get-logs")
	if cliError.Message != wantMessage {
		t.Fatalf("Message = %q, want %q", cliError.Message, wantMessage)
	}
}

// Verifies the answer that arrives while a look runs comes back at once, without waiting for the look,
// and that the look is stopped before the send returns, so a look never outlives its wait.
func TestSendReturnsTheAnswerWithoutWaitingForALookInProgress(t *testing.T) {
	look := newFakeDialogLook(commandDialogPlayerStoppedDialog())
	deps := heartbeatDialogRetryDeps(look)
	lookEnded := false
	deps.dialogWatch.probeEditorStatus = func(ctx context.Context, _ unityipc.Connection) (statusReport, error) {
		<-ctx.Done()
		lookEnded = true
		return statusReport{}, ctx.Err()
	}
	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()
	connection := serveHeartbeats(t, heartbeatScript{stallSeconds: 2, beats: 1, toolCodeStarted: true, finish: true})

	startedAt := time.Now()
	_, err := sendWithTransientConnectionRetryWithDeps(ctx, connection, "get-logs", map[string]any{}, nil, 0, deps)
	if err != nil {
		t.Fatalf("err = %v, want the answer", err)
	}
	if elapsed := time.Since(startedAt); elapsed > 3*time.Second {
		t.Fatalf("the answer came back after %v, want at once", elapsed)
	}
	if !lookEnded {
		t.Fatal("the look was still running when the send returned")
	}
}

// Verifies a request whose heartbeats report a stall past Unity's 30-second answer stops with the
// dialog, says the command had started without promising its result, and is not read as a lost
// connection by the waits that recover from one.
func TestSendStopsWaitingForTheResponseWhenADialogHoldsUnity(t *testing.T) {
	look := newFakeDialogLook(commandDialogPlayerStoppedDialog())

	outcome, err := sendWithHeartbeats(t, context.Background(), "get-logs", heartbeatScript{stallSeconds: 36, beats: 50}, look)

	cliError := classifyStartedDialogError(t, err, "get-logs")
	wantMessage := blockedByDialogMessage([]statusDialog{commandDialogPlayerStoppedDialog()}) + " " + heartbeatStoppedSentence("get-logs")
	unresponsive := clierrors.ClassifyError(&unityipc.EditorUnresponsiveError{}, clierrors.ErrorContext{Command: "get-logs"})
	if cliError.Message != wantMessage || cliError.SafeToRetry != unresponsive.SafeToRetry {
		t.Fatalf("Message = %q, SafeToRetry = %v, want %q, %v", cliError.Message, cliError.SafeToRetry, wantMessage, unresponsive.SafeToRetry)
	}
	if last := cliError.NextActions[len(cliError.NextActions)-1]; last != startedCommandDialogClosedNextAction {
		t.Fatalf("last NextAction = %q", last)
	}
	if !outcome.RequestAccepted {
		t.Fatal("the request was accepted before the stall")
	}
	if shouldWaitForCompileStatus(err, outcome) || shouldWaitForExecuteDynamicCodeDisconnect(err, outcome) ||
		shouldWaitForControlPlayModeDisconnect(err, outcome) {
		t.Fatalf("the dialog error must not start a disconnect wait: %v", err)
	}
	var buffer bytes.Buffer
	clierrors.WriteToolFailure(&buffer, err, outcome, clierrors.ErrorContext{Command: "get-logs"})
	var envelope struct {
		Error clierrors.CLIError `json:"error"`
	}
	if decodeErr := json.Unmarshal(buffer.Bytes(), &envelope); decodeErr != nil || envelope.Error.ErrorCode != clierrors.ErrorCodeBlockedByDialog {
		t.Fatalf("tool failure output = %s, want BLOCKED_BY_DIALOG", buffer.String())
	}
}

// Verifies a request whose heartbeats say its tool code has started stops with the dialog once the stall
// reaches two seconds, long before Unity's 30-second answer, with the same started-command answer.
func TestSendStopsEarlyWhenADialogHoldsAStartedCommand(t *testing.T) {
	look := newFakeDialogLook(commandDialogPlayerStoppedDialog())

	_, err := sendWithHeartbeats(t, context.Background(), clicore.ExecuteDynamicCodeCommandName,
		heartbeatScript{stallSeconds: 2, beats: 50, toolCodeStarted: true}, look)

	cliError := classifyStartedDialogError(t, err, clicore.ExecuteDynamicCodeCommandName)
	wantMessage := blockedByDialogMessage([]statusDialog{commandDialogPlayerStoppedDialog()}) + " " +
		heartbeatStoppedSentence(clicore.ExecuteDynamicCodeCommandName)
	if cliError.Message != wantMessage {
		t.Fatalf("Message = %q, want %q", cliError.Message, wantMessage)
	}
	if look.calls != 1 {
		t.Fatalf("looked %d times, want 1", look.calls)
	}
}

// Verifies the response wait keeps going without a look below the threshold, without a dialog (as an
// execute-dynamic-code snippet that holds the main thread itself does), and for internal bridge
// requests, which Unity never answers at 30 seconds. A request whose tool code has not started is not
// looked for before 35 seconds even with a dialog open: Unity answers it as not run at 30 seconds, and
// the early report covers it before that.
func TestSendKeepsWaitingForTheResponseWithoutADialog(t *testing.T) {
	cases := []struct {
		name      string
		method    string
		stall     float64
		started   bool
		look      *fakeDialogLook
		wantLooks bool
	}{
		{name: "stall within Unity's 30-second answer", method: "get-logs", stall: 34, look: newFakeDialogLook(commandDialogPlayerStoppedDialog())},
		{name: "not-started request past five seconds", method: "get-logs", stall: 6, look: newFakeDialogLook(commandDialogPlayerStoppedDialog())},
		{name: "started command below two seconds", method: "get-logs", stall: 1.9, started: true, look: newFakeDialogLook(commandDialogPlayerStoppedDialog())},
		{name: "started command without a dialog", method: clicore.ExecuteDynamicCodeCommandName, stall: 6, started: true, look: newFakeDialogLook(), wantLooks: true},
		{name: "execute-dynamic-code holding the main thread", method: clicore.ExecuteDynamicCodeCommandName, stall: 120, look: newFakeDialogLook(), wantLooks: true},
		{name: "internal bridge request", method: "get-compile-status", stall: 120, look: newFakeDialogLook(commandDialogPlayerStoppedDialog())},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			outcome, err := sendWithHeartbeats(t, context.Background(), testCase.method,
				heartbeatScript{stallSeconds: testCase.stall, beats: 5, finish: true, toolCodeStarted: testCase.started}, testCase.look)

			if err != nil || !strings.Contains(string(outcome.Result), "Success") {
				t.Fatalf("err = %v, result = %s, want the answer", err, outcome.Result)
			}
			if looked := testCase.look.calls > 0; looked != testCase.wantLooks {
				t.Fatalf("looked %d times, want looks = %v", testCase.look.calls, testCase.wantLooks)
			}
		})
	}
}

// Verifies the heartbeat wait looks at most once per the dialog-check interval of its context, the
// ordinary interval or the pause-point trigger's, over a run of heartbeats that each report a long
// stall. Each heartbeat waits for the look it started, so which heartbeats look does not depend on when
// the look's goroutine runs.
func TestHeartbeatWaitLooksAtMostOncePerTheIntervalOfItsContext(t *testing.T) {
	cases := []struct {
		name      string
		ctx       context.Context
		wantLooks int
	}{
		// 20 heartbeats on a clock that moves a second per reading span 20 seconds.
		{name: "ordinary", ctx: context.Background(), wantLooks: 2},
		{name: "pause-point trigger", ctx: withHeartbeatDialogInterval(context.Background(), pausePointDialogWatchInterval), wantLooks: 1},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			look := newFakeDialogLook()
			watch := newHeartbeatDialogWatch(testCase.ctx, unreachableConnection("<PROJECT_ROOT>"), "get-logs", look.deps())
			defer watch.release()

			for range 20 {
				watch.observeHeartbeat(unityipc.Heartbeat{MainThreadStallSeconds: 36})
				watch.looks.Wait()
			}

			if look.calls != testCase.wantLooks {
				t.Fatalf("looked %d times, want %d", look.calls, testCase.wantLooks)
			}
		})
	}
}

// Verifies a send that ends after the five-minute stall is explained by a dialog with the neutral
// sentence, which a request the response wait does not watch reaches.
func TestSendExplainsTheFiveMinuteStallByADialog(t *testing.T) {
	look := newFakeDialogLook(commandDialogPlayerStoppedDialog())

	_, err := sendWithHeartbeats(t, context.Background(), "get-compile-status", heartbeatScript{stallSeconds: 301, beats: 1}, look)

	cliError := clierrors.ClassifyError(err, clierrors.ErrorContext{Command: "get-compile-status"})
	if cliError.ErrorCode != clierrors.ErrorCodeBlockedByDialog || !strings.HasSuffix(cliError.Message, "uloop get-compile-status stopped waiting.") {
		t.Fatalf("ErrorCode = %q, Message = %q, want BLOCKED_BY_DIALOG with the neutral sentence", cliError.ErrorCode, cliError.Message)
	}
}

// unansweredIPCConnection is a server that hangs up on every request without an answer, the way a
// poll looks while Unity's main thread is held.
func unansweredIPCConnection(t *testing.T) unityipc.Connection {
	t.Helper()
	listener := newLoopbackIpcListener(t)
	go func() {
		for {
			conn, acceptErr := listener.Accept()
			if acceptErr != nil {
				return
			}
			_ = conn.Close()
		}
	}()
	return unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: t.TempDir(),
	}
}

// --- wiring and per-wait negatives ---

// Verifies every wait's default dependencies look for a dialog: a nil probe turns a watch off without
// any error, so a dropped default would silently remove the feature.
func TestDefaultWaitDependenciesLookForDialogs(t *testing.T) {
	pausePointOptions, err := parseWaitForPausePointOptions([]string{"--id", "jump"})
	if err != nil {
		t.Fatalf("parse: %v", err)
	}
	defaults := map[string]dialogWatchDeps{
		"response wait":       defaultConnectionRetryDeps().dialogWatch,
		"compile":             defaultCompileWaitDeps().dialogWatch,
		"run-tests":           defaultRunTestsWaitDeps().dialogWatch,
		"hot-reload":          hotReloadEditorReadyWaitDefaults.dialogWatch,
		"await-pause-point":   pausePointOptions.dialogWatch,
		"default dialog look": defaultDialogWatchDeps(),
	}
	for name, deps := range defaults {
		if deps.probeEditorStatus == nil || deps.now == nil {
			t.Errorf("%s: the dialog watch is off", name)
		}
	}
}

// Verifies the waits that poll after the command started end as before when the look finds no dialog
// or fails: none of them reports BLOCKED_BY_DIALOG.
func TestStartedCommandWaitsKeepTheirOwnEndWithoutADialog(t *testing.T) {
	looks := map[string]func() *fakeDialogLook{
		"no dialog":   func() *fakeDialogLook { return newFakeDialogLook() },
		"look failed": func() *fakeDialogLook { return &fakeDialogLook{err: errors.New("osascript failed"), step: time.Second} },
	}
	waits := map[string]func(t *testing.T, look *fakeDialogLook) error{
		"compile attach": func(t *testing.T, look *fakeDialogLook) error {
			_, outcome, _, err := waitForAttachedCompileCompletion(context.Background(), compileDialogWaitOptions(t), compileDialogWaitDeps(look, false))
			if outcome != attachWaitTimedOut {
				t.Errorf("outcome = %v, want attachWaitTimedOut", outcome)
			}
			return err
		},
		"control-play-mode": func(t *testing.T, look *fakeDialogLook) error {
			connection := unansweredIPCConnection(t)
			exitWatch := clicore.NewUnityExitWatch(connection.ProjectRoot, connection.Endpoint.Address, runningUnityProcessLookup, time.Now)
			_, _, err := waitForControlPlayModeState(context.Background(), connection, "Play", 300*time.Millisecond, exitWatch, look.deps())
			return err
		},
		"run-tests": func(t *testing.T, look *fakeDialogLook) error {
			unanswered := func(context.Context, unityipc.Connection, string) (runTestsStatusResponse, error) {
				return runTestsStatusResponse{}, errors.New("status query timed out")
			}
			_, completed, err := waitForRunTestsResult(context.Background(), compileWaitTestConnection(t), "run_tests_dialog",
				300*time.Millisecond, time.Millisecond, unanswered, look.deps())
			if completed || err != nil {
				t.Errorf("completed = %v, err = %v, want the timeout", completed, err)
			}
			return err
		},
		"pause point": func(t *testing.T, look *fakeDialogLook) error {
			useUnityProcessLookup(t, runningUnityProcessLookup)
			options := waitForPausePointOptions{id: "pause_point_dialog", timeout: 300 * time.Millisecond, dialogWatch: look.deps()}
			// The timeout's own final status query goes unanswered too, so the wait ends with that.
			_, _, _, _, err := waitForPausePointStatus(context.Background(), unansweredIPCConnection(t), options, pausePointWaitSideEffects{baselineDecided: true})
			return err
		},
	}
	for waitName, wait := range waits {
		for lookName, newLook := range looks {
			t.Run(waitName+"/"+lookName, func(t *testing.T) {
				look := newLook()
				err := wait(t, look)
				var blocked blockedByDialogError
				if errors.As(err, &blocked) {
					t.Fatalf("err = %v, want the wait's own end", err)
				}
				if look.calls == 0 {
					t.Fatal("the wait never looked for a dialog")
				}
			})
		}
	}
}

// Verifies uloop compile keeps its request for the next uloop compile whichever wait a dialog stopped,
// the response wait or the status wait, so the reattach its guidance promises can happen.
func TestRunCompileStoppedByADialogKeepsItsRequest(t *testing.T) {
	dialogs := []statusDialog{commandDialogPlayerStoppedDialog()}
	cases := map[string]error{
		// The response wait ends the send itself with the dialog.
		"response wait": (&heartbeatDialogWatch{method: clicore.CompileCommandName, dialogs: dialogs, deps: dialogWatchDeps{canPressDialogs: true}}).blockedError(),
		// The send loses the connection to the domain reload, and the status wait finds the dialog.
		"status wait": errors.New("read: EOF"),
	}
	for name, sendErr := range cases {
		t.Run(name, func(t *testing.T) {
			deps := compileDialogWaitDeps(newFakeDialogLook(dialogs...), false)
			deps.freshWaitPollInterval = time.Millisecond
			deps.sendCompile = func(context.Context, unityipc.Connection, string, map[string]any, unityipc.ProgressFunc, time.Duration) (unityipc.UnitySendOutcome, error) {
				return unityipc.UnitySendOutcome{RequestDispatched: true, RequestAccepted: true}, sendErr
			}
			connection := compileWaitTestConnection(t)
			var stdout, stderr bytes.Buffer

			code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, map[string]any{}, &stdout, &stderr, deps)

			if code != 1 || !strings.Contains(stderr.String(), clierrors.ErrorCodeBlockedByDialog) {
				t.Fatalf("code = %d, stderr = %s, want BLOCKED_BY_DIALOG", code, stderr.String())
			}
			if _, found := readCompilePendingRecord(connection.ProjectRoot); !found {
				t.Fatal("the stopped compile's request must be kept for the next uloop compile")
			}
		})
	}
}

// Verifies a command whose answer arrives while the watch finds a dialog returns its answer: it
// finished, so reporting the dialog instead would lose its result.
func TestSendReturnsTheAnswerThatArrivedWhileTheWatchLooked(t *testing.T) {
	look := newFakeDialogLook(commandDialogPlayerStoppedDialog())

	outcome, err := sendWithHeartbeats(t, context.Background(), "get-logs",
		heartbeatScript{stallSeconds: 36, beats: 1, finish: true, together: true}, look)

	if err != nil || !strings.Contains(string(outcome.Result), "Success") {
		t.Fatalf("err = %v, result = %s, want the answer", err, outcome.Result)
	}
	if look.calls != 1 {
		t.Fatalf("looked %d times, want 1", look.calls)
	}
}

// Verifies a command whose error answer arrives while the watch finds a dialog reports that error,
// which says how the command ended, rather than the dialog.
func TestSendReturnsTheErrorAnswerThatArrivedWhileTheWatchLooked(t *testing.T) {
	look := newFakeDialogLook(commandDialogPlayerStoppedDialog())

	_, err := sendWithHeartbeats(t, context.Background(), "get-logs",
		heartbeatScript{stallSeconds: 36, beats: 1, failure: true, together: true}, look)

	var rpcErr *unityipc.RPCError
	if !errors.As(err, &rpcErr) || rpcErr.Message != "tool failed" {
		t.Fatalf("err = %#v, want Unity's error answer", err)
	}
	if look.calls != 1 {
		t.Fatalf("looked %d times, want 1", look.calls)
	}
}

// Verifies the pause-point step names a plain marker id directly, and refers to Details for any id a
// shell could read as syntax, so a pasted step cannot run a command in any shell.
func TestPausePointDialogStepNamesOnlyAPlainMarkerID(t *testing.T) {
	if step := pausePointDialogClosedNextAction("Assets/Scripts/Foo.cs:42"); !strings.Contains(step, "--id Assets/Scripts/Foo.cs:42 ") {
		t.Fatalf("step = %q, want the plain id", step)
	}
	for _, id := range []string{"a$(touch x)", "a`id`", "x'; Write-Output injected; #", "x\u2019; #", "with space", ""} {
		step := pausePointDialogClosedNextAction(id)
		if id != "" && strings.Contains(step, id) {
			t.Errorf("step = %q, must not contain the id %q", step, id)
		}
		if !strings.Contains(step, "--id <Details.PausePointId> ") {
			t.Errorf("step = %q, want the Details reference", step)
		}
	}
}
