package clicore

import (
	"context"
	"encoding/json"
	"errors"
	"net"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"syscall"
	"testing"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/project"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// Verifies shared readiness waits keep the shorter non-launch timeout.
func TestWaitForToolReadinessUsesDefaultTimeout(t *testing.T) {
	deps := toolReadinessDeps{
		probeToolReadinessSequence: func(ctx context.Context, projectRoot string) error {
			deadline, ok := ctx.Deadline()
			if !ok {
				t.Fatal("readiness probe context should have a deadline")
			}
			remaining := time.Until(deadline)
			if remaining < ToolReadinessTimeout-time.Second || remaining > ToolReadinessTimeout {
				t.Fatalf("readiness timeout mismatch: %s", remaining)
			}
			return nil
		},
	}

	if err := waitForToolReadinessWithDeps(context.Background(), t.TempDir(), ToolReadinessTimeout, deps); err != nil {
		t.Fatalf("waitForToolReadiness failed: %v", err)
	}
}

// Verifies protocol mismatch responses surface immediately instead of waiting for readiness timeout.
func TestWaitForToolReadinessReturnsCliUpdateRequiredImmediately(t *testing.T) {
	expectedErr := &unityipc.RPCError{
		Code:    -32603,
		Message: "The installed uloop CLI uses an IPC protocol that does not match this Unity package.",
		Data:    json.RawMessage(`{"type":"cli_update_required"}`),
	}
	deps := toolReadinessDeps{
		probeToolReadinessSequence: func(context.Context, string) error {
			return expectedErr
		},
	}

	err := waitForToolReadinessWithDeps(context.Background(), t.TempDir(), time.Hour, deps)

	if !errors.Is(err, expectedErr) {
		t.Fatalf("expected cli update error, got %v", err)
	}
}

// Verifies a connect() the operating system refused permanently ends the readiness wait at the
// first probe and reports that error, instead of polling out the whole timeout and replacing it
// with server-not-responding guidance the caller cannot act on.
func TestWaitForToolReadinessReturnsPermanentlyRefusedConnectImmediately(t *testing.T) {
	expectedErr := &unityipc.ConnectionAttemptError{
		Endpoint: "/tmp/uloop-501/UnityCliLoop-sample.sock",
		Cause: &net.OpError{
			Op:   "dial",
			Net:  "unix",
			Addr: &net.UnixAddr{Name: "/tmp/uloop-501/UnityCliLoop-sample.sock", Net: "unix"},
			Err:  os.NewSyscallError("connect", syscall.EPERM),
		},
	}
	probeCount := 0
	deps := toolReadinessDeps{
		probeToolReadinessSequence: func(context.Context, string) error {
			probeCount++
			return expectedErr
		},
		findRunningUnityProcess: func(context.Context, string) (*unityprocess.UnityProcess, error) {
			return nil, nil
		},
	}

	// Why a timeout shorter than the poll interval: without the abort the wait falls through to
	// its own timeout, and this test then fails on the assertions below rather than hanging until
	// the package test deadline.
	err := waitForToolReadinessWithDeps(context.Background(), t.TempDir(), ToolReadinessPoll/10, deps)

	if err != error(expectedErr) {
		t.Fatalf("expected the refused connect error itself, got %v", err)
	}
	if probeCount != 1 {
		t.Fatalf("expected the wait to stop after the first probe, got %d probes", probeCount)
	}
}

// Verifies that parent cancellation is preserved instead of being reported as a timeout.
func TestToolReadinessDoneErrorPropagatesParentCancellation(t *testing.T) {
	ctx, cancel := context.WithCancel(context.Background())
	cancel()

	err := toolReadinessDoneError(ctx, t.TempDir(), errors.New("probe failed"))

	if !errors.Is(err, context.Canceled) {
		t.Fatalf("expected context cancellation, got %v", err)
	}
}

// Verifies that readiness timeout still uses the user-facing timeout message.
func TestToolReadinessDoneErrorReportsTimeoutWhenParentIsActive(t *testing.T) {
	deps := toolReadinessDeps{
		findRunningUnityProcess: func(context.Context, string) (*UnityProcess, error) {
			return nil, nil
		},
	}

	err := toolReadinessDoneErrorWithDeps(context.Background(), t.TempDir(), nil, deps)

	if err == nil || err.Error() != "timed out waiting for Unity tool readiness" {
		t.Fatalf("timeout error mismatch: %v", err)
	}
}

// Verifies that readiness timeout reports a live Unity process whose IPC server does not respond, and
// names it when another tool started it in batch mode.
func TestToolReadinessDoneErrorReportsServerNotRespondingWhenUnityRuns(t *testing.T) {
	deps := toolReadinessDeps{
		findRunningUnityProcess: func(ctx context.Context, projectRoot string) (*UnityProcess, error) {
			deadline, hasDeadline := ctx.Deadline()
			if !hasDeadline {
				t.Fatal("process lookup context should have a deadline")
			}
			remaining := time.Until(deadline)
			if remaining < unityprocess.ProcessListCommandTimeout-time.Second || remaining > unityprocess.ProcessListCommandTimeout {
				t.Fatalf("process lookup timeout mismatch: %s", remaining)
			}
			return &UnityProcess{Pid: 123, Batch: true, ForeignBatch: true}, nil
		},
	}

	err := toolReadinessDoneErrorWithDeps(context.Background(), t.TempDir(), errors.New("probe failed"), deps)

	var notRespondingErr clierrors.UnityServerNotRespondingError
	if !errors.As(err, &notRespondingErr) {
		t.Fatalf("expected Unity server not responding error, got %v", err)
	}
	if notRespondingErr.ForeignBatchPid != 123 {
		t.Fatalf("ForeignBatchPid = %d, want the batch Editor another tool started", notRespondingErr.ForeignBatchPid)
	}
}

// Verifies that readiness probes exercise the same foreground warmup path as user executions.
func TestExecuteDynamicCodeReadinessProbeParamsUseForegroundWarmup(t *testing.T) {
	params := executeDynamicCodeReadinessProbeParams()

	if params["YieldToForegroundRequests"] != false {
		t.Fatalf("readiness probe should use foreground warmup: %#v", params["YieldToForegroundRequests"])
	}
	if params[DomainReloadWaitParam] != false {
		t.Fatalf("readiness probe should not wait for its own reload check: %#v", params[DomainReloadWaitParam])
	}
}

// Verifies that a readiness wait whose probes keep failing ends at the timeout with the last probe
// error wrapped, when no Unity process is running.
func TestWaitForToolReadinessTimesOutWithLastProbeError(t *testing.T) {
	probeErr := errors.New("probe failed")
	probeCount := 0
	deps := toolReadinessDeps{
		probeToolReadinessSequence: func(context.Context, string) error {
			probeCount++
			return probeErr
		},
		findRunningUnityProcess: func(context.Context, string) (*UnityProcess, error) {
			return nil, nil
		},
	}

	err := waitForToolReadinessWithDeps(context.Background(), t.TempDir(), ToolReadinessPoll/100, deps)

	if !errors.Is(err, probeErr) || !strings.HasPrefix(err.Error(), "timed out waiting for Unity tool readiness: ") || probeCount == 0 {
		t.Fatalf("expected the timeout to wrap the probe error after probing, got %v (probes=%d)", err, probeCount)
	}
}

// Verifies that the public readiness wait returns the caller's cancellation for a directory that is
// not a Unity project, rather than a timeout or the probe error.
func TestWaitForToolReadinessReturnsCallerCancellation(t *testing.T) {
	ctx, cancel := context.WithCancel(context.Background())
	cancel()

	err := WaitForToolReadiness(ctx, t.TempDir(), nil)

	if !errors.Is(err, context.Canceled) {
		t.Fatalf("expected context cancellation, got %v", err)
	}
}

// Verifies that a probe sequence against a Unity project with no running server fails on both the
// execute-dynamic-code probe and the get-version probe used when that tool is not in the catalog.
func TestProbeToolReadinessSequenceFailsWithoutAServer(t *testing.T) {
	cases := map[string]string{
		"execute-dynamic-code probe": "",
		"get-version probe":          `{"tools":[{"name":"compile"}]}`,
	}
	for name, toolCache := range cases {
		t.Run(name, func(t *testing.T) {
			projectRoot := createReadinessUnityProject(t)
			if toolCache != "" {
				writeToolCache(t, projectRoot, toolCache)
			}
			if available := isExecuteDynamicCodeAvailable(projectRoot); available != (toolCache == "") {
				t.Fatalf("execute-dynamic-code availability mismatch: %v", available)
			}

			ctx, cancel := context.WithTimeout(context.Background(), ToolReadinessProbeTimeout)
			defer cancel()
			err := ProbeToolReadinessSequence(ctx, projectRoot)

			assertConnectionAttemptToProject(t, err, projectRoot)
		})
	}
}

// Verifies that the server-not-responding error carries the project's IPC endpoint when the
// directory is a Unity project.
func TestToolReadinessDoneErrorIncludesProjectEndpoint(t *testing.T) {
	projectRoot := createReadinessUnityProject(t)
	deps := toolReadinessDeps{
		findRunningUnityProcess: func(context.Context, string) (*UnityProcess, error) {
			return &UnityProcess{Pid: 123}, nil
		},
	}

	err := toolReadinessDoneErrorWithDeps(context.Background(), projectRoot, errors.New("probe failed"), deps)

	var notRespondingErr clierrors.UnityServerNotRespondingError
	if !errors.As(err, &notRespondingErr) || !strings.Contains(notRespondingErr.Endpoint, "UnityCliLoop-") {
		t.Fatalf("expected an endpoint in the not-responding error, got %#v", err)
	}
}

func createReadinessUnityProject(t *testing.T) string {
	t.Helper()
	projectRoot := t.TempDir()
	for _, directory := range []string{"Assets", "ProjectSettings"} {
		if err := os.MkdirAll(filepath.Join(projectRoot, directory), 0o755); err != nil {
			t.Fatalf("failed to create %s: %v", directory, err)
		}
	}
	return projectRoot
}

// assertConnectionAttemptToProject checks that err is a failed connection to projectRoot's own endpoint.
func assertConnectionAttemptToProject(t *testing.T, err error, projectRoot string) {
	t.Helper()
	canonicalRoot, evalErr := filepath.EvalSymlinks(projectRoot)
	if evalErr != nil {
		t.Fatalf("failed to resolve project root: %v", evalErr)
	}
	var attemptErr *unityipc.ConnectionAttemptError
	if !errors.As(err, &attemptErr) {
		t.Fatalf("expected a connection attempt error, got %v", err)
	}
	if expected := project.CreateEndpoint(canonicalRoot).Address; attemptErr.Endpoint != expected {
		t.Fatalf("connection endpoint = %q, want %q", attemptErr.Endpoint, expected)
	}
}

// Verifies a readiness wait whose Editor exited ends as soon as the exit is confirmed, instead of
// polling a server that cannot come back until the wait times out.
func TestWaitForToolReadinessStopsOnceUnityHasExited(t *testing.T) {
	clock := time.Unix(1_700_000_000, 0)
	deps := toolReadinessDeps{
		probeToolReadinessSequence: func(context.Context, string) error {
			return &unityipc.ConnectionAttemptError{Cause: syscall.ECONNREFUSED}
		},
		findRunningUnityProcess: func(context.Context, string) (*UnityProcess, error) {
			return nil, nil
		},
		// Each reading moves a full confirm interval, so the second poll can already confirm.
		now: func() time.Time {
			clock = clock.Add(unityExitConfirmInterval)
			return clock
		},
	}

	err := waitForToolReadinessWithDeps(context.Background(), t.TempDir(), time.Hour, deps)

	var notRunning clierrors.UnityNotRunningError
	if !errors.As(err, &notRunning) {
		t.Fatalf("expected UnityNotRunningError, got %v", err)
	}
}

// Verifies the public readiness wait asks the lookup its caller hands it, by the Editor its timeout error names: launch
// hands one that counts an Editor it started before that Editor is listed.
func TestWaitForToolReadinessWithTimeoutUsesTheLookupOfItsCaller(t *testing.T) {
	findEditor := func(context.Context, string) (*unityprocess.UnityProcess, error) {
		return &unityprocess.UnityProcess{Pid: 77, Batch: true, ForeignBatch: true}, nil
	}

	err := WaitForToolReadinessWithTimeout(
		context.Background(), createReadinessUnityProject(t), 50*time.Millisecond, nil, DefaultDialogLookSchedule(), findEditor)

	var notResponding clierrors.UnityServerNotRespondingError
	if !errors.As(err, &notResponding) || notResponding.ForeignBatchPid != 77 {
		t.Fatalf("err = %v, want an error naming the Editor the caller's lookup found", err)
	}
}

// Verifies the readiness wait's default lookup is the one that reports an Editor of unknown project
// instead of "none", since its exit watch concludes from "none" that Unity is not running.
func TestDefaultToolReadinessLookupDoesNotTakeAnUnidentifiedEditorAsNone(t *testing.T) {
	lookup := defaultToolReadinessDeps().findRunningUnityProcess

	if reflect.ValueOf(lookup).Pointer() != reflect.ValueOf(unityprocess.FindAnyRunningUnityProcessDefinitively).Pointer() {
		t.Fatal("the default lookup must be unityprocess.FindAnyRunningUnityProcessDefinitively")
	}
}
