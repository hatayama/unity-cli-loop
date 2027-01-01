//go:build !windows

package clicore

import (
	"bufio"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"net"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"sync"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clitest"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/project"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// standInEditor answers the requests a readiness wait sends to projectRoot's Editor and keeps their methods. Why not on
// Windows: what is sent is the same there, and a pipe needs a server of its own.
type standInEditor struct {
	mutex   sync.Mutex
	sent    []string
	answers map[string]string
}

func startStandInEditor(t *testing.T, projectRoot string) *standInEditor {
	t.Helper()
	connection, err := project.ResolveConnection(projectRoot, projectRoot)
	if err != nil {
		t.Fatal(err)
	}
	if err := os.MkdirAll(filepath.Dir(connection.Endpoint.Address), 0o700); err != nil {
		t.Fatal(err)
	}
	listener, err := net.Listen(connection.Endpoint.Network, connection.Endpoint.Address)
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _ = listener.Close() })
	editor := &standInEditor{answers: map[string]string{}}
	go func() {
		for {
			conn, err := listener.Accept()
			if err != nil {
				return
			}
			editor.answer(conn)
		}
	}()
	return editor
}

func (editor *standInEditor) answer(conn net.Conn) {
	defer func() { _ = conn.Close() }()
	raw, err := unityipc.Read(bufio.NewReader(conn))
	if err != nil {
		return
	}
	var request struct {
		ID     int    `json:"id"`
		Method string `json:"method"`
	}
	if json.Unmarshal(raw, &request) != nil {
		return
	}
	editor.mutex.Lock()
	editor.sent = append(editor.sent, request.Method)
	answer, known := editor.answers[request.Method]
	editor.mutex.Unlock()
	if !known {
		answer = `"result":{"Success":true}`
	}
	_ = unityipc.Write(conn, []byte(fmt.Sprintf(`{"jsonrpc":"2.0","id":%d,%s}`, request.ID, answer)))
}

// setAnswer replaces the answer to method, a result or an error; without one it is a plain success.
func (editor *standInEditor) setAnswer(method string, answer string) {
	editor.mutex.Lock()
	defer editor.mutex.Unlock()
	editor.answers[method] = answer
}

// takeSent returns the methods that were sent since the last call.
func (editor *standInEditor) takeSent() []string {
	editor.mutex.Lock()
	defer editor.mutex.Unlock()
	sent := editor.sent
	editor.sent = nil
	return sent
}

func turnToolsOffForTest(t *testing.T, projectRoot string, names string) {
	t.Helper()
	clitest.WriteProjectFile(t, projectRoot, filepath.Join(uloopSettingsDir, toolSettingsFile), `{"disabledTools":`+names+`}`)
}

// Verifies what one wait sends while execute-dynamic-code is turned off and on again in the settings: a tool that is off
// is refused, so calling it would never end the wait. The tool list stays the same, as it does in a running Editor.
func TestReadinessProbeDoesNotCallAToolThatIsTurnedOff(t *testing.T) {
	projectRoot := createReadinessUnityProject(t)
	writeToolCatalogForTest(t, projectRoot, `{"tools":[{"name":"execute-dynamic-code"}]}`, time.Now().Add(-time.Minute))
	editor := startStandInEditor(t, projectRoot)
	probe := newCatalogCachingReadinessProbe(projectRoot)
	runsCode := []string{"execute-dynamic-code", "execute-dynamic-code", "execute-dynamic-code"}

	for _, step := range []struct {
		disabled string
		want     []string
	}{
		{disabled: `[]`, want: runsCode},
		{disabled: `["execute-dynamic-code"]`, want: []string{"get-version", "get-version", "get-version", "get-editor-status"}},
		{disabled: `[]`, want: runsCode},
	} {
		turnToolsOffForTest(t, projectRoot, step.disabled)
		if err := probe(context.Background(), projectRoot); err != nil {
			t.Fatalf("turned off %s: %v", step.disabled, err)
		}
		if got := editor.takeSent(); !slices.Equal(got, step.want) {
			t.Errorf("turned off %s: sent %v, want %v", step.disabled, got, step.want)
		}
	}
}

