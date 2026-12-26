package projectrunner

import (
	"bytes"
	"context"
	"encoding/json"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

type cancelRun struct {
	code   int
	stdout string
	stderr string
}

func runCancelForTest(connection unityipc.Connection, args []string) cancelRun {
	var stdout bytes.Buffer
	var stderr bytes.Buffer
	code := runCancelCommandWithTiming(context.Background(), connection, args, &stdout, &stderr, cancelTiming{
		answer: 2 * time.Second, watch: 50 * time.Millisecond, watchInterval: 5 * time.Millisecond,
	})
	return cancelRun{code: code, stdout: stdout.String(), stderr: stderr.String()}
}

const cancelledDynamicCodeResult = `{"Outcome":"Cancelled","RunningToolName":"execute-dynamic-code","RunningToolElapsedSeconds":12,"Success":true}`

// droppedStatusAnswer makes the fake server close the connection instead of answering a status request.
const droppedStatusAnswer = ""

// startFakeCancelServer answers the cancel request with cancelResult, then the status requests that
// follow with statusResults in order, repeating the last one until the test ends.
func startFakeCancelServer(t *testing.T, cancelResult string, statusResults ...string) fakeUnityServer {
	t.Helper()
	listener := newLoopbackIpcListener(t)
	server := newFakeEditorStatusServer(listener, writeFakeUnityProject(t), 2)
	go func() {
		serveRawIPCResponse(listener, cancelRunningToolBridgeCommandName, server.requests, server.serverErr,
			editorStatusRPCResponse(cancelResult))
		for index := 0; ; index = min(index+1, len(statusResults)-1) {
			requests, failures := make(chan map[string]any, 1), make(chan error, 1)
			if statusResults[index] == droppedStatusAnswer {
				closeAfterReadingRequest(listener, failures)
			} else {
				serveRawIPCResponse(listener, editorStatusBridgeCommandName, requests, failures,
					editorStatusRPCResponse(statusResults[index]))
			}
			// Closing the listener at the end of the test arrives here as a failed accept.
			if len(failures) > 0 {
				server.serverErr <- <-failures
				return
			}
		}
	}()
	return server
}

func busyStatusResult(t *testing.T, toolName string, elapsedSeconds int, stallSeconds float64) string {
	t.Helper()
	return editorStatusResultJSON(t, map[string]any{
		"IsBusy":                         true,
		"RunningToolName":                toolName,
		"RunningToolElapsedSeconds":      elapsedSeconds,
		"RunningToolPhase":               "Executing",
		"SecondsSinceLastMainThreadTick": stallSeconds,
	})
}

// cancelAnswer holds what a reader of uloop cancel decides on.
type cancelAnswer struct {
	Outcome         string   `json:"Outcome"`
	RunningToolName string   `json:"RunningToolName"`
	Stopped         *bool    `json:"Stopped"`
	Message         string   `json:"Message"`
	NextActions     []string `json:"NextActions"`
}

func requireCancelledAnswer(t *testing.T, run cancelRun) cancelAnswer {
	t.Helper()
	if run.code != 0 || run.stderr != "" {
		t.Fatalf("exit code = %d, want 0 with nothing on stderr; stdout=%s stderr=%s", run.code, run.stdout, run.stderr)
	}
	var answer cancelAnswer
	if err := json.Unmarshal([]byte(run.stdout), &answer); err != nil {
		t.Fatalf("stdout is not JSON: %v\n%s", err, run.stdout)
	}
	if answer.Outcome != "Cancelled" || answer.RunningToolName != "execute-dynamic-code" {
		t.Fatalf("the Editor's own answer must stay in the output: %s", run.stdout)
	}
	return answer
}

// Verifies a cancelled command that no longer holds the slot is reported as stopped with nothing left
// to do: the Editor went idle, or another command, even one of the same name, runs in its place.
func TestRunCancelCommandReportsThatTheCommandStopped(t *testing.T) {
	cases := map[string][]string{
		"the Editor became idle": {
			busyStatusResult(t, "execute-dynamic-code", 12, 0.1), editorStatusResultJSON(t, nil),
		},
		"another command runs":                  {busyStatusResult(t, "get-logs", 12, 0.1)},
		"a later command of the same name runs": {busyStatusResult(t, "execute-dynamic-code", 0, 0.1)},
	}
	for name, statusResults := range cases {
		t.Run(name, func(t *testing.T) {
			server := startFakeCancelServer(t, cancelledDynamicCodeResult, statusResults...)

			answer := requireCancelledAnswer(t, runCancelForTest(server.connection, nil))

			if answer.Stopped == nil || !*answer.Stopped {
				t.Errorf("Stopped must be true: %+v", answer)
			}
			if answer.Message != "" || answer.NextActions != nil {
				t.Errorf("a stopped command leaves nothing to explain: %+v", answer)
			}
			assertServerDidNotFail(t, server.serverErr)
		})
	}
}

// Verifies a command that goes on after its cancel is reported as not stopped, with how to wait for it,
// and that the message names Unity's main thread only when that thread stands still.
func TestRunCancelCommandReportsThatTheCommandStillRuns(t *testing.T) {
	cases := map[string]struct {
		stallSeconds float64
		wantMessage  string
	}{
		"it blocks the main thread": {
			stallSeconds: 14.2,
			wantMessage: "uloop execute-dynamic-code was asked to stop but has not ended: Unity's main thread has not run for 14.2s, " +
				"so the code or dialog that blocks it must finish first.",
		},
		"the main thread runs": {
			stallSeconds: 0.1,
			wantMessage:  "uloop execute-dynamic-code was asked to stop but has not ended yet.",
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			server := startFakeCancelServer(t, cancelledDynamicCodeResult,
				busyStatusResult(t, "execute-dynamic-code", 13, testCase.stallSeconds))

			answer := requireCancelledAnswer(t, runCancelForTest(server.connection, nil))

			if answer.Stopped == nil || *answer.Stopped {
				t.Errorf("Stopped must be false: %+v", answer)
			}
			if answer.Message != testCase.wantMessage {
				t.Errorf("Message = %q, want %q", answer.Message, testCase.wantMessage)
			}
			if len(answer.NextActions) == 0 || !strings.Contains(answer.NextActions[0], "uloop status") {
				t.Errorf("NextActions must start with how to wait: %q", answer.NextActions)
			}
			assertServerDidNotFail(t, server.serverErr)
		})
	}
}

