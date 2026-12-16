package projectrunner

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"runtime"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// Verifies that with no pending record, compile follows the normal request path.
func TestRunCompileAttachWithoutPendingRecordUsesNormalPath(t *testing.T) {
	if runtime.GOOS == "windows" {
		t.Skip("TCP endpoint injection is only used by this non-Windows client test")
	}

	enableCliVibeLog(t)
	endpoint, serverErr := startCompileAcceptOnceServer(t)
	projectRoot := t.TempDir()
	connection := unityipc.Connection{Endpoint: endpoint, ProjectRoot: projectRoot}
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		return compileStatusResponse{
			Ready:     true,
			HasResult: true,
			Result:    json.RawMessage(`{"Success":false,"ErrorCount":1}`),
		}, nil
	})
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, map[string]any{}, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected failed compile envelope: code=%d stderr=%s", code, stderr.String())
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	if !strings.Contains(logContent, `"operation":"cli_compile_request_prepared"`) {
		t.Fatalf("normal path should prepare a compile request:\n%s", logContent)
	}
	if strings.Contains(logContent, `"operation":"cli_compile_attach_start"`) {
		t.Fatalf("attach must not run without a pending record:\n%s", logContent)
	}
	select {
	case err := <-serverErr:
		t.Fatalf("server failed: %v", err)
	default:
	}
}

// Verifies HasResult is returned even when Ready is false (editor-wide busy is unrelated).
func TestRunCompileAttachReturnsStoredResultWhenEditorNotReady(t *testing.T) {
	enableCliVibeLog(t)
	projectRoot := t.TempDir()
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     "compile_attach_busy_stored",
		TimedOutAtUtc: time.Now().UTC(),
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}

	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		return compileStatusResponse{
			Ready:       false,
			IsCompiling: true,
			HasResult:   true,
			Result:      json.RawMessage(`{"Success":false,"ErrorCount":7}`),
		}, nil
	})
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: "tcp", Address: "127.0.0.1:1"},
		ProjectRoot: projectRoot,
	}
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, map[string]any{}, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected failed compile envelope: code=%d stderr=%s", code, stderr.String())
	}
	if !strings.Contains(stdout.String(), `"ErrorCount"`) || !strings.Contains(stdout.String(), "7") {
		t.Fatalf("stored result missing from stdout: %s", stdout.String())
	}
	if _, err := os.Stat(compilePendingRecordPath(projectRoot)); !os.IsNotExist(err) {
		t.Fatalf("pending record should be cleared: %v", err)
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	if !strings.Contains(logContent, `"attach_mode":"stored_result"`) {
		t.Fatalf("stored-result attach mode missing:\n%s", logContent)
	}
	if strings.Contains(logContent, `"operation":"cli_compile_request_prepared"`) {
		t.Fatalf("stored result must not send a new compile request:\n%s", logContent)
	}
}

// Verifies an in-flight pending compile is waited on without sending a new compile request.
func TestRunCompileAttachWaitsForInFlightCompileAndClearsRecord(t *testing.T) {
	enableCliVibeLog(t)
	projectRoot := t.TempDir()
	requestID := "compile_attach_waiting"
	timedOutAt := time.Now().UTC().Add(-time.Minute)
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     requestID,
		TimedOutAtUtc: timedOutAt,
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}

	callCount := 0
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		callCount++
		if callCount == 1 {
			return compileStatusResponse{Ready: false, IsCompiling: true}, nil
		}
		return compileStatusResponse{
			Ready:     true,
			HasResult: true,
			Result:    json.RawMessage(`{"Success":false,"ErrorCount":2,"WarningCount":0}`),
		}, nil
	})
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: "tcp", Address: "127.0.0.1:1"},
		ProjectRoot: projectRoot,
	}
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, map[string]any{}, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected failed compile envelope: code=%d stderr=%s", code, stderr.String())
	}
	if !strings.Contains(stdout.String(), `"ErrorCount"`) || !strings.Contains(stdout.String(), "2") {
		t.Fatalf("attached result missing from stdout: %s", stdout.String())
	}
	if _, err := os.Stat(compilePendingRecordPath(projectRoot)); !os.IsNotExist(err) {
		t.Fatalf("pending record should be cleared after attach success: %v", err)
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	for _, expected := range []string{
		`"operation":"cli_compile_attach_start"`,
		`"operation":"cli_compile_attach_result"`,
		`"attach_mode":"waiting"`,
		`"attach_outcome":"completed"`,
	} {
		if !strings.Contains(logContent, expected) {
			t.Fatalf("attach vibe log missing %q:\n%s", expected, logContent)
		}
	}
	if strings.Contains(logContent, `"operation":"cli_compile_request_prepared"`) {
		t.Fatalf("attach wait must not send a new compile request:\n%s", logContent)
	}
}

