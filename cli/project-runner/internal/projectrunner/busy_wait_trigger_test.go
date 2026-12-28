package projectrunner

import (
	"context"
	"fmt"
	"strings"
	"sync"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/tooldocs"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// triggerTestEditor is a fake Editor whose slot a test holds and frees while a trigger runs against it.
type triggerTestEditor struct {
	mu   sync.Mutex
	busy bool
	// busyAfter is the command after whose answer another command takes the slot.
	busyAfter string
	commands  []string
	polls     int
}

func (editor *triggerTestEditor) setBusy(busy bool) {
	editor.mu.Lock()
	defer editor.mu.Unlock()
	editor.busy = busy
}

func (editor *triggerTestEditor) answer(request scriptedIPCRequest) string {
	editor.mu.Lock()
	defer editor.mu.Unlock()
	if request.method == editorStatusBridgeCommandName {
		editor.polls++
		if editor.busy {
			return `"result":` + busyWaitStatusBusyCompile
		}
		return `"result":` + editorReadyRetryStatusReady
	}
	command := request.method
	if action, ok := request.params["Action"].(string); ok {
		command += " " + action
	}
	editor.commands = append(editor.commands, command)
	if editor.busy {
		return `"error":` + refusedBy("compile", request.method)
	}
	editor.busy = command == editor.busyAfter
	return `"result":{"Success":true}`
}

// pollCount and sentCommands read what the Editor has seen so far.
func (editor *triggerTestEditor) pollCount() int {
	editor.mu.Lock()
	defer editor.mu.Unlock()
	return editor.polls
}

func (editor *triggerTestEditor) sentCommands() string {
	editor.mu.Lock()
	defer editor.mu.Unlock()
	return strings.Join(editor.commands, ", ")
}

func (editor *triggerTestEditor) waitForPoll(t *testing.T) {
	t.Helper()
	seen := editor.pollCount()
	for deadline := time.Now().Add(5 * time.Second); editor.pollCount() == seen; {
		if time.Now().After(deadline) {
			t.Fatal("the trigger did not start to wait for the running command")
		}
		time.Sleep(time.Millisecond)
	}
}

func (editor *triggerTestEditor) serve(t *testing.T) unityipc.Connection {
	t.Helper()
	listener := newLoopbackIpcListener(t)
	go func() {
		for {
			conn, err := listener.Accept()
			if err != nil {
				return
			}
			request, err := readScriptedIPCRequest(conn)
			if err == nil {
				_ = unityipc.Write(conn, []byte(fmt.Sprintf(`{"jsonrpc":"2.0",%s,"id":1}`, editor.answer(request))))
			}
			_ = conn.Close()
		}
	}()
	return unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: writeFakeUnityProject(t),
	}
}

func awaitTriggerEnd(t *testing.T, handle *pausePointTriggerHandle) {
	t.Helper()
	select {
	case <-handle.done:
	case <-time.After(5 * time.Second):
		t.Fatal("the trigger did not end")
	}
}

// Verifies a trigger that still waits when the pause-point wait settles is reported as never run, and that
// it is not sent once the Editor is free.
func TestTriggerStillWaitingIsCalledOffWhenThePausePointWaitSettles(t *testing.T) {
	useBusyWait(t, fastBusyWaitOptions())
	useRunningUnityProcess(t)
	editor := &triggerTestEditor{busy: true}
	connection := editor.serve(t)

	handle := startPausePointTrigger(context.Background(), connection, connection.ProjectRoot, busyWaitCommand, nil)
	editor.waitForPoll(t)
	result := handle.join()
	editor.setBusy(false)
	awaitTriggerEnd(t, handle)

	if result.Completed || !strings.Contains(result.Explanation, "'compile'") || !strings.Contains(result.Explanation, "never run") {
		t.Fatalf("result = %+v, want a trigger that never ran because of 'compile'", result)
	}
	if sent := editor.sentCommands(); sent != busyWaitCommand {
		t.Fatalf("requests = %q, want only the refused one: a trigger that was called off must not be sent", sent)
	}
}

// Verifies a trigger of which Unity already took a request is neither called never run nor called off: the
// rest of a recording that waits when the pause-point wait settles is still sent, whichever request waits.
func TestTriggerWhoseRecordingStartedIsNotCalledOffWhenThePausePointWaitSettles(t *testing.T) {
	cases := map[string]struct {
		args      []string
		busyAfter string
		want      string
	}{
		"stop waits": {
			args: []string{"--seconds", "1"}, busyAfter: "record-video start",
			want: "record-video start, record-video stop, record-video stop",
		},
		"mark waits": {
			args: []string{"--trigger", "get-logs"}, busyAfter: "get-logs",
			want: "record-video start, get-logs, record-video mark, record-video mark, record-video stop",
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			useBusyWait(t, fastBusyWaitOptions())
			useRunningUnityProcess(t)
			useInstantRecordVideoWait(t)
			editor := &triggerTestEditor{busyAfter: testCase.busyAfter}
			connection := editor.serve(t)

			handle := startPausePointTrigger(
				context.Background(), connection, connection.ProjectRoot, tooldocs.RecordVideoCommandName, testCase.args)
			editor.waitForPoll(t)
			result := handle.join()
			editor.setBusy(false)
			awaitTriggerEnd(t, handle)

			if result.Completed || result.Explanation != pausePointTriggerUnreportedExplanation {
				t.Fatalf("result = %+v, want the explanation of a trigger that may still run", result)
			}
			if sent := editor.sentCommands(); sent != testCase.want {
				t.Fatalf("requests = %q, want %q", sent, testCase.want)
			}
		})
	}
}

// Verifies a trigger that did its earlier work through a request that never waits, such as the switch to
// Debug, cannot be called off either.
func TestTriggerWithEarlierWorkIsNotCalledOff(t *testing.T) {
	signal := &busyWaitSignal{}
	withEarlierWork(withBusyWaitSignal(context.Background(), signal), debugSwitchedWork)
	signal.waitFor("compile")

	if _, calledOff := signal.callOff(); calledOff || !signal.claimSend() {
		t.Fatal("a trigger that already changed something in Unity must still send its next request")
	}
}

func useInstantRecordVideoWait(t *testing.T) {
	t.Helper()
	original := waitForRecordVideo
	t.Cleanup(func() { waitForRecordVideo = original })
	waitForRecordVideo = func(context.Context, time.Duration) error { return nil }
}
