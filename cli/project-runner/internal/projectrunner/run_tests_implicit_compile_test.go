package projectrunner

import (
	"bufio"
	"bytes"
	"context"
	"encoding/json"
	"io"
	"net"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/clitest"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// Verifies the CLI-only flag is removed before generic schema parsing while unrelated flags remain.
func TestExtractRunTestsSkipCompileFlagRemovesOnlyItsFlag(t *testing.T) {
	remaining, skipCompile := extractRunTestsSkipCompileFlag([]string{"--skip-compile", "--test-mode", "EditMode"})
	if !skipCompile {
		t.Fatal("expected --skip-compile to be extracted")
	}
	if len(remaining) != 2 || remaining[0] != "--test-mode" || remaining[1] != "EditMode" {
		t.Fatalf("remaining arguments mismatch: %#v", remaining)
	}
}

// Verifies run-tests compiles first, resolves the live catalog after that compile, and adds its
// native-only CompileNote to the one final test response.
func TestRunTestsWithImplicitCompileRunsCompileThenUsesLiveCatalog(t *testing.T) {
	projectRoot := t.TempDir()
	writeRunTestsCompileToolCache(t, projectRoot)
	listener := newLoopbackIpcListener(t)
	requests := make(chan map[string]any, 1)
	serverErr := make(chan error, 1)
	go serveSingleIPCResponse(listener, clicore.RunTestsCommandName, requests, serverErr, `{"Success":true,"Status":"Passed","Message":"Test execution completed with status: Passed"}`)

	original := runTestsImplicitCompile
	compileCalls := 0
	runTestsImplicitCompile = func(context.Context, unityipc.Connection, io.Writer) compileExecutionResult {
		compileCalls++
		writeRunTestsCompileToolCacheWithTestMode(t, projectRoot)
		return compileExecutionResult{result: json.RawMessage(`{"Success":true}`), exitCode: 0}
	}
	t.Cleanup(func() {
		runTestsImplicitCompile = original
	})

	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: projectRoot,
	}
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runTestsWithImplicitCompile(context.Background(), connection, []string{"--test-mode", "EditMode"}, projectRoot, &stdout, &stderr)
	if code != 0 {
		t.Fatalf("run-tests failed: code=%d stdout=%s stderr=%s", code, stdout.String(), stderr.String())
	}
	if compileCalls != 1 {
		t.Fatalf("compile call count mismatch: %d", compileCalls)
	}
	request := readIPCRequest(t, requests)
	if request["TestMode"] != "EditMode" {
		t.Fatalf("live TestMode parameter mismatch: %#v", request)
	}
	assertSingleRunTestsJSON(t, stdout.Bytes(), true)
	assertServerDidNotFail(t, serverErr)
}

// Verifies a literal null Unity response is classified instead of panicking during CompileNote injection.
func TestRunTestsWithImplicitCompileClassifiesNullTestResponse(t *testing.T) {
	projectRoot := t.TempDir()
	writeRunTestsCompileToolCache(t, projectRoot)
	listener := newLoopbackIpcListener(t)
	requests := make(chan map[string]any, 1)
	serverErr := make(chan error, 1)
	go serveRunTestsAfterPassingCheck(listener, requests, serverErr, "null")

	original := runTestsImplicitCompile
	runTestsImplicitCompile = func(context.Context, unityipc.Connection, io.Writer) compileExecutionResult {
		return compileExecutionResult{result: json.RawMessage(`{"Success":true}`), exitCode: 0}
	}
	t.Cleanup(func() {
		runTestsImplicitCompile = original
	})

	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: projectRoot,
	}
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runTestsWithImplicitCompile(context.Background(), connection, nil, projectRoot, &stdout, &stderr)
	if code != 1 {
		t.Fatalf("null response exit code mismatch: %d stdout=%s stderr=%s", code, stdout.String(), stderr.String())
	}
	if stdout.Len() != 0 {
		t.Fatalf("null response must not write stdout: %s", stdout.String())
	}

	var envelope clierrors.CLIErrorEnvelope
	if err := json.Unmarshal(stderr.Bytes(), &envelope); err != nil {
		t.Fatalf("null response stderr must be a classified error: %v\n%s", err, stderr.String())
	}
	if envelope.Error.ErrorCode != clierrors.ErrorCodeInternalError {
		t.Fatalf("null response error code mismatch: %#v", envelope.Error)
	}
	if envelope.Error.Message != "the response of Unity must be a JSON object" {
		t.Fatalf("null response error message mismatch: %#v", envelope.Error)
	}
	readIPCRequest(t, requests)
	assertServerDidNotFail(t, serverErr)
}

