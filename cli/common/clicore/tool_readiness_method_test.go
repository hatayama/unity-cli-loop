//go:build !windows

package clicore

import (
	"bufio"
	"context"
	"encoding/json"
	"fmt"
	"net"
	"os"
	"path/filepath"
	"slices"
	"sync/atomic"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clitest"
	"github.com/hatayama/unity-cli-loop/common/project"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// standInEditor answers the requests a readiness wait sends to projectRoot's Editor and tells their methods. Why not on
// Windows: what is sent is the same there, and a pipe needs a server of its own.
type standInEditor struct {
	methods chan string
	// status is the answer to get-editor-status: a result or, for an Editor that does not know it, an error.
	status atomic.Value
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
	editor := &standInEditor{methods: make(chan string, 4*toolReadinessProbeCount)}
	editor.status.Store(`"result":{}`)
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
	editor.methods <- request.Method
	answer := `"result":{"Success":true}`
	if request.Method == "get-editor-status" {
		answer, _ = editor.status.Load().(string)
	}
	_ = unityipc.Write(conn, []byte(fmt.Sprintf(`{"jsonrpc":"2.0","id":%d,%s}`, request.ID, answer)))
}

// takeMethods returns the methods that were sent since the last call.
func (editor *standInEditor) takeMethods() []string {
	methods := []string{}
	for {
		select {
		case method := <-editor.methods:
			methods = append(methods, method)
		default:
			return methods
		}
	}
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
		clitest.WriteProjectFile(t, projectRoot, filepath.Join(uloopSettingsDir, toolSettingsFile), `{"disabledTools":`+step.disabled+`}`)
		if err := probe(context.Background(), projectRoot); err != nil {
			t.Fatalf("turned off %s: %v", step.disabled, err)
		}
		if got := editor.takeMethods(); !slices.Equal(got, step.want) {
			t.Errorf("turned off %s: sent %v, want %v", step.disabled, got, step.want)
		}
	}
}

// Verifies that an Editor that is only asked for its version is not ready while it compiles or imports, because the
// script reload that follows would come after the wait. A compile that Unity holds until Play Mode ends does not start
// by itself, and an Editor that does not know the question is ready as before.
func TestReadinessProbeWithoutCodeWaitsForTheCompile(t *testing.T) {
	projectRoot := createReadinessUnityProject(t)
	editor := startStandInEditor(t, projectRoot)

	for _, test := range []struct {
		status string
		ready  bool
	}{
		{status: `"result":{"IsCompiling":true}`, ready: false},
		{status: `"result":{"IsUpdating":true}`, ready: false},
		{status: `"result":{"IsCompiling":true,"IsCompileHeldUntilPlayModeEnds":true}`, ready: true},
		{status: `"result":{"IsCompiling":false,"IsUpdating":false}`, ready: true},
		{status: `"error":{"code":-32603,"message":"Unknown tool: get-editor-status"}`, ready: true},
	} {
		editor.status.Store(test.status)
		err := probeToolReadinessSequenceWith(context.Background(), projectRoot, false)
		if (err == nil) != test.ready {
			t.Errorf("%s: err = %v, want ready = %v", test.status, err, test.ready)
		}
		editor.takeMethods()
	}
}
