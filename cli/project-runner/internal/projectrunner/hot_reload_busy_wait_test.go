package projectrunner

import (
	"context"
	"encoding/json"
	"reflect"
	"strings"
	"testing"
	"time"
)

const (
	busyWaitRunningCompile = `{"code":-32603,"message":"Unity is busy running 'compile'.","data":{"type":"server_busy",` +
		`"runningToolName":"compile","requestedToolName":"hot-reload","message":"busy",` +
		`"runningToolPhase":"WaitingForMainThread","runningToolElapsedSeconds":11}}`
	busyWaitRunningUnnamed = `{"code":-32603,"message":"Unity is busy.","data":{"type":"server_busy",` +
		`"requestedToolName":"hot-reload","message":"busy"}}`
	busyWaitRunningDynamicCode = `{"code":-32603,"message":"Unity is busy running 'execute-dynamic-code'.","data":{"type":"server_busy",` +
		`"runningToolName":"execute-dynamic-code","requestedToolName":"hot-reload","message":"busy",` +
		`"runningToolPhase":"Executing","runningToolElapsedSeconds":3}}`
	busyWaitStatusBusyCompile = `{"IsBusy":true,"RunningToolName":"compile","RunningToolElapsedSeconds":11,` +
		`"RunningToolPhase":"WaitingForMainThread","HasEditorState":true,"IsCompiling":false,"IsUpdating":false,` +
		`"SecondsSinceLastMainThreadTick":0.1}`
	busyWaitStatusBusyDynamicCode = `{"IsBusy":true,"RunningToolName":"execute-dynamic-code","RunningToolElapsedSeconds":3,` +
		`"RunningToolPhase":"Executing","HasEditorState":true,"IsCompiling":false,"IsUpdating":false,` +
		`"SecondsSinceLastMainThreadTick":0.1}`
	busyWaitApplied = `{"Success":true,"Outcome":"Applied","RetryAfterEditorReady":false,` +
		`"CompileFallback":"NotNeeded","Message":"applied","Timing":{"TotalMs":34}}`
	busyWaitFallbackRequested = `{"Success":false,"Outcome":"Failed","RetryAfterEditorReady":false,` +
		`"CompileFallback":"Requested","Message":"applied","Timing":{"TotalMs":34}}`
	busyWaitWaitingLine = "uloop: 'compile' is running in this Editor; 'hot-reload' waits for it to finish and then runs."
)

func busyWaitParams() map[string]any {
	return withFiles(map[string]any{"CompileOnSkip": "off"}, []any{"Assets/A.cs"})
}