// Verifies CompileNote remains present when the compile succeeds but the test response reports failures.
func TestRunTestsWithImplicitCompileAddsCompileNoteToFailedTestResponse(t *testing.T) {
	projectRoot := t.TempDir()
	writeRunTestsCompileToolCache(t, projectRoot)
	listener := newLoopbackIpcListener(t)
	requests := make(chan map[string]any, 1)
	serverErr := make(chan error, 1)
	go serveRunTestsAfterPassingCheck(listener, requests, serverErr, `{"Success":false,"Status":"Failed","Message":"Test execution completed with status: Failed"}`)

	original := runTestsImplicitCompile
	runTestsImplicitCompile = func(context.Context, unityipc.Connection, io.Writer) compileExecutionResult {
		return compileExecutionResult{result: json.RawMessage(`{"Success":true}`), exitCode: 0}
	}
	t.Cleanup(func() {
		runTestsImplicitCompile = original
	})

	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: projectRoot,
	}
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runTestsWithImplicitCompile(context.Background(), connection, nil, projectRoot, &stdout, &stderr)
	if code != 1 {
		t.Fatalf("failed test response exit code mismatch: %d stdout=%s stderr=%s", code, stdout.String(), stderr.String())
	}
	readIPCRequest(t, requests)
	assertSingleRunTestsJSON(t, stdout.Bytes(), true)
	assertServerDidNotFail(t, serverErr)
}

// Verifies --skip-compile bypasses the compile seam and omits CompileNote from the test response.
func TestRunTestsWithImplicitCompileSkipCompileOmitsCompileNote(t *testing.T) {
	projectRoot := t.TempDir()
	writeRunTestsCompileToolCache(t, projectRoot)
	listener := newLoopbackIpcListener(t)
	requests := make(chan map[string]any, 1)
	serverErr := make(chan error, 1)
	go serveSingleIPCResponse(listener, clicore.RunTestsCommandName, requests, serverErr, `{"Success":true,"Status":"Passed","Message":"Test execution completed with status: Passed"}`)

	original := runTestsImplicitCompile
	compileCalls := 0
	runTestsImplicitCompile = func(context.Context, unityipc.Connection, io.Writer) compileExecutionResult {
		compileCalls++
		return compileExecutionResult{}
	}
	t.Cleanup(func() {
		runTestsImplicitCompile = original
	})

	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: projectRoot,
	}
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runTestsWithImplicitCompile(context.Background(), connection, []string{"--skip-compile"}, projectRoot, &stdout, &stderr)
	if code != 0 {
		t.Fatalf("run-tests failed: code=%d stdout=%s stderr=%s", code, stdout.String(), stderr.String())
	}
	if compileCalls != 0 {
		t.Fatalf("--skip-compile must not invoke compile: %d", compileCalls)
	}
	readIPCRequest(t, requests)
	assertSingleRunTestsJSON(t, stdout.Bytes(), false)
	assertServerDidNotFail(t, serverErr)
}