// Verifies attachWaitForPendingCompile binds the interim reporter so stderr
// gets the progress line without injecting reportInterim on the caller.
func TestRunCompileAttachWaitReportsInterimProgressLine(t *testing.T) {
	projectRoot := t.TempDir()
	requestID := "compile_attach_interim_route"
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     requestID,
		TimedOutAtUtc: time.Now().UTC().Add(-time.Minute),
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}

	start := time.Date(2026, 8, 21, 0, 0, 0, 0, time.UTC)
	now := start
	queryCalls := 0
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		queryCalls++
		if queryCalls == 1 {
			return compileStatusResponse{Ready: false, IsCompiling: true}, nil
		}
		now = now.Add(60 * time.Second)
		return compileStatusResponse{Ready: false, IsCompiling: true}, nil
	})
	deps.now = func() time.Time { return now }
	deps.interimReportInterval = 60 * time.Second
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: "tcp", Address: "127.0.0.1:1"},
		ProjectRoot: projectRoot,
	}
	params := map[string]any{compileWaitTimeoutParam: 1}
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, params, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected attach timeout exit 1: code=%d stderr=%s", code, stderr.String())
	}
	expected := "compile: still waiting for Unity (elapsed 60s; last status: is_compiling=true, is_domain_reload_in_progress=false)."
	if !strings.Contains(stderr.String(), expected) {
		t.Fatalf("attach wait must print the interim progress line via bindCompileWaitInterimReporter:\n%s", stderr.String())
	}
}

// Verifies a completed pending compile returns the stored result without a new request.
func TestRunCompileAttachReturnsStoredResultAndClearsRecord(t *testing.T) {
	enableCliVibeLog(t)
	projectRoot := t.TempDir()
	requestID := "compile_attach_stored"
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     requestID,
		TimedOutAtUtc: time.Now().UTC(),
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}

	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		return compileStatusResponse{
			Ready:     true,
			HasResult: true,
			Result:    json.RawMessage(`{"Success":false,"ErrorCount":3}`),
		}, nil
	})
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: "tcp", Address: "127.0.0.1:1"},
		ProjectRoot: projectRoot,
	}
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, map[string]any{}, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected failed compile envelope: code=%d stderr=%s", code, stderr.String())
	}
	if !strings.Contains(stdout.String(), `"ErrorCount"`) || !strings.Contains(stdout.String(), "3") {
		t.Fatalf("stored result missing from stdout: %s", stdout.String())
	}
	if _, err := os.Stat(compilePendingRecordPath(projectRoot)); !os.IsNotExist(err) {
		t.Fatalf("pending record should be cleared: %v", err)
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	if !strings.Contains(logContent, `"attach_mode":"stored_result"`) {
		t.Fatalf("stored-result attach mode missing:\n%s", logContent)
	}
	if strings.Contains(logContent, `"operation":"cli_compile_request_prepared"`) {
		t.Fatalf("stored-result attach must not send a compile request:\n%s", logContent)
	}
}

// Verifies a successful stored result is returned as soon as it is read, with exit code 0 and
// without a post-compile warm-up.
func TestRunCompileAttachReturnsAStoredSuccessAtOnce(t *testing.T) {
	projectRoot := t.TempDir()
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     "compile_attach_stored_success",
		TimedOutAtUtc: time.Now().UTC(),
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		return compileStatusResponse{
			Ready:     true,
			HasResult: true,
			Result:    json.RawMessage(`{"Success":true,"ErrorCount":0}`),
		}, nil
	})

	assertAttachedSuccessReturnsAtOnce(t, projectRoot, deps)
}

// Verifies a successful result that an attached wait sees once the in-flight compile finishes is
// returned as soon as it arrives, with exit code 0 and without a post-compile warm-up.
func TestRunCompileAttachReturnsAWaitedSuccessAtOnce(t *testing.T) {
	projectRoot := t.TempDir()
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     "compile_attach_waited_success",
		TimedOutAtUtc: time.Now().UTC().Add(-time.Minute),
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}
	callCount := 0
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		callCount++
		if callCount == 1 {
			return compileStatusResponse{Ready: false, IsCompiling: true}, nil
		}
		return compileStatusResponse{
			Ready:     true,
			HasResult: true,
			Result:    json.RawMessage(`{"Success":true,"ErrorCount":0}`),
		}, nil
	})

	assertAttachedSuccessReturnsAtOnce(t, projectRoot, deps)
}