// Verifies a cancel whose follow-up look gets no answer prints the Editor's answer alone, because
// nobody knows then whether the command ended.
func TestRunCancelCommandLeavesOutStoppedWhenTheEditorStopsAnswering(t *testing.T) {
	server := startFakeCancelServer(t, cancelledDynamicCodeResult, droppedStatusAnswer)

	run := runCancelForTest(server.connection, nil)

	requireCancelledAnswer(t, run)
	if strings.TrimSpace(run.stdout) != cancelledDynamicCodeResult {
		t.Fatalf("stdout must be the Editor's answer as it came:\n%s", run.stdout)
	}
}

// Verifies an answer that asked no command to stop is printed as it came, with no word on whether one
// stopped, and exits with the code its Success implies: NothingRunning 0, NotCancellable 1.
func TestRunCancelCommandPrintsOutcomeAndExitsBySuccess(t *testing.T) {
	cases := []struct {
		name     string
		result   string
		wantCode int
	}{
		{
			name:     "NothingRunning",
			result:   `{"Outcome":"NothingRunning","RunningToolName":null,"RunningToolElapsedSeconds":null,"Success":true}`,
			wantCode: 0,
		},
		{
			name:     "NotCancellable",
			result:   `{"Outcome":"NotCancellable","RunningToolName":"compile","RunningToolElapsedSeconds":3,"Success":false}`,
			wantCode: 1,
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			server := startFakeCancelServer(t, testCase.result, editorStatusResultJSON(t, nil))

			run := runCancelForTest(server.connection, nil)

			if run.code != testCase.wantCode {
				t.Fatalf("exit code = %d, want %d; stdout=%s stderr=%s", run.code, testCase.wantCode, run.stdout, run.stderr)
			}
			if strings.TrimSpace(run.stdout) != testCase.result {
				t.Fatalf("stdout must be the Editor's answer as it came:\n%s", run.stdout)
			}
			if run.stderr != "" {
				t.Fatalf("stderr must stay empty when the Editor answered: %s", run.stderr)
			}
			server.receivedRequest(t)
			assertServerDidNotFail(t, server.serverErr)
		})
	}
}

// Verifies a cancel that cannot reach the Editor prints a classified connection error on stderr
// and exits 1 without printing an answer.
func TestRunCancelCommandReportsUnreachableEditor(t *testing.T) {
	projectRoot := writeFakeUnityProject(t)

	run := runCancelForTest(unreachableConnection(projectRoot), nil)

	if run.code != 1 {
		t.Fatalf("exit code = %d, want 1", run.code)
	}
	if run.stdout != "" {
		t.Fatalf("stdout must stay empty on a send error: %s", run.stdout)
	}
	if !strings.Contains(run.stderr, `"ErrorCode":"UNITY_NOT_REACHABLE"`) || !strings.Contains(run.stderr, `"Command":"cancel"`) {
		t.Fatalf("stderr must be a classified connection error for cancel:\n%s", run.stderr)
	}
}

// Verifies an Editor whose package predates cancel-running-tool, which answers with its generic
// internal error, is reported through the ordinary RPC error classification and exits 1.
func TestRunCancelCommandReportsPackageWithoutCancelCommand(t *testing.T) {
	projectRoot := writeFakeUnityProject(t)
	server := startFakeUnityServer(t, projectRoot, cancelRunningToolBridgeCommandName,
		`{"jsonrpc":"2.0","id":1,"error":{"code":-32603,"message":"Internal error","data":{"type":"internal_error","message":"Unknown tool: cancel-running-tool"}}}`)

	run := runCancelForTest(server.connection, nil)

	if run.code != 1 {
		t.Fatalf("exit code = %d, want 1", run.code)
	}
	if run.stdout != "" {
		t.Fatalf("stdout must stay empty on an RPC error: %s", run.stdout)
	}
	if !strings.Contains(run.stderr, `"ErrorCode":"UNITY_RPC_ERROR"`) ||
		!strings.Contains(run.stderr, "Unknown tool: cancel-running-tool") {
		t.Fatalf("stderr must be the classified RPC error naming the unknown command:\n%s", run.stderr)
	}
	server.receivedRequest(t)
}