// busyWaitT1Steps is a compile holding the Editor, the domain reload dropping the server, the
// Editor compiling and then ready, and the request sent after the wait being applied.
func busyWaitT1Steps() []scriptedIPCStep {
	return []scriptedIPCStep{
		{method: hotReloadCommandName, rpcError: busyWaitRunningCompile},
		{method: editorStatusBridgeCommandName, result: busyWaitStatusBusyCompile},
		{method: editorStatusBridgeCommandName, drop: true},
		{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusCompiling},
		{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
		{method: hotReloadCommandName, result: busyWaitApplied},
	}
}

func assertHotReloadRequestsUnchanged(t *testing.T, run editorReadyRetryRun, want int) {
	t.Helper()
	applies := run.hotReloadRequests()
	if len(applies) != want {
		t.Fatalf("hot-reload requests = %d, want %d\nstdout=%s\nstderr=%s", len(applies), want, run.stdout, run.stderr)
	}
	for index, apply := range applies[1:] {
		if !reflect.DeepEqual(apply.params, applies[0].params) {
			t.Fatalf("hot-reload request %d params = %#v, want the first's %#v", index+1, apply.params, applies[0].params)
		}
	}
}

func assertBusyWaitNote(t *testing.T, fields map[string]any, fragments ...string) {
	t.Helper()
	note, _ := fields["EditorReadyRetryNote"].(string)
	for _, fragment := range fragments {
		if !strings.Contains(note, fragment) {
			t.Fatalf("EditorReadyRetryNote = %q, want it to contain %q", note, fragment)
		}
	}
}

func editorReadyWaitMs(t *testing.T, fields map[string]any) float64 {
	t.Helper()
	timing, _ := fields["Timing"].(map[string]any)
	waited, isNumber := timing["EditorReadyWaitMs"].(float64)
	if !isNumber {
		t.Fatalf("Timing.EditorReadyWaitMs = %#v, want a number", timing["EditorReadyWaitMs"])
	}
	return waited
}

func assertFailedWithEmptyStdout(t *testing.T, run editorReadyRetryRun, stderrFragment string) {
	t.Helper()
	if run.code != 1 {
		t.Fatalf("exit code = %d, want 1\nstderr=%s", run.code, run.stderr)
	}
	if run.stdout != "" {
		t.Fatalf("stdout must be empty: %q", run.stdout)
	}
	if !strings.Contains(run.stderr, stderrFragment) {
		t.Fatalf("stderr must contain %q: %q", stderrFragment, run.stderr)
	}
}

// Verifies the reported wait ends when the request that got in is sent: the time the reload itself took is
// in neither the note nor EditorReadyWaitMs.
func TestRunHotReloadDoesNotCountItsOwnRunAsWaiting(t *testing.T) {
	useFastEditorReadyWait(t, fastEditorReadyWaitOptions())
	const ownRun = 1100 * time.Millisecond
	steps := busyWaitT1Steps()
	steps[len(steps)-1].answerDelay = ownRun

	run := runScriptedHotReload(t, context.Background(), t.TempDir(), busyWaitParams(), steps, editorReadyRetryNoCompile())

	fields := run.stdoutFields(t)
	assertBusyWaitNote(t, fields, "waited 0s")
	if waited := editorReadyWaitMs(t, fields); waited >= float64(ownRun.Milliseconds()) {
		t.Fatalf("Timing.EditorReadyWaitMs = %v, want less than the %v the reload itself took", waited, ownRun)
	}
}

// Verifies a request refused because another uloop command holds the Editor waits for the Editor
// to be ready through a domain reload, then is sent once more, unchanged, and that answer is reported.
func TestRunHotReloadWaitsForTheRunningCommandAndAppliesOnce(t *testing.T) {
	useFastEditorReadyWait(t, fastEditorReadyWaitOptions())
	run := runScriptedHotReload(t, context.Background(), t.TempDir(), busyWaitParams(), busyWaitT1Steps(),
		editorReadyRetryNoCompile())

	assertHotReloadRequestsUnchanged(t, run, 2)
	if run.code != 0 || run.compileCalls != 0 {
		t.Fatalf("exit code = %d, compile calls = %d, want 0 and 0\nstderr=%s", run.code, run.compileCalls, run.stderr)
	}
	fields := run.stdoutFields(t)
	if fields["Outcome"] != "Applied" {
		t.Fatalf("Outcome = %#v, want Applied", fields["Outcome"])
	}
	assertBusyWaitNote(t, fields, "'compile'")
	editorReadyWaitMs(t, fields)
	if timing, _ := fields["Timing"].(map[string]any); timing["TotalMs"] != float64(34) {
		t.Fatalf("Timing.TotalMs = %#v, want the answer's 34", timing["TotalMs"])
	}
	if !strings.Contains(run.stderr, busyWaitWaitingLine) {
		t.Fatalf("stderr must carry the waiting line: %q", run.stderr)
	}
}

// Verifies a cancel during the wait sends nothing more, reports the cancel, and still writes the
// wait's end entry with no second request.
func TestRunHotReloadReportsACancelWhileWaitingForTheBusyEditor(t *testing.T) {
	enableCliVibeLog(t)
	options := fastEditorReadyWaitOptions()
	options.pollInterval = 50 * time.Millisecond
	useFastEditorReadyWait(t, options)
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	steps := []scriptedIPCStep{
		{method: hotReloadCommandName, rpcError: busyWaitRunningCompile},
		{method: editorStatusBridgeCommandName, result: busyWaitStatusBusyCompile, onServed: cancel},
	}
	for range 50 {
		steps = append(steps, scriptedIPCStep{method: editorStatusBridgeCommandName, result: busyWaitStatusBusyCompile})
	}
	projectRoot := t.TempDir()
	run := runScriptedHotReload(t, ctx, projectRoot, busyWaitParams(), steps, editorReadyRetryNoCompile())

	assertHotReloadRequestsUnchanged(t, run, 1)
	assertFailedWithEmptyStdout(t, run, "INTERRUPTED")
	if !strings.Contains(run.stderr, busyWaitWaitingLine) {
		t.Fatalf("stderr must carry the waiting line: %q", run.stderr)
	}
	// Why the log and not the request count: a request sent on the cancelled ctx fails at the dial,
	// so stderr and the server's count look the same whether or not it was sent.
	logContent := readOnlyCliVibeLog(t, projectRoot)
	if sent := cliVibeEntriesForOperation(t, logContent, "cli_tool_request_sent"); len(sent) != 1 {
		t.Fatalf("cli_tool_request_sent entries = %d, want 1", len(sent))
	}
	complete := cliVibeEntryContext(t, singleCliVibeEntry(t, logContent, busyWaitCompleteOperation))
	assertCliVibeContextValues(t, complete, map[string]any{"resends": float64(0), "result": "cancelled"})
}

// Verifies an apply after the busy wait that is refused for compiling runs the settle wait too,
// and the note and EditorReadyWaitMs cover both waits instead of the last one alone.
func TestRunHotReloadKeepsBothNotesWhenTheApplyAfterTheBusyWaitIsRefusedForCompiling(t *testing.T) {
	options := fastEditorReadyWaitOptions()
	options.pollInterval = 20 * time.Millisecond
	useFastEditorReadyWait(t, options)
	run := runScriptedHotReload(t, context.Background(), t.TempDir(), busyWaitParams(),
		[]scriptedIPCStep{
			{method: hotReloadCommandName, rpcError: busyWaitRunningCompile},
			{method: editorStatusBridgeCommandName, result: busyWaitStatusBusyCompile},
			{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
			{method: hotReloadCommandName, result: editorReadyRetryFirstRefused},
			{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
			{method: hotReloadCommandName, result: editorReadyRetrySecondApplied},
		},
		editorReadyRetryNoCompile())

	applies := run.hotReloadRequests()
	if len(applies) != 3 {
		t.Fatalf("hot-reload requests = %d, want 3\nstderr=%s", len(applies), run.stderr)
	}
	if files := applies[2].params["Files"]; !reflect.DeepEqual(files, []any{"Assets/A.cs", "Assets/B.cs"}) {
		t.Fatalf("third request Files = %#v, want the selected files", files)
	}
	if run.code != 0 {
		t.Fatalf("exit code = %d, want 0\nstderr=%s", run.code, run.stderr)
	}
	fields := run.stdoutFields(t)
	note, _ := fields["EditorReadyRetryNote"].(string)
	busyAt := strings.Index(note, "'compile'")
	settleAt := strings.Index(note, "applied the same request again")
	if busyAt < 0 || settleAt < busyAt {
		t.Fatalf("EditorReadyRetryNote = %q, want the busy sentence followed by the settle sentence", note)
	}
	if waited := editorReadyWaitMs(t, fields); waited < 20 {
		t.Fatalf("Timing.EditorReadyWaitMs = %v, want both waits (at least 20)", waited)
	}
}

// Verifies an apply after the busy wait that is refused for compiling, followed by a settle wait
// that runs out, keeps both sentences in order and both waits in EditorReadyWaitMs.
func TestRunHotReloadKeepsBothNotesWhenTheEditorDoesNotSettleAfterTheBusyWait(t *testing.T) {
	enableCliVibeLog(t)
	options := fastEditorReadyWaitOptions()
	options.pollInterval = 20 * time.Millisecond
	options.budget = 400 * time.Millisecond
	useFastEditorReadyWait(t, options)
	// Why a budget of its own: the busy wait has to end on Ready, and only the settle wait may run out. With one budget
	// for both, a slow machine ran out in the busy wait already.
	busyOptions := fastBusyWaitOptions()
	busyOptions.pollInterval = options.pollInterval
	useBusyWait(t, busyOptions)
	steps := []scriptedIPCStep{{method: hotReloadCommandName, rpcError: busyWaitRunningCompile}}
	for range 4 {
		steps = append(steps, scriptedIPCStep{method: editorStatusBridgeCommandName, result: busyWaitStatusBusyCompile})
	}
	steps = append(steps,
		scriptedIPCStep{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
		scriptedIPCStep{method: hotReloadCommandName, result: editorReadyRetryFirstRefused})
	for range 50 {
		steps = append(steps, scriptedIPCStep{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusCompiling})
	}
	projectRoot := t.TempDir()
	run := runScriptedHotReload(t, context.Background(), projectRoot, busyWaitParams(), steps, editorReadyRetryNoCompile())

	assertHotReloadRequestsUnchanged(t, run, 2)
	if run.code != 1 || run.compileCalls != 0 {
		t.Fatalf("exit code = %d, compile calls = %d, want 1 and 0\nstderr=%s", run.code, run.compileCalls, run.stderr)
	}
	fields := run.stdoutFields(t)
	if fields["Outcome"] != "Failed" {
		t.Fatalf("Outcome = %#v, want Failed", fields["Outcome"])
	}
	note, _ := fields["EditorReadyRetryNote"].(string)
	busyAt := strings.Index(note, "'compile'")
	gaveUpAt := strings.Index(note, "did not")
	if busyAt < 0 || gaveUpAt < busyAt {
		t.Fatalf("EditorReadyRetryNote = %q, want the busy sentence followed by the gave-up sentence", note)
	}
	// Each wait logs the same whole milliseconds it adds to Timing, so the field is exactly their
	// sum: keeping only one wait leaves out the other, and neither is zero.
	logContent := readOnlyCliVibeLog(t, projectRoot)
	busyWaited, _ := cliVibeEntryContext(t, singleCliVibeEntry(t, logContent, busyWaitCompleteOperation))["waited_ms"].(float64)
	settleWaited, _ := cliVibeEntryContext(t, singleCliVibeEntry(t, logContent, hotReloadEditorReadyRetryCompleteOperation))["waited_ms"].(float64)
	if waited := editorReadyWaitMs(t, fields); waited != busyWaited+settleWaited {
		t.Fatalf("Timing.EditorReadyWaitMs = %v, want the busy wait %v plus the settle wait %v", waited, busyWaited, settleWaited)
	}
}

// Verifies an error other than busy is reported as before, with no wait.
func TestRunHotReloadWritesANonBusyErrorWithoutWaiting(t *testing.T) {
	enableCliVibeLog(t)
	useFastEditorReadyWait(t, fastEditorReadyWaitOptions())
	projectRoot := t.TempDir()
	run := runScriptedHotReload(t, context.Background(), projectRoot, busyWaitParams(),
		[]scriptedIPCStep{
			{method: hotReloadCommandName, rpcError: `{"code":-32603,"message":"boom","data":{"type":"internal_error","message":"boom"}}`},
		},
		editorReadyRetryNoCompile())

	if len(run.requests) != 1 {
		t.Fatalf("requests = %d, want 1", len(run.requests))
	}
	assertFailedWithEmptyStdout(t, run, "boom")
	if strings.Contains(run.stderr, "waits for it to finish") {
		t.Fatalf("stderr must not carry the waiting line: %q", run.stderr)
	}
	assertNoCliVibeEntry(t, readOnlyCliVibeLog(t, projectRoot), busyWaitStartedOperation)
}

// Verifies --status waits the same way and carries the note, without creating a Timing the
// status answer never has.
func TestRunHotReloadStatusWaitsForTheRunningCommandToo(t *testing.T) {
	useFastEditorReadyWait(t, fastEditorReadyWaitOptions())
	steps := busyWaitT1Steps()
	steps[len(steps)-1] = scriptedIPCStep{method: hotReloadCommandName, result: `{"Success":true,"Outcome":"Status","ActivePatchTotal":0}`}
	run := runScriptedHotReload(t, context.Background(), t.TempDir(), map[string]any{"Status": true}, steps,
		editorReadyRetryNoCompile())

	assertHotReloadRequestsUnchanged(t, run, 2)
	if status := run.hotReloadRequests()[1].params["Status"]; status != true {
		t.Fatalf("second request Status = %#v, want true", status)
	}
	if run.code != 0 {
		t.Fatalf("exit code = %d, want 0\nstderr=%s", run.code, run.stderr)
	}
	fields := run.stdoutFields(t)
	assertBusyWaitNote(t, fields, "'compile'")
	if timing, present := fields["Timing"]; present {
		t.Fatalf("Timing must stay absent on a status answer: %#v", timing)
	}
}

// Verifies an answer after the busy wait that is not a JSON object fails the command.
func TestRunHotReloadFailsWhenTheApplyAfterTheBusyWaitIsNotAnObject(t *testing.T) {
	useFastEditorReadyWait(t, fastEditorReadyWaitOptions())
	run := runScriptedHotReload(t, context.Background(), t.TempDir(), busyWaitParams(),
		[]scriptedIPCStep{
			{method: hotReloadCommandName, rpcError: busyWaitRunningCompile},
			{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
			{method: hotReloadCommandName, result: `null`},
		},
		editorReadyRetryNoCompile())

	assertFailedWithEmptyStdout(t, run, "must be a JSON object")
}

// Verifies a transport failure of the request sent after the busy wait is reported as such.
func TestRunHotReloadReportsATransportFailureOfTheApplyAfterTheBusyWait(t *testing.T) {
	useFastEditorReadyWait(t, fastEditorReadyWaitOptions())
	run := runScriptedHotReload(t, context.Background(), t.TempDir(), busyWaitParams(),
		[]scriptedIPCStep{
			{method: hotReloadCommandName, rpcError: busyWaitRunningCompile},
			{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
			{method: hotReloadCommandName, drop: true},
		},
		editorReadyRetryNoCompile())

	assertFailedWithEmptyStdout(t, run, "UNITY_DISCONNECTED_AFTER_DISPATCH")
}

// Verifies a request with no files is sent again as it was, and the Editor's failure after the
// wait is passed through with the note.
func TestRunHotReloadPassesTheEditorAnswerThroughAfterTheBusyWaitWhenNoFilesWereGiven(t *testing.T) {
	useFastEditorReadyWait(t, fastEditorReadyWaitOptions())
	run := runScriptedHotReload(t, context.Background(), t.TempDir(), map[string]any{},
		[]scriptedIPCStep{
			{method: hotReloadCommandName, rpcError: busyWaitRunningCompile},
			{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
			{method: hotReloadCommandName, result: `{"Success":false,"Outcome":"Failed","RetryAfterEditorReady":false,` +
				`"CompileFallback":"NotNeeded","Message":"no changed files"}`},
		},
		editorReadyRetryNoCompile())

	assertHotReloadRequestsUnchanged(t, run, 2)
	if _, present := run.hotReloadRequests()[1].params["Files"]; present {
		t.Fatalf("second request must not carry Files: %#v", run.hotReloadRequests()[1].params)
	}
	if run.code != 1 {
		t.Fatalf("exit code = %d, want 1", run.code)
	}
	fields := run.stdoutFields(t)
	if fields["Success"] != false {
		t.Fatalf("Success = %#v, want false", fields["Success"])
	}
	assertBusyWaitNote(t, fields, "'compile'")
}

// Verifies the fallback compile still runs when the answer after the busy wait asks for it, and
// the busy wait's note and wait time survive the merge.
func TestRunHotReloadRunsTheFallbackCompileAfterTheBusyWait(t *testing.T) {
	useFastEditorReadyWait(t, fastEditorReadyWaitOptions())
	run := runScriptedHotReload(t, context.Background(), t.TempDir(), busyWaitParams(),
		[]scriptedIPCStep{
			{method: hotReloadCommandName, rpcError: busyWaitRunningCompile},
			{method: editorStatusBridgeCommandName, result: editorReadyRetryStatusReady},
			{method: hotReloadCommandName, result: busyWaitFallbackRequested},
		},
		compileExecutionResult{result: json.RawMessage(`{"Success":true,"Message":"ok"}`), exitCode: 0})

	if run.compileCalls != 1 {
		t.Fatalf("compile calls = %d, want 1\nstderr=%s", run.compileCalls, run.stderr)
	}
	fields := run.stdoutFields(t)
	if fields["Outcome"] != "ReplacedByCompile" {
		t.Fatalf("Outcome = %#v, want ReplacedByCompile", fields["Outcome"])
	}
	assertBusyWaitNote(t, fields, "'compile'")
	editorReadyWaitMs(t, fields)
	if timing, _ := fields["Timing"].(map[string]any); timing["FallbackCompileMs"] == nil {
		t.Fatalf("Timing.FallbackCompileMs missing: %#v", fields["Timing"])
	}
}