// assertAttachedSuccessReturnsAtOnce runs compile against a pending record whose result is a
// success and checks the result is written to stdout with exit code 0 well within the time a
// readiness probe would take.
func assertAttachedSuccessReturnsAtOnce(t *testing.T, projectRoot string, deps compileWaitDeps) {
	t.Helper()
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: "tcp", Address: "127.0.0.1:1"},
		ProjectRoot: projectRoot,
	}
	var stdout, stderr bytes.Buffer
	startedAt := time.Now()

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, map[string]any{}, &stdout, &stderr, deps)

	// Why a time limit: the post-compile warm-up this command no longer runs would wait 180 s for a
	// readiness a temp project never reaches.
	if elapsed := time.Since(startedAt); elapsed >= 30*time.Second {
		t.Fatalf("compile took %s after a successful answer, want under 30s", elapsed)
	}
	if code != 0 {
		t.Fatalf("exit code = %d, want 0\nstderr:\n%s", code, stderr.String())
	}
	if !strings.Contains(stdout.String(), `"Success": true`) && !strings.Contains(stdout.String(), `"Success":true`) {
		t.Fatalf("the successful result missing from stdout: %s", stdout.String())
	}
	if strings.Contains(stderr.String(), "warning") {
		t.Fatalf("a successful compile must not warn:\n%s", stderr.String())
	}
}

// Verifies ForceRecompile clears the pending record and starts a new compile.
func TestRunCompileAttachForceRecompileClearsRecordAndStartsNewCompile(t *testing.T) {
	if runtime.GOOS == "windows" {
		t.Skip("TCP endpoint injection is only used by this non-Windows client test")
	}

	enableCliVibeLog(t)
	endpoint, serverErr := startCompileAcceptOnceServer(t)
	projectRoot := t.TempDir()
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     "compile_attach_force",
		TimedOutAtUtc: time.Now().UTC(),
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}

	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		return compileStatusResponse{
			Ready:     true,
			HasResult: true,
			Result:    json.RawMessage(`{"Success":false,"ErrorCount":9}`),
		}, nil
	})
	connection := unityipc.Connection{Endpoint: endpoint, ProjectRoot: projectRoot}
	params := map[string]any{compileForceParam: true}
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, params, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected failed compile envelope: code=%d stderr=%s", code, stderr.String())
	}
	if _, err := os.Stat(compilePendingRecordPath(projectRoot)); !os.IsNotExist(err) {
		t.Fatalf("pending record should be cleared before forced recompile: %v", err)
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	if !strings.Contains(logContent, `"operation":"cli_compile_request_prepared"`) {
		t.Fatalf("force recompile should send a new compile request:\n%s", logContent)
	}
	if strings.Contains(logContent, `"operation":"cli_compile_attach_start"`) {
		t.Fatalf("force recompile should not return via attach:\n%s", logContent)
	}
	select {
	case err := <-serverErr:
		t.Fatalf("server failed: %v", err)
	default:
	}
}

// Verifies Ready-without-result clears the pending record and starts a new compile.
func TestRunCompileAttachReadyWithoutResultClearsRecordAndStartsNewCompile(t *testing.T) {
	if runtime.GOOS == "windows" {
		t.Skip("TCP endpoint injection is only used by this non-Windows client test")
	}

	enableCliVibeLog(t)
	endpoint, serverErr := startCompileAcceptOnceServer(t)
	projectRoot := t.TempDir()
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     "compile_attach_missing_result",
		TimedOutAtUtc: time.Now().UTC(),
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}

	callCount := 0
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		callCount++
		if callCount == 1 {
			return compileStatusResponse{Ready: true, HasResult: false}, nil
		}
		return compileStatusResponse{
			Ready:     true,
			HasResult: true,
			Result:    json.RawMessage(`{"Success":false,"ErrorCount":4}`),
		}, nil
	})
	connection := unityipc.Connection{Endpoint: endpoint, ProjectRoot: projectRoot}
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, map[string]any{}, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected failed compile envelope: code=%d stderr=%s", code, stderr.String())
	}
	if _, err := os.Stat(compilePendingRecordPath(projectRoot)); !os.IsNotExist(err) {
		t.Fatalf("pending record should be cleared when stored result is gone: %v", err)
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	if !strings.Contains(logContent, `"operation":"cli_compile_request_prepared"`) {
		t.Fatalf("missing stored result should fall through to a new compile:\n%s", logContent)
	}
	if strings.Contains(logContent, `"operation":"cli_compile_attach_start"`) {
		t.Fatalf("missing stored result should not attach:\n%s", logContent)
	}
	select {
	case err := <-serverErr:
		t.Fatalf("server failed: %v", err)
	default:
	}
}