// Verifies a failed implicit compile is the only output and prevents the test IPC request.
func TestRunTestsWithImplicitCompileFailsFastWithCompileResponse(t *testing.T) {
	projectRoot := t.TempDir()
	listener := newLoopbackIpcListener(t)
	requests := make(chan map[string]any, 1)
	serverErr := make(chan error, 1)
	go serveRunTestsAfterPassingCheck(listener, requests, serverErr, `{"Success":true,"Status":"Passed"}`)
	compileResponse := json.RawMessage(`{"Success":false,"ErrorCount":1,"WarningCount":0}`)
	compileResult := compileExecutionResult{result: compileResponse, exitCode: 1}
	var compileStdout bytes.Buffer
	if code := writeCompileExecutionResult(&compileStdout, compileResult); code != 1 {
		t.Fatalf("compile presenter exit code mismatch: %d", code)
	}
	original := runTestsImplicitCompile
	runTestsImplicitCompile = func(context.Context, unityipc.Connection, io.Writer) compileExecutionResult {
		return compileResult
	}
	t.Cleanup(func() {
		runTestsImplicitCompile = original
	})

	var stdout bytes.Buffer
	var stderr bytes.Buffer
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: projectRoot,
	}

	code := runTestsWithImplicitCompile(context.Background(), connection, nil, projectRoot, &stdout, &stderr)
	if code != 1 {
		t.Fatalf("compile failure exit code mismatch: %d", code)
	}
	if stdout.String() != compileStdout.String() {
		t.Fatalf("run-tests compile failure must match compile output:\ncompile: %s\nrun-tests: %s", compileStdout.String(), stdout.String())
	}
	if bytes.Contains(stdout.Bytes(), []byte("CompileNote")) {
		t.Fatalf("compile failure must not include CompileNote: %s", stdout.String())
	}
	assertNoIPCRequest(t, requests)
	assertServerDidNotFail(t, serverErr)
}

// Verifies CompileNote starts with the fixed sentence and then repeats the compile Warning.
func TestRunTestsWithImplicitCompileAppendsCompileWarningToCompileNote(t *testing.T) {
	projectRoot := t.TempDir()
	writeRunTestsCompileToolCache(t, projectRoot)
	listener := newLoopbackIpcListener(t)
	requests := make(chan map[string]any, 1)
	serverErr := make(chan error, 1)
	go serveRunTestsAfterPassingCheck(listener, requests, serverErr, `{"Success":true,"Status":"Passed","Message":"Test execution completed with status: Passed"}`)

	original := runTestsImplicitCompile
	runTestsImplicitCompile = func(context.Context, unityipc.Connection, io.Writer) compileExecutionResult {
		return compileExecutionResult{
			result:   json.RawMessage(`{"Success":true,"Warning":"2 active hot-reload change(s) were live when this compile was requested."}`),
			exitCode: 0,
		}
	}
	t.Cleanup(func() {
		runTestsImplicitCompile = original
	})

	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: projectRoot,
	}
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runTestsWithImplicitCompile(context.Background(), connection, nil, projectRoot, &stdout, &stderr)
	if code != 0 {
		t.Fatalf("run-tests failed: code=%d stdout=%s stderr=%s", code, stdout.String(), stderr.String())
	}
	readIPCRequest(t, requests)
	note := decodeRunTestsCompileNote(t, stdout.Bytes())
	if !bytes.HasPrefix([]byte(note), []byte(runTestsCompileNote)) {
		t.Fatalf("CompileNote must start with the fixed sentence: %q", note)
	}
	if !bytes.Contains([]byte(note), []byte(" 2 active hot-reload change(s)")) {
		t.Fatalf("CompileNote must append the compile Warning: %q", note)
	}
	assertServerDidNotFail(t, serverErr)
}

// Verifies CompileNote stays the fixed sentence when compile Warning is missing, null, or not a string.
func TestRunTestsWithImplicitCompileWithoutWarningKeepsPlainCompileNote(t *testing.T) {
	compileResults := []json.RawMessage{
		json.RawMessage(`{"Success":true}`),
		json.RawMessage(`{"Success":true,"Warning":null}`),
		json.RawMessage(`{"Success":true,"Warning":7}`),
		json.RawMessage(`{"Success":true,"Warning":{"x":1}}`),
	}
	for _, compileJSON := range compileResults {
		func(compileJSON json.RawMessage) {
			projectRoot := t.TempDir()
			writeRunTestsCompileToolCache(t, projectRoot)
			listener := newLoopbackIpcListener(t)
			requests := make(chan map[string]any, 1)
			serverErr := make(chan error, 1)
			go serveRunTestsAfterPassingCheck(listener, requests, serverErr, `{"Success":true,"Status":"Passed","Message":"Test execution completed with status: Passed"}`)

			original := runTestsImplicitCompile
			runTestsImplicitCompile = func(context.Context, unityipc.Connection, io.Writer) compileExecutionResult {
				return compileExecutionResult{result: compileJSON, exitCode: 0}
			}
			t.Cleanup(func() {
				runTestsImplicitCompile = original
			})

			connection := unityipc.Connection{
				Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
				ProjectRoot: projectRoot,
			}
			var stdout bytes.Buffer
			var stderr bytes.Buffer

			code := runTestsWithImplicitCompile(context.Background(), connection, nil, projectRoot, &stdout, &stderr)
			if code != 0 {
				t.Fatalf("run-tests failed: code=%d stdout=%s stderr=%s compile=%s", code, stdout.String(), stderr.String(), compileJSON)
			}
			readIPCRequest(t, requests)
			assertSingleRunTestsJSON(t, stdout.Bytes(), true)
			assertServerDidNotFail(t, serverErr)
		}(compileJSON)
	}
}