// Verifies that a wait that cannot send C# is not over while the Editor compiles or imports, because the script reload
// would come after it. A compile that Unity holds until Play Mode ends does not start by itself, and an Editor that does
// not know the question is ready as before.
func TestReadinessProbeWithoutCodeWaitsForTheCompile(t *testing.T) {
	projectRoot := createReadinessUnityProject(t)
	turnToolsOffForTest(t, projectRoot, `["execute-dynamic-code"]`)
	editor := startStandInEditor(t, projectRoot)
	probe := newCatalogCachingReadinessProbe(projectRoot)

	for _, test := range []struct {
		status string
		ready  bool
	}{
		{status: `"result":{"IsCompiling":true}`, ready: false},
		{status: `"result":{"IsUpdating":true}`, ready: false},
		{status: `"result":{"IsCompiling":true,"IsCompileHeldUntilPlayModeEnds":true}`, ready: true},
		{status: `"result":{"IsCompiling":true,"IsCompileHeldUntilPlayModeEnds":true,"IsUpdating":true}`, ready: false},
		{status: `"result":{"IsCompiling":false,"IsUpdating":false}`, ready: true},
		{status: `"error":{"code":-32603,"message":"Unknown tool: get-editor-status"}`, ready: true},
	} {
		editor.setAnswer("get-editor-status", test.status)
		if err := probe(context.Background(), projectRoot); (err == nil) != test.ready {
			t.Errorf("%s: err = %v, want ready = %v", test.status, err, test.ready)
		}
		editor.takeSent()
		if err := ProbeToolReadinessSequence(context.Background(), projectRoot); err != nil {
			t.Errorf("%s: a single look only asks whether the Editor answers, but got %v", test.status, err)
		}
		if got := editor.takeSent(); !slices.Equal(got, []string{"get-version", "get-version", "get-version"}) {
			t.Errorf("%s: a single look sent %v", test.status, got)
		}
	}
}

// Verifies that the public wait goes on during a compile until its time is up, and then names the compile as the cause.
func TestWaitForToolReadinessWithTimeoutDoesNotEndDuringACompile(t *testing.T) {
	projectRoot := createReadinessUnityProject(t)
	turnToolsOffForTest(t, projectRoot, `["execute-dynamic-code"]`)
	editor := startStandInEditor(t, projectRoot)
	editor.setAnswer("get-editor-status", `"result":{"IsCompiling":true}`)
	findEditor := func(context.Context, string) (*unityprocess.UnityProcess, error) {
		return &unityprocess.UnityProcess{Pid: 77}, nil
	}

	timeout := 500 * time.Millisecond
	startedAt := time.Now()
	err := WaitForToolReadinessWithTimeout(
		context.Background(), projectRoot, timeout, nil, DefaultDialogLookSchedule(), findEditor)

	var notResponding clierrors.UnityServerNotRespondingError
	if !errors.As(err, &notResponding) || !errors.Is(notResponding.Cause, errEditorCompilesOrImports) {
		t.Fatalf("err = %v, want the end of the time with the compile as the cause", err)
	}
	if waited := time.Since(startedAt); waited < timeout {
		t.Fatalf("the wait ended after %s, before its %s were up", waited, timeout)
	}
}

// Verifies that an Editor that cannot tell its version is not ready, whatever it says about compiling: its status comes
// without the main thread.
func TestReadinessProbeWithoutCodeReportsAFailedVersion(t *testing.T) {
	projectRoot := createReadinessUnityProject(t)
	turnToolsOffForTest(t, projectRoot, `["execute-dynamic-code"]`)
	editor := startStandInEditor(t, projectRoot)
	editor.setAnswer("get-version", `"error":{"code":-32603,"message":"the version is missing"}`)

	err := newCatalogCachingReadinessProbe(projectRoot)(context.Background(), projectRoot)

	if err == nil || !strings.Contains(err.Error(), "the version is missing") {
		t.Fatalf("err = %v", err)
	}
	if got := editor.takeSent(); !slices.Equal(got, []string{"get-version"}) {
		t.Fatalf("sent %v after the version failed", got)
	}
}

// Verifies that a compile of more than 60 seconds does not end the wait like C# that keeps failing: no C# was sent.
func TestWaitWithoutCodeOutlastsALongCompile(t *testing.T) {
	projectRoot := createReadinessUnityProject(t)
	turnToolsOffForTest(t, projectRoot, `["execute-dynamic-code"]`)
	editor := startStandInEditor(t, projectRoot)
	editor.setAnswer("get-editor-status", `"result":{"IsCompiling":true}`)
	probe := newCatalogCachingReadinessProbe(projectRoot)
	compiled := 90 * time.Second
	var readyAfter time.Duration
	wait := newReadinessDialogWait(func(elapsed time.Duration) error {
		if elapsed == compiled {
			editor.setAnswer("get-editor-status", `"result":{"IsCompiling":false}`)
		}
		readyAfter = elapsed
		return probe(context.Background(), projectRoot)
	})

	err := waitForToolReadinessWithDeps(context.Background(), projectRoot, readinessDialogTestTimeout, wait.deps())

	if err != nil || readyAfter != compiled {
		t.Fatalf("err = %v after %s, want ready after %s", err, readyAfter, compiled)
	}
}