// Verifies an attach wait that times out again keeps the original pending record untouched,
// and reports remaining retention from the first TimedOutAtUtc (not TTL minus this wait).
func TestRunCompileAttachRetimesOutPreservesPendingRecord(t *testing.T) {
	enableCliVibeLog(t)
	projectRoot := t.TempDir()
	requestID := "compile_attach_retimeout"
	// Why 15m ago: a 1s attach wait would overstate "roughly 19 more minutes" if NextActions
	// used (TTL - waitTimeout). Wall-clock remaining is ~5 minutes (stable against minute floor).
	timedOutAt := time.Now().UTC().Add(-15 * time.Minute)
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     requestID,
		TimedOutAtUtc: timedOutAt,
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}

	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		return compileStatusResponse{Ready: false, IsCompiling: true}, nil
	})
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: "tcp", Address: "127.0.0.1:1"},
		ProjectRoot: projectRoot,
	}
	params := map[string]any{compileWaitTimeoutParam: 1}
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, params, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected timeout exit 1: code=%d stderr=%s", code, stderr.String())
	}
	if !strings.Contains(stderr.String(), "Compile status wait timed out after 1000ms") {
		t.Fatalf("reattach timeout message mismatch: %s", stderr.String())
	}
	assertCompileWaitTimeoutEnvelopeDetails(t, stderr.Bytes(), true)
	if strings.Contains(stderr.String(), "roughly 19 more minutes") {
		t.Fatalf("attach re-timeout must not overstate retention from this wait: %s", stderr.String())
	}
	if !strings.Contains(stderr.String(), "roughly 5 more minutes") &&
		!strings.Contains(stderr.String(), "roughly 4 more minutes") {
		t.Fatalf("attach re-timeout should report ~5 minutes left from first timeout: %s", stderr.String())
	}

	got, ok := readCompilePendingRecord(projectRoot)
	if !ok {
		t.Fatal("pending record must be preserved after attach timeout")
	}
	if got.RequestID != requestID || !got.TimedOutAtUtc.Equal(timedOutAt) {
		t.Fatalf("pending record mutated on re-timeout: %#v", got)
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	if !strings.Contains(logContent, `"attach_outcome":"timeout"`) {
		t.Fatalf("attach timeout outcome missing:\n%s", logContent)
	}
}

// Verifies probe failures keep the pending record and fall through to a new compile.
func TestRunCompileAttachProbeFailureKeepsRecordAndStartsNewCompile(t *testing.T) {
	if runtime.GOOS == "windows" {
		t.Skip("TCP endpoint injection is only used by this non-Windows client test")
	}

	enableCliVibeLog(t)
	endpoint, serverErr := startCompileAcceptOnceServer(t)
	projectRoot := t.TempDir()
	requestID := "compile_attach_probe_fail"
	timedOutAt := time.Now().UTC().Add(-time.Minute)
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     requestID,
		TimedOutAtUtc: timedOutAt,
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}

	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		return compileStatusResponse{}, fmt.Errorf("probe unavailable")
	})
	connection := unityipc.Connection{Endpoint: endpoint, ProjectRoot: projectRoot}
	var stdout, stderr bytes.Buffer

	// After probe failure, normal path queries status again with the new request id.
	// Replace deps so probe fails, then normal wait succeeds via a second deps wrapper.
	queryCalls := 0
	deps.queryCompileStatus = func(ctx context.Context, connection unityipc.Connection, id string) (compileStatusResponse, error) {
		queryCalls++
		if id == requestID {
			return compileStatusResponse{}, fmt.Errorf("probe unavailable")
		}
		return compileStatusResponse{
			Ready:     true,
			HasResult: true,
			Result:    json.RawMessage(`{"Success":false,"ErrorCount":5}`),
		}, nil
	}

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, map[string]any{}, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected failed compile envelope: code=%d stderr=%s", code, stderr.String())
	}
	got, ok := readCompilePendingRecord(projectRoot)
	if !ok {
		t.Fatal("pending record must remain after probe failure")
	}
	if got.RequestID != requestID || !got.TimedOutAtUtc.Equal(timedOutAt) {
		t.Fatalf("pending record mutated after probe failure: %#v", got)
	}
	if queryCalls < 2 {
		t.Fatalf("expected probe retries then normal status query, got %d calls", queryCalls)
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	if !strings.Contains(logContent, `"operation":"cli_compile_request_prepared"`) {
		t.Fatalf("probe failure should fall through to a new compile:\n%s", logContent)
	}
	if strings.Contains(logContent, `"operation":"cli_compile_attach_start"`) {
		t.Fatalf("failed probe must not attach:\n%s", logContent)
	}
	select {
	case err := <-serverErr:
		t.Fatalf("server failed: %v", err)
	default:
	}
}