// Verifies a request Unity refuses, or has nothing to rerun for, ends with Unity's answer before the compile, which would drop
// the Play session, pause points, and hot-reload changes.
func TestRunTestsWithImplicitCompileStopsBeforeTheCompileWhenTheCheckAnswers(t *testing.T) {
	cases := []struct {
		name     string
		answer   string
		wantCode int
	}{
		{name: "refused", answer: `{"Success":false,"Status":"ExecutionFailed","Message":"refused"}`, wantCode: 1},
		{name: "nothing to rerun", answer: `{"Success":true,"Status":"NothingToRerun","Message":"nothing"}`, wantCode: 0},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			listener := newLoopbackIpcListener(t)
			requests := make(chan map[string]any, 1)
			serverErr := make(chan error, 1)
			go serveSingleIPCResponse(listener, clicore.RunTestsCommandName, requests, serverErr, testCase.answer)
			compileCalls := countRunTestsImplicitCompiles(t)

			code, stdout, stderr := runTestsWithImplicitCompileForTest(t, listener, []string{"--test-mode", "PlayMode"})

			if code != testCase.wantCode || *compileCalls != 0 {
				t.Fatalf("code=%d compiles=%d stdout=%s stderr=%s", code, *compileCalls, stdout, stderr)
			}
			request := readIPCRequest(t, requests)
			if request["CheckOnly"] != true || request["TestMode"] != "PlayMode" {
				t.Fatalf("the check must carry the request's parameters: %#v", request)
			}
			var wantStdout bytes.Buffer
			clicore.WriteJSON(&wantStdout, json.RawMessage(testCase.answer))
			if stdout != wantStdout.String() {
				t.Fatalf("stdout must be Unity's answer: %s", stdout)
			}
			assertServerDidNotFail(t, serverErr)
		})
	}
}

// Verifies the run after a passing check is a normal request, not another check.
func TestRunTestsWithImplicitCompileRunsTheTestsAfterAPassingCheck(t *testing.T) {
	listener := newLoopbackIpcListener(t)
	requests := make(chan map[string]any, 1)
	serverErr := make(chan error, 1)
	go serveRunTestsAfterPassingCheck(listener, requests, serverErr, `{"Success":true,"Status":"Passed"}`)
	compileCalls := countRunTestsImplicitCompiles(t)

	code, stdout, stderr := runTestsWithImplicitCompileForTest(t, listener, nil)

	if code != 0 || *compileCalls != 1 {
		t.Fatalf("code=%d compiles=%d stdout=%s stderr=%s", code, *compileCalls, stdout, stderr)
	}
	if request := readIPCRequest(t, requests); request["CheckOnly"] != nil {
		t.Fatalf("the run must not be a check: %#v", request)
	}
	assertServerDidNotFail(t, serverErr)
}