// Verifies three consecutive Ready&&!HasResult observations abandon attach without waiting out the deadline.
func TestRunCompileAttachDisappearedResultFallsThroughQuickly(t *testing.T) {
	if runtime.GOOS == "windows" {
		t.Skip("TCP endpoint injection is only used by this non-Windows client test")
	}

	enableCliVibeLog(t)
	endpoint, serverErr := startCompileAcceptOnceServer(t)
	projectRoot := t.TempDir()
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     "compile_attach_disappeared",
		TimedOutAtUtc: time.Now().UTC(),
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}

	callCount := 0
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		callCount++
		if callCount == 1 {
			// Probe: editor busy with unrelated work, no stored result for this RequestId.
			return compileStatusResponse{Ready: false, IsCompiling: true, HasResult: false}, nil
		}
		if callCount <= 1+compileAttachMissingResultStreak {
			return compileStatusResponse{Ready: true, HasResult: false}, nil
		}
		return compileStatusResponse{
			Ready:     true,
			HasResult: true,
			Result:    json.RawMessage(`{"Success":false,"ErrorCount":8}`),
		}, nil
	})
	connection := unityipc.Connection{Endpoint: endpoint, ProjectRoot: projectRoot}
	params := map[string]any{compileWaitTimeoutParam: 600}
	var stdout, stderr bytes.Buffer

	startedAt := time.Now()
	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, params, &stdout, &stderr, deps)
	elapsed := time.Since(startedAt)
	if code != 1 {
		t.Fatalf("expected failed compile envelope: code=%d stderr=%s", code, stderr.String())
	}
	if elapsed > 2*time.Second {
		t.Fatalf("disappearance should not wait for the configured timeout: elapsed=%v", elapsed)
	}
	if _, err := os.Stat(compilePendingRecordPath(projectRoot)); !os.IsNotExist(err) {
		t.Fatalf("disappeared attach should clear the pending record: %v", err)
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	if !strings.Contains(logContent, `"attach_outcome":"disappeared"`) {
		t.Fatalf("disappeared attach outcome missing:\n%s", logContent)
	}
	if !strings.Contains(logContent, `"operation":"cli_compile_request_prepared"`) {
		t.Fatalf("disappearance should fall through to a new compile:\n%s", logContent)
	}
	select {
	case err := <-serverErr:
		t.Fatalf("server failed: %v", err)
	default:
	}
}

// Verifies a single Ready&&!HasResult sample does not abort attach (completion/store race).
func TestRunCompileAttachToleratesTransientReadyWithoutResult(t *testing.T) {
	enableCliVibeLog(t)
	projectRoot := t.TempDir()
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     "compile_attach_transient_ready",
		TimedOutAtUtc: time.Now().UTC(),
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}

	callCount := 0
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		callCount++
		switch callCount {
		case 1:
			return compileStatusResponse{Ready: false, IsCompiling: true}, nil
		case 2:
			return compileStatusResponse{Ready: true, HasResult: false}, nil
		default:
			return compileStatusResponse{
				Ready:     true,
				HasResult: true,
				Result:    json.RawMessage(`{"Success":false,"ErrorCount":6}`),
			}, nil
		}
	})
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: "tcp", Address: "127.0.0.1:1"},
		ProjectRoot: projectRoot,
	}
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, map[string]any{}, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected failed compile envelope: code=%d stderr=%s", code, stderr.String())
	}
	if !strings.Contains(stdout.String(), `"ErrorCount"`) || !strings.Contains(stdout.String(), "6") {
		t.Fatalf("attach should continue after one Ready&&!HasResult sample: %s", stdout.String())
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	if strings.Contains(logContent, `"attach_outcome":"disappeared"`) {
		t.Fatalf("one Ready&&!HasResult sample must not count as disappearance:\n%s", logContent)
	}
	if !strings.Contains(logContent, `"attach_outcome":"completed"`) {
		t.Fatalf("attach should complete after the stored result appears:\n%s", logContent)
	}
}

// Verifies ForceRecompile during attach wait warns and does not start a forced recompile.
func TestRunCompileAttachWarnsWhenForceRecompileIgnoredDuringWait(t *testing.T) {
	enableCliVibeLog(t)
	projectRoot := t.TempDir()
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     "compile_attach_force_warn",
		TimedOutAtUtc: time.Now().UTC(),
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}

	callCount := 0
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		callCount++
		if callCount == 1 {
			return compileStatusResponse{Ready: false, IsCompiling: true}, nil
		}
		return compileStatusResponse{
			Ready:     true,
			HasResult: true,
			Result:    json.RawMessage(`{"Success":false,"ErrorCount":11}`),
		}, nil
	})
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: "tcp", Address: "127.0.0.1:1"},
		ProjectRoot: projectRoot,
	}
	params := map[string]any{compileForceParam: true}
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, params, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected failed compile envelope: code=%d stderr=%s", code, stderr.String())
	}
	if !strings.Contains(stderr.String(), "--force-recompile is not applied") {
		t.Fatalf("expected force-recompile ignored warning: %s", stderr.String())
	}
	if !strings.Contains(stdout.String(), `"ErrorCount"`) || !strings.Contains(stdout.String(), "11") {
		t.Fatalf("attach should still return the in-flight result: %s", stdout.String())
	}
	assertResultWarning(t, stdout.Bytes(), expectedEarlierCompileResultWarning)
	logContent := readOnlyCliVibeLog(t, projectRoot)
	if strings.Contains(logContent, `"operation":"cli_compile_request_prepared"`) {
		t.Fatalf("force during attach wait must not send a new compile request:\n%s", logContent)
	}
}

// Verifies COMPILE_WAIT_TIMEOUT persistence writes a pending record for later attach.
func TestRunCompileTimeoutWritesPendingRecord(t *testing.T) {
	if runtime.GOOS == "windows" {
		t.Skip("TCP endpoint injection is only used by this non-Windows client test")
	}

	endpoint, serverErr := startCompileAcceptOnceServer(t)
	projectRoot := t.TempDir()
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		return compileStatusResponse{Ready: false, IsCompiling: true}, nil
	})
	connection := unityipc.Connection{Endpoint: endpoint, ProjectRoot: projectRoot}
	params := map[string]any{compileWaitTimeoutParam: 1}
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(context.Background(), connection, params, &stdout, &stderr, deps)
	if code != 1 {
		t.Fatalf("expected timeout exit 1: code=%d stderr=%s", code, stderr.String())
	}
	got, ok := readCompilePendingRecord(projectRoot)
	if !ok {
		t.Fatal("timeout should persist a pending compile record")
	}
	if got.RequestID == "" || got.TimedOutAtUtc.IsZero() {
		t.Fatalf("pending record incomplete: %#v", got)
	}
	select {
	case err := <-serverErr:
		t.Fatalf("server failed: %v", err)
	default:
	}
}

// Verifies the pending-compile probe stops retrying and returns the context error when the
// context ends between failed queries, instead of waiting out the probe window.
func TestProbePendingCompileStatusReturnsContextErrorBetweenRetries(t *testing.T) {
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	queries := 0
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		queries++
		cancel()
		return compileStatusResponse{}, io.ErrUnexpectedEOF
	})
	deps.attachProbeTimeout = time.Minute
	deps.attachProbeInterval = time.Minute

	_, err := probePendingCompileStatus(ctx, unityipc.Connection{ProjectRoot: t.TempDir()}, "compile_probe_cancel", deps)

	if !errors.Is(err, context.Canceled) {
		t.Fatalf("err = %v, want context.Canceled", err)
	}
	if queries != 1 {
		t.Fatalf("queries = %d, want 1", queries)
	}
}