// Verifies a list request compiles before it lists: the check carries --list-only, and the printed list is the one from
// after the compile.
func TestRunTestsWithImplicitCompileCompilesBeforeListing(t *testing.T) {
	listener := newLoopbackIpcListener(t)
	check := make(chan map[string]any, 1)
	list := make(chan map[string]any, 1)
	serverErr := make(chan error, 1)
	go func() {
		serveSingleIPCResponse(listener, clicore.RunTestsCommandName, check, serverErr, `{"Success":true,"Status":"ReadyToRun"}`)
		serveSingleIPCResponse(listener, clicore.RunTestsCommandName, list, serverErr, `{"Success":true,"Status":"Listed","TestNames":["Ns.C.Added"]}`)
	}()
	compileCalls := countRunTestsImplicitCompiles(t)

	code, stdout, stderr := runTestsWithImplicitCompileForTest(t, listener, []string{"--list-only"})

	if code != 0 || *compileCalls != 1 {
		t.Fatalf("code=%d compiles=%d stdout=%s stderr=%s", code, *compileCalls, stdout, stderr)
	}
	if request := readIPCRequest(t, check); request["ListOnly"] != true || request["CheckOnly"] != true {
		t.Fatalf("the check must be one of a list request: %#v", request)
	}
	if request := readIPCRequest(t, list); request["ListOnly"] != true || request["CheckOnly"] != nil {
		t.Fatalf("the list request must not be a check: %#v", request)
	}
	if !strings.Contains(stdout, "Ns.C.Added") {
		t.Fatalf("stdout must be the list from after the compile: %s", stdout)
	}
	assertServerDidNotFail(t, serverErr)
}

// Verifies a check the loaded scripts cannot answer still leads to the compile, which reports or repairs them.
func TestRunTestsWithImplicitCompileCompilesWhenTheLoadedScriptsLackTheTool(t *testing.T) {
	listener := newLoopbackIpcListener(t)
	requests := make(chan map[string]any, 1)
	serverErr := make(chan error, 1)
	go func() {
		answerOneIPCRequest(
			listener,
			`{"jsonrpc":"2.0","id":1,"error":{"code":-32603,"message":"Internal error","data":{"type":"internal_error","message":"Unknown tool: run-tests"}}}`,
			serverErr)
		serveSingleIPCResponse(listener, clicore.RunTestsCommandName, requests, serverErr, `{"Success":true,"Status":"Passed"}`)
	}()
	compileCalls := countRunTestsImplicitCompiles(t)

	code, stdout, stderr := runTestsWithImplicitCompileForTest(t, listener, nil)

	if code != 0 || *compileCalls != 1 || stderr != "" {
		t.Fatalf("code=%d compiles=%d stdout=%s stderr=%s", code, *compileCalls, stdout, stderr)
	}
	assertServerDidNotFail(t, serverErr)
}

// Verifies which failed checks the compile takes over: a connection a domain reload cut, but not a busy Editor or
// one that was never reached, which would only make the caller wait a second time.
func TestIsRunTestsCheckLeftToCompile(t *testing.T) {
	cases := []struct {
		name       string
		err        error
		dispatched bool
		want       bool
	}{
		{name: "connection cut after sending", err: io.EOF, dispatched: true, want: true},
		{name: "never sent", err: io.EOF, dispatched: false, want: false},
		{
			name:       "busy Editor",
			err:        &unityipc.RPCError{Code: -32603, Message: "busy", Data: json.RawMessage(`{"type":"server_busy"}`)},
			dispatched: true,
			want:       false,
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			outcome := unityipc.UnitySendOutcome{RequestDispatched: testCase.dispatched}
			if got := isRunTestsCheckLeftToCompile(testCase.err, outcome); got != testCase.want {
				t.Fatalf("got %t, want %t", got, testCase.want)
			}
		})
	}
}

// serveRunTestsAfterPassingCheck answers the check that precedes the compile and then the test request, and
// hands only the test request to requests.
func serveRunTestsAfterPassingCheck(
	listener net.Listener,
	requests chan<- map[string]any,
	serverErr chan<- error,
	result string,
) {
	check := make(chan map[string]any, 1)
	serveSingleIPCResponse(listener, clicore.RunTestsCommandName, check, serverErr, `{"Success":true,"Status":"ReadyToRun"}`)
	serveSingleIPCResponse(listener, clicore.RunTestsCommandName, requests, serverErr, result)
}

// answerOneIPCRequest reads one request and writes response as it is.
func answerOneIPCRequest(listener net.Listener, response string, serverErr chan<- error) {
	conn, err := listener.Accept()
	if err != nil {
		serverErr <- err
		return
	}
	defer func() { _ = conn.Close() }()
	if _, err := unityipc.Read(bufio.NewReader(conn)); err != nil {
		serverErr <- err
		return
	}
	if err := unityipc.Write(conn, []byte(response)); err != nil {
		serverErr <- err
	}
}

func countRunTestsImplicitCompiles(t *testing.T) *int {
	t.Helper()
	calls := 0
	original := runTestsImplicitCompile
	runTestsImplicitCompile = func(context.Context, unityipc.Connection, io.Writer) compileExecutionResult {
		calls++
		return compileExecutionResult{result: json.RawMessage(`{"Success":true}`), exitCode: 0}
	}
	t.Cleanup(func() { runTestsImplicitCompile = original })
	return &calls
}

func runTestsWithImplicitCompileForTest(t *testing.T, listener net.Listener, args []string) (int, string, string) {
	t.Helper()
	projectRoot := t.TempDir()
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: projectRoot,
	}
	var stdout, stderr bytes.Buffer
	code := runTestsWithImplicitCompile(context.Background(), connection, args, projectRoot, &stdout, &stderr)
	return code, stdout.String(), stderr.String()
}

func writeRunTestsCompileToolCache(t *testing.T, projectRoot string) {
	t.Helper()
	clitest.WriteProjectFile(t, projectRoot, filepath.Join(clicore.CacheDirectoryName, clicore.CacheFileName), `{
  "tools": [
    {
      "name": "run-tests",
      "inputSchema": {
        "type": "object",
        "properties": {}
      }
    }
  ]
}`)
}

func writeRunTestsCompileToolCacheWithTestMode(t *testing.T, projectRoot string) {
	t.Helper()
	clitest.WriteProjectFile(t, projectRoot, filepath.Join(clicore.CacheDirectoryName, clicore.CacheFileName), `{
  "tools": [
    {
      "name": "run-tests",
      "inputSchema": {
        "type": "object",
        "properties": {
          "TestMode": {
            "type": "string"
          }
        }
      }
    }
  ]
}`)
}

func decodeRunTestsCompileNote(t *testing.T, output []byte) string {
	t.Helper()
	fields := map[string]json.RawMessage{}
	if err := json.Unmarshal(output, &fields); err != nil {
		t.Fatalf("stdout must contain JSON: %v\n%s", err, output)
	}
	compileNote, present := fields["CompileNote"]
	if !present {
		t.Fatalf("CompileNote missing: %s", output)
	}
	var note string
	if err := json.Unmarshal(compileNote, &note); err != nil {
		t.Fatalf("CompileNote must be a string: %v", err)
	}
	return note
}

func assertSingleRunTestsJSON(t *testing.T, output []byte, expectCompileNote bool) {
	t.Helper()
	decoder := json.NewDecoder(bytes.NewReader(output))
	fields := map[string]json.RawMessage{}
	if err := decoder.Decode(&fields); err != nil {
		t.Fatalf("stdout must contain JSON: %v\n%s", err, output)
	}
	var extra any
	if err := decoder.Decode(&extra); err != io.EOF {
		t.Fatalf("stdout must contain one JSON response: %s", output)
	}

	compileNote, present := fields["CompileNote"]
	if present != expectCompileNote {
		t.Fatalf("CompileNote presence mismatch: expect=%t fields=%s", expectCompileNote, output)
	}
	if !expectCompileNote {
		return
	}

	var note string
	if err := json.Unmarshal(compileNote, &note); err != nil {
		t.Fatalf("CompileNote must be a string: %v", err)
	}
	if note != "Changed scripts were compiled first, and the compile succeeded. Pass --skip-compile to leave this step out." {
		t.Fatalf("CompileNote mismatch: %q", note)
	}
}

func assertNoIPCRequest(t *testing.T, requests <-chan map[string]any) {
	t.Helper()
	select {
	case request := <-requests:
		t.Fatalf("compile failure must not send run-tests: %#v", request)
	case <-time.After(100 * time.Millisecond):
	}
}

func assertServerDidNotFail(t *testing.T, serverErr <-chan error) {
	t.Helper()
	select {
	case err := <-serverErr:
		t.Fatalf("IPC server failed: %v", err)
	default:
	}
}