// Verifies a reattach wait that ends with the caller's context reports the cancellation, keeps the
// pending record for a later retry, and never sends a fresh compile.
func TestRunCompileAttachReportsCancellationDuringWait(t *testing.T) {
	projectRoot := t.TempDir()
	if err := writeCompilePendingRecord(projectRoot, compilePendingRecord{
		RequestID:     "compile_attach_cancel",
		TimedOutAtUtc: time.Now().UTC(),
	}); err != nil {
		t.Fatalf("write pending record failed: %v", err)
	}
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	queries := 0
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		queries++
		if queries > 1 {
			cancel()
		}
		return compileStatusResponse{IsCompiling: true}, nil
	})
	deps.sendCompile = func(context.Context, unityipc.Connection, string, map[string]any, unityipc.ProgressFunc, time.Duration) (unityipc.UnitySendOutcome, error) {
		t.Fatal("a fresh compile must not be sent while reattaching")
		return unityipc.UnitySendOutcome{}, nil
	}
	var stdout, stderr bytes.Buffer

	code := runCompileWithDomainReloadWaitWithDeps(ctx, unreachableConnection(projectRoot), map[string]any{}, &stdout, &stderr, deps)

	if code != 1 || stdout.Len() != 0 {
		t.Fatalf("code=%d stdout=%q stderr=%s", code, stdout.String(), stderr.String())
	}
	if !strings.Contains(stderr.String(), "INTERRUPTED") {
		t.Fatalf("stderr must report the cancellation:\n%s", stderr.String())
	}
	if _, err := os.Stat(compilePendingRecordPath(projectRoot)); err != nil {
		t.Fatalf("pending record must survive a cancelled reattach: %v", err)
	}
}

// Verifies a successful compile answer becomes the command's result as it is, with exit code 0
// and no warning.
func TestCompleteCompileResultReturnsTheAnswerAsIs(t *testing.T) {
	var stderr bytes.Buffer
	result := json.RawMessage(`{"Success":true,"ErrorCount":0}`)

	execution := completeCompileResult(
		result,
		&stderr,
		clicore.NewToolSpinner(&stderr, clicore.CompileCommandName),
		time.Now(),
		unityipc.UnitySendOutcome{},
	)

	if execution.exitCode != 0 || string(execution.result) != string(result) {
		t.Fatalf("unexpected execution: %#v", execution)
	}
	if strings.Contains(stderr.String(), "warning") {
		t.Fatalf("a successful compile must not warn:\n%s", stderr.String())
	}
}

// Verifies a pending record that cannot be written produces a warning instead of failing silently.
func TestPersistCompilePendingRecordOrWarnReportsWriteFailure(t *testing.T) {
	projectRoot := t.TempDir()
	writeTestFile(t, filepath.Join(projectRoot, ".uloop"), "not a directory")
	var stderr bytes.Buffer

	persistCompilePendingRecordOrWarn(projectRoot, "compile_persist_fail", &stderr)

	if !strings.Contains(stderr.String(), "warning: failed to persist pending compile request for retry attach: mkdir ") {
		t.Fatalf("stderr must warn about the failed write:\n%s", stderr.String())
	}
}

// Verifies an attach wait whose timeout has already passed still asks Unity once and returns that status.
func TestWaitForAttachedCompileCompletionQueriesOnceWhenTimeoutAlreadyPassed(t *testing.T) {
	connection := compileWaitTestConnection(t)
	queries := 0
	deps := compileWaitTestDeps(func(context.Context, unityipc.Connection, string) (compileStatusResponse, error) {
		queries++
		return compileStatusResponse{Ready: false, IsCompiling: true}, nil
	})

	_, outcome, lastStatus, err := waitForAttachedCompileCompletion(context.Background(), compileCompletionOptions{
		connection:   connection,
		requestID:    "compile_attach_expired_wait",
		timeout:      time.Nanosecond,
		pollInterval: 5 * time.Millisecond,
	}, deps)
	if err != nil {
		t.Fatalf("waitForAttachedCompileCompletion failed: %v", err)
	}
	if outcome != attachWaitTimedOut {
		t.Fatalf("expected attach timeout: %v", outcome)
	}
	if queries != 1 {
		t.Fatalf("expected exactly one status query, got %d", queries)
	}
	if lastStatus == nil || !lastStatus.IsCompiling {
		t.Fatalf("expected the observed compiling status, got %#v", lastStatus)
	}
}
