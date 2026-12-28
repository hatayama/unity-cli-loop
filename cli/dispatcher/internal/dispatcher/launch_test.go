package dispatcher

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
	"slices"
	"strings"
	"testing"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/vibelog"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

func TestParseLaunchOptionsSupportsCoreFlags(t *testing.T) {
	// Verifies launch parses every supported core flag without dropping the project path.
	options, err := parseLaunchOptions(
		[]string{
			"--restart",
			"--delete-recovery",
			"--editor-version", "6000.0.0f1",
			"--platform", "Android",
			"--max-depth", "-1",
			"/tmp/project",
		},
		"",
	)
	if err != nil {
		t.Fatalf("parseLaunchOptions failed: %v", err)
	}

	if !options.restart {
		t.Fatal("restart flag was not parsed")
	}
	if !options.deleteRecovery {
		t.Fatal("delete recovery flag was not parsed")
	}
	if options.editorVersion != "6000.0.0f1" {
		t.Fatalf("editor version mismatch: %s", options.editorVersion)
	}
	if options.platform != "Android" {
		t.Fatalf("platform mismatch: %s", options.platform)
	}
	if options.maxDepth != -1 {
		t.Fatalf("max depth mismatch: %d", options.maxDepth)
	}
	if options.projectPath != "/tmp/project" {
		t.Fatalf("project path mismatch: %s", options.projectPath)
	}
}

func TestParseLaunchOptionsRejectsRemovedIgnoreCompilerErrorsFlags(t *testing.T) {
	// Verifies removed compiler-error ignore flags no longer remain in the launch API.
	for _, arg := range []string{"-i", "--ignore-compiler-errors"} {
		_, err := parseLaunchOptions([]string{arg}, "")
		if err == nil {
			t.Fatalf("expected removed ignore compiler errors flag error for %s", arg)
		}

		var argErr *clierrors.ArgumentError
		if !errors.As(err, &argErr) {
			t.Fatalf("expected argumentError for %s, got %T", arg, err)
		}
		if argErr.Option != arg {
			t.Fatalf("option mismatch for %s: %s", arg, argErr.Option)
		}
	}
}

func TestBuildUnityLaunchArgsMarksLaunchAsUloopStarted(t *testing.T) {
	// Verifies a launch ends with the marker that identifies a uloop-started Editor, and no compiler-error switch.
	args := buildUnityLaunchArgs(
		"/tmp/project",
		launchOptions{platform: "Android"},
	)
	expectedArgs := []string{
		"-projectPath",
		"/tmp/project",
		"-buildTarget",
		"Android",
		"-launchedByUloop",
	}

	if !slices.Equal(args, expectedArgs) {
		t.Fatalf("Unity launch args mismatch: got %#v want %#v", args, expectedArgs)
	}
}

func TestBuildUnityLaunchArgsMarksRestartAsUloopStarted(t *testing.T) {
	// Verifies a restarted Editor carries the same uloop-started marker as a fresh launch.
	args := buildUnityLaunchArgs(
		"/tmp/project",
		launchOptions{restart: true},
	)
	expectedArgs := []string{
		"-projectPath",
		"/tmp/project",
		"-launchedByUloop",
	}

	if !slices.Equal(args, expectedArgs) {
		t.Fatalf("Unity launch args mismatch: got %#v want %#v", args, expectedArgs)
	}
}

func TestParseLaunchOptionsSupportsEditorVersionEqualsValue(t *testing.T) {
	// Verifies --editor-version=value matches Unity CLI's value form.
	options, err := parseLaunchOptions([]string{"--editor-version=6000.0.1f1", "/tmp/project"}, "")
	if err != nil {
		t.Fatalf("parseLaunchOptions failed: %v", err)
	}

	if options.editorVersion != "6000.0.1f1" {
		t.Fatalf("editor version mismatch: %s", options.editorVersion)
	}
}

func TestParseLaunchOptionsRejectsEmptyEditorVersionEqualsValue(t *testing.T) {
	// Verifies --editor-version= cannot silently fall back to ProjectVersion.txt.
	_, err := parseLaunchOptions([]string{"--editor-version="}, "")

	if err == nil {
		t.Fatal("expected empty editor version value error")
	}
}

func TestParseLaunchOptionsRejectsMissingEditorVersionValue(t *testing.T) {
	// Verifies --editor-version requires an explicit Editor version.
	_, err := parseLaunchOptions([]string{"--editor-version"}, "")

	if err == nil {
		t.Fatal("expected missing editor version value error")
	}
}

func TestResolveLaunchEditorVersionUsesOptionBeforeProjectVersion(t *testing.T) {
	// Verifies --editor-version does not require or mutate ProjectVersion.txt.
	projectRoot := createLaunchTestProject(t)

	version, err := resolveLaunchEditorVersion(projectRoot, launchOptions{editorVersion: "6000.0.2f1"})
	if err != nil {
		t.Fatalf("resolveLaunchEditorVersion failed: %v", err)
	}
	if version != "6000.0.2f1" {
		t.Fatalf("editor version mismatch: %s", version)
	}
}

func TestParseLaunchOptionsRejectsUnityHubRegistration(t *testing.T) {
	_, err := parseLaunchOptions([]string{"--add-unity-hub"}, "")
	if err == nil {
		t.Fatal("expected Unity Hub registration option error")
	}
}

func TestParseLaunchOptionsRejectsUnityHubRegistrationEqualsValues(t *testing.T) {
	// Verifies deprecated Unity Hub flags keep launch-specific guidance in --flag=value form.
	for _, arg := range []string{"--add-unity-hub=true", "--favorite=true", "--unity-hub-entry=sample"} {
		_, err := parseLaunchOptions([]string{arg}, "")
		if err == nil {
			t.Fatalf("expected Unity Hub registration option error for %s", arg)
		}

		var argErr *clierrors.ArgumentError
		if !errors.As(err, &argErr) {
			t.Fatalf("expected argumentError for %s, got %T", arg, err)
		}
		if argErr.Message != "Native launch does not support Unity Hub registration options." {
			t.Fatalf("message mismatch for %s: %s", arg, argErr.Message)
		}
	}
}

func TestParseLaunchOptionsRejectsMaxDepthBelowUnlimitedSentinel(t *testing.T) {
	// Verifies --max-depth only accepts -1 as the unlimited sentinel.
	_, err := parseLaunchOptions([]string{"--max-depth", "-2"}, "")

	if err == nil {
		t.Fatal("expected invalid max-depth error")
	}

	var argErr *clierrors.ArgumentError
	if !errors.As(err, &argErr) {
		t.Fatalf("expected argumentError, got %T", err)
	}
	if argErr.ExpectedType != "integer >= -1" {
		t.Fatalf("expectedType mismatch: %s", argErr.ExpectedType)
	}
}

func TestParseLaunchOptionsRejectsEmptyPlatformEqualsValue(t *testing.T) {
	// Verifies --platform= cannot silently drop the requested build target.
	_, err := parseLaunchOptions([]string{"--platform="}, "")

	if err == nil {
		t.Fatal("expected empty platform value error")
	}
}

func TestApplyLaunchOptionCharacterizesTokenDispatch(t *testing.T) {
	// Characterizes applyLaunchOption token families so extract-method refactors cannot change recognition or rejection.
	testCases := []struct {
		name     string
		args     []string
		seed     launchOptions
		want     launchOptions
		wantNext int
		wantErr  string
	}{
		{name: "short restart", args: []string{"-r"}, want: launchOptions{restart: true}},
		{name: "long restart", args: []string{"--restart"}, want: launchOptions{restart: true}},
		{name: "short quit", args: []string{"-q"}, want: launchOptions{quit: true}},
		{name: "long quit", args: []string{"--quit"}, want: launchOptions{quit: true}},
		{name: "short delete recovery", args: []string{"-d"}, want: launchOptions{deleteRecovery: true}},
		{name: "long delete recovery", args: []string{"--delete-recovery"}, want: launchOptions{deleteRecovery: true}},
		{
			name:     "editor version equals",
			args:     []string{"--editor-version=6000.0.0f1"},
			want:     launchOptions{editorVersion: "6000.0.0f1"},
			wantNext: 0,
		},
		{
			name:     "editor version separate",
			args:     []string{"--editor-version", "6000.0.0f1"},
			want:     launchOptions{editorVersion: "6000.0.0f1"},
			wantNext: 1,
		},
		{
			name:     "short platform",
			args:     []string{"-p", "Android"},
			want:     launchOptions{platform: "Android"},
			wantNext: 1,
		},
		{
			name:     "max depth equals",
			args:     []string{"--max-depth=-1"},
			want:     launchOptions{maxDepth: -1},
			wantNext: 0,
		},
		{
			name:     "project path",
			args:     []string{"/tmp/project"},
			want:     launchOptions{projectPath: "/tmp/project"},
			wantNext: 0,
		},
		{
			name:    "hub option",
			args:    []string{"--add-unity-hub"},
			wantErr: "Native launch does not support Unity Hub registration options.",
		},
		{
			name:    "unknown option",
			args:    []string{"--bogus"},
			wantErr: "Unknown launch option: --bogus",
		},
		{
			name:    "extra project path",
			args:    []string{"/tmp/other"},
			seed:    launchOptions{projectPath: "/tmp/first"},
			wantErr: "Unexpected extra launch argument: /tmp/other",
		},
	}

	for _, testCase := range testCases {
		t.Run(testCase.name, func(t *testing.T) {
			options := testCase.seed
			next, err := applyLaunchOption(&options, testCase.args, 0)
			if testCase.wantErr != "" {
				if err == nil {
					t.Fatal("expected applyLaunchOption error")
				}
				if err.Error() != testCase.wantErr {
					t.Fatalf("error = %q, want %q", err.Error(), testCase.wantErr)
				}
				return
			}
			if err != nil {
				t.Fatalf("applyLaunchOption failed: %v", err)
			}
			if next != testCase.wantNext {
				t.Fatalf("next index = %d, want %d", next, testCase.wantNext)
			}
			if options != testCase.want {
				t.Fatalf("options = %#v, want %#v", options, testCase.want)
			}
		})
	}
}

func TestReadUnityEditorVersion(t *testing.T) {
	projectRoot := createLaunchTestProject(t)
	projectSettings := filepath.Join(projectRoot, "ProjectSettings")
	if err := os.WriteFile(
		filepath.Join(projectSettings, "ProjectVersion.txt"),
		[]byte("m_EditorVersion: 6000.0.1f1\n"),
		0o644,
	); err != nil {
		t.Fatalf("failed to write ProjectVersion.txt: %v", err)
	}

	version, err := readUnityEditorVersion(projectRoot)
	if err != nil {
		t.Fatalf("readUnityEditorVersion failed: %v", err)
	}
	if version != "6000.0.1f1" {
		t.Fatalf("version mismatch: %s", version)
	}
}

func TestResolveLaunchProjectRootAcceptsUnityProjectWithoutUloopSettings(t *testing.T) {
	projectRoot := createLaunchTestProject(t)

	resolved, err := resolveLaunchProjectRoot(projectRoot, launchOptions{})
	if err != nil {
		t.Fatalf("resolveLaunchProjectRoot failed: %v", err)
	}
	if resolved != projectRoot {
		t.Fatalf("project root mismatch: %s", resolved)
	}
}

// Verifies quit reports that no Unity is running instead of launching one.
func TestRunLaunchQuitDoesNotLaunchWhenUnityIsNotRunning(t *testing.T) {
	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer
	// The real process lookup starts PowerShell on Windows, whose cold start on CI
	// runners exceeds the lookup timeout often enough to fail this test for a
	// reason unrelated to the quit branch it covers.
	deps := defaultLaunchDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) { return nil, nil }
	deps.findRunningUnityProcessDefinitively = deps.findRunningUnityProcess

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{quit: true, projectPath: projectRoot},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
	}
	if !strings.Contains(stdout.String(), launchNoProcessMessage) {
		t.Fatalf("stdout mismatch: %s", stdout.String())
	}
}

func TestRunLaunchWritesReadyResponseAfterToolReadiness(t *testing.T) {
	// Verifies launch reports an explicit ready payload after Unity accepts tool requests.
	deps := defaultLaunchDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return nil, nil
	}
	fakeUnityPath := fakeUnityExecutablePath(t)
	deps.resolveUnityExecutablePath = func(string) (string, error) {
		return fakeUnityPath, nil
	}
	deps.waitForUnityStartupMarker = func(context.Context, string, time.Duration, time.Duration) error {
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		return nil
	}
	deps.focusUnityProcess = func(context.Context, int) error {
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, editorVersion: "6000.0.0f1"},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
	}
	output := stdout.String()
	for _, expected := range []string{
		"Waiting for Unity CLI Loop server readiness...",
		`"Success":true`,
		`"Ready":true`,
		`"ServerReady":true`,
		`"ProjectIpcReady":true`,
		`"Message":"Unity CLI Loop is ready."`,
	} {
		if !strings.Contains(output, expected) {
			t.Fatalf("launch output missing %q:\n%s", expected, output)
		}
	}
}

// Verifies a V2 fresh launch waits for the lockfile and V2 server readiness, never the V3 named pipe.
func TestRunLaunchForV2ProjectWaitsForLockfileAndServerReady(t *testing.T) {
	projectRoot := createLaunchTestProject(t)
	writeV2PackageManifest(t, projectRoot)
	writeV2PackageCachePackageJSON(t, projectRoot, "abc123", "2.2.0")
	deps := defaultLaunchDeps()
	lockfileWaited := false
	v2ServerWaited := false
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) { return nil, nil }
	deps.resolveUnityExecutablePath = func(string) (string, error) { return fakeUnityExecutablePath(t), nil }
	deps.focusUnityProcess = func(context.Context, int) error { return nil }
	deps.waitForFreshUnityLockfile = func(context.Context, string, time.Time, time.Duration, time.Duration) error {
		lockfileWaited = true
		return nil
	}
	deps.waitForV2ServerReady = func(context.Context, string, string, *clicore.DialogLookout, time.Duration, time.Duration) error {
		v2ServerWaited = true
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		t.Fatal("V2 launch must not wait for the V3 server")
		return nil
	}

	var stdout bytes.Buffer
	code := runLaunchWithDeps(context.Background(), launchOptions{projectPath: projectRoot, editorVersion: "6000.0.0f1"}, projectRoot, &stdout, io.Discard, deps)
	if code != 0 {
		t.Fatalf("V2 launch exit code = %d", code)
	}
	if !lockfileWaited || !v2ServerWaited {
		t.Fatalf("V2 launch waits mismatch: lockfile=%v server=%v", lockfileWaited, v2ServerWaited)
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if !response.Success || !response.Ready || !response.ServerReady || response.ProjectIpcReady {
		t.Fatalf("V2 launch readiness flags = %#v", response)
	}
	if !strings.Contains(response.Message, "V2 uloop server is ready") {
		t.Fatalf("V2 launch message = %q", response.Message)
	}
}

// Verifies V2 fresh launch focuses the Editor before the server probe, and continues when focus fails.
func TestRunLaunchForV2ProjectFocusesEditorBeforeServerProbe(t *testing.T) {
	projectRoot := createLaunchTestProject(t)
	writeV2PackageManifest(t, projectRoot)
	writeV2PackageCachePackageJSON(t, projectRoot, "abc123", "2.2.0")
	deps := defaultLaunchDeps()
	var callOrder []string
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) { return nil, nil }
	deps.resolveUnityExecutablePath = func(string) (string, error) { return fakeUnityExecutablePath(t), nil }
	deps.waitForFreshUnityLockfile = func(context.Context, string, time.Time, time.Duration, time.Duration) error {
		callOrder = append(callOrder, "lockfile")
		return nil
	}
	deps.focusUnityProcess = func(context.Context, int) error {
		callOrder = append(callOrder, "focus")
		return errors.New("focus failed for test")
	}
	deps.waitForV2ServerReady = func(context.Context, string, string, *clicore.DialogLookout, time.Duration, time.Duration) error {
		callOrder = append(callOrder, "probe")
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		t.Fatal("V2 launch must not wait for the V3 server")
		return nil
	}

	var stdout bytes.Buffer
	code := runLaunchWithDeps(context.Background(), launchOptions{projectPath: projectRoot, editorVersion: "6000.0.0f1"}, projectRoot, &stdout, io.Discard, deps)
	if code != 0 {
		t.Fatalf("V2 launch exit code = %d", code)
	}
	expectedOrder := []string{"lockfile", "focus", "probe"}
	if !slices.Equal(callOrder, expectedOrder) {
		t.Fatalf("call order = %v, want %v", callOrder, expectedOrder)
	}
}

// Verifies an already-running V2 Editor probes with previousServerSessionID="" and reports AlreadyRunning.
func TestRunLaunchForExistingV2ProjectWaitsForServerReady(t *testing.T) {
	projectRoot := createLaunchTestProject(t)
	writeV2PackageManifest(t, projectRoot)
	writeV2PackageCachePackageJSON(t, projectRoot, "abc123", "2.2.0")
	deps := defaultLaunchDeps()
	var capturedPreviousSessionID string
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 333}, nil
	}
	deps.focusUnityProcess = func(context.Context, int) error { return nil }
	deps.waitForV2ServerReady = func(_ context.Context, _ string, previousServerSessionID string, _ *clicore.DialogLookout, _ time.Duration, _ time.Duration) error {
		capturedPreviousSessionID = previousServerSessionID
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		t.Fatal("V2 existing launch must not wait for the V3 server")
		return nil
	}

	var stdout bytes.Buffer
	code := runLaunchWithDeps(context.Background(), launchOptions{projectPath: projectRoot}, projectRoot, &stdout, io.Discard, deps)
	if code != 0 {
		t.Fatalf("V2 existing launch exit code = %d", code)
	}
	if capturedPreviousSessionID != "" {
		t.Fatalf("existing V2 path must pass empty previous session id, got %q", capturedPreviousSessionID)
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if !response.Success || !response.Ready || !response.ServerReady || response.ProjectIpcReady {
		t.Fatalf("V2 existing readiness flags = %#v", response)
	}
	if !response.AlreadyRunning || response.Launched || response.Restarted {
		t.Fatalf("V2 existing process flags = %#v", response)
	}
}

// Verifies -r captures the pre-kill serverSessionId and passes it to the V2 readiness probe, and reports
// the force-kill that stopped the previous Editor.
func TestRunLaunchForV2RestartPassesPreviousServerSessionID(t *testing.T) {
	projectRoot := createLaunchTestProject(t)
	writeV2PackageManifest(t, projectRoot)
	writeV2PackageCachePackageJSON(t, projectRoot, "abc123", "2.2.0")
	writeV2ServerSettingsJSON(t, projectRoot, v2ServerSettingsFileName, v2ServerSettings{
		CustomPort:      8700,
		IsServerRunning: true,
		ServerSessionID: "pre-restart-session",
	})
	deps := defaultLaunchDeps()
	var capturedPreviousSessionID string
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 444}, nil
	}
	deps.killUnityProcess = func(int) error { return nil }
	deps.waitForUnityProcessExit = func(context.Context, string, int, time.Duration, time.Duration) error { return nil }
	deps.resolveUnityExecutablePath = func(string) (string, error) { return fakeUnityExecutablePath(t), nil }
	deps.focusUnityProcess = func(context.Context, int) error { return nil }
	deps.waitForFreshUnityLockfile = func(context.Context, string, time.Time, time.Duration, time.Duration) error {
		return nil
	}
	deps.waitForV2ServerReady = func(_ context.Context, _ string, previousServerSessionID string, _ *clicore.DialogLookout, _ time.Duration, _ time.Duration) error {
		capturedPreviousSessionID = previousServerSessionID
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		t.Fatal("V2 restart must not wait for the V3 server")
		return nil
	}

	var stdout bytes.Buffer
	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, restart: true, editorVersion: "6000.0.0f1"},
		projectRoot,
		&stdout,
		io.Discard,
		deps,
	)
	if code != 0 {
		t.Fatalf("V2 restart exit code = %d", code)
	}
	if capturedPreviousSessionID != "pre-restart-session" {
		t.Fatalf("previous session id mismatch: %q", capturedPreviousSessionID)
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if !response.Success || !response.Ready || !response.ServerReady || !response.Restarted {
		t.Fatalf("V2 restart response = %#v", response)
	}
	if response.StopMethod != string(launchStopMethodForceKill) {
		t.Fatalf("V2 restart StopMethod = %q, want %q", response.StopMethod, launchStopMethodForceKill)
	}
}

// Verifies a V2 server readiness timeout exits 1 and surfaces the classified timeout error.
func TestRunLaunchForV2ProjectReportsServerReadyTimeout(t *testing.T) {
	projectRoot := createLaunchTestProject(t)
	writeV2PackageManifest(t, projectRoot)
	writeV2PackageCachePackageJSON(t, projectRoot, "abc123", "2.2.0")
	deps := defaultLaunchDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) { return nil, nil }
	deps.resolveUnityExecutablePath = func(string) (string, error) { return fakeUnityExecutablePath(t), nil }
	deps.focusUnityProcess = func(context.Context, int) error { return nil }
	deps.waitForFreshUnityLockfile = func(context.Context, string, time.Time, time.Duration, time.Duration) error {
		return nil
	}
	deps.waitForV2ServerReady = func(context.Context, string, string, *clicore.DialogLookout, time.Duration, time.Duration) error {
		return v2ServerReadyTimeoutError{projectRoot: projectRoot}
	}

	var stdout bytes.Buffer
	var stderr bytes.Buffer
	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, editorVersion: "6000.0.0f1"},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)
	if code != 1 {
		t.Fatalf("V2 timeout exit code = %d stdout=%s", code, stdout.String())
	}
	if !strings.Contains(stderr.String(), "V2 uloop server did not become reachable") {
		t.Fatalf("stderr missing V2 timeout message:\n%s", stderr.String())
	}
	if !strings.Contains(stderr.String(), clierrors.ErrorCodeUnityStartupTimeout) {
		t.Fatalf("stderr missing startup timeout code:\n%s", stderr.String())
	}
}

func TestWaitForLaunchReadinessUsesLaunchTimeout(t *testing.T) {
	// Verifies launch gets a longer startup window without changing shared readiness defaults.
	deps := defaultLaunchDeps()
	var capturedTimeout time.Duration
	deps.waitForToolReadiness = func(ctx context.Context, projectRoot string, timeout time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule, _ clicore.EditorLookup) error {
		capturedTimeout = timeout
		return nil
	}

	if _, err := waitForLaunchReadinessWithDeps(context.Background(), t.TempDir(), false, false, deps); err != nil {
		t.Fatalf("waitForLaunchReadinessWithDeps failed: %v", err)
	}
	if capturedTimeout != launchReadinessTimeout {
		t.Fatalf("launch readiness timeout mismatch: %s", capturedTimeout)
	}
}

func TestWaitForLaunchReadinessWrapsStartupTimeout(t *testing.T) {
	// Verifies launch timeout errors receive the launch-specific startup classification.
	deps := defaultLaunchDeps()
	deps.waitForToolReadiness = func(ctx context.Context, projectRoot string, timeout time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule, _ clicore.EditorLookup) error {
		return clierrors.UnityServerNotRespondingError{
			ProjectRoot: projectRoot,
			Endpoint:    "/tmp/uloop/UnityCliLoop-sample.sock",
			Cause:       errors.New("timed out waiting for Unity tool readiness"),
		}
	}

	_, err := waitForLaunchReadinessWithDeps(context.Background(), t.TempDir(), false, false, deps)

	var startupErr launchStartupTimeoutError
	if !errors.As(err, &startupErr) {
		t.Fatalf("expected launch startup timeout error, got %v", err)
	}
}

func TestWaitForLaunchReadinessWrapsInternalProbeDeadline(t *testing.T) {
	// Verifies probe deadlines are classified as launch startup timeouts while the parent context is active.
	deps := defaultLaunchDeps()
	deps.waitForToolReadiness = func(ctx context.Context, projectRoot string, timeout time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule, _ clicore.EditorLookup) error {
		return clierrors.UnityServerNotRespondingError{
			ProjectRoot: projectRoot,
			Endpoint:    "/tmp/uloop/UnityCliLoop-sample.sock",
			Cause:       fmt.Errorf("probe deadline: %w", context.DeadlineExceeded),
		}
	}

	_, err := waitForLaunchReadinessWithDeps(context.Background(), t.TempDir(), false, false, deps)

	var startupErr launchStartupTimeoutError
	if !errors.As(err, &startupErr) {
		t.Fatalf("expected launch startup timeout error, got %v", err)
	}
	if !errors.Is(startupErr.Unwrap(), context.DeadlineExceeded) {
		t.Fatalf("startup timeout should preserve probe deadline cause: %v", startupErr.Unwrap())
	}
}

func TestWaitForLaunchReadinessPreservesNoProcessReachability(t *testing.T) {
	// Verifies a launch whose Editor exited before readiness does not report that Unity is running.
	deps := defaultLaunchDeps()
	deps.waitForToolReadiness = func(ctx context.Context, projectRoot string, timeout time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule, _ clicore.EditorLookup) error {
		return fmt.Errorf("timed out waiting for Unity tool readiness: %w", &unityipc.ConnectionAttemptError{
			ProjectRoot: projectRoot,
			Endpoint:    "/tmp/uloop/UnityCliLoop-sample.sock",
			Cause:       errors.New("connect failed"),
		})
	}

	_, err := waitForLaunchReadinessWithDeps(context.Background(), t.TempDir(), false, false, deps)

	var startupErr launchStartupTimeoutError
	if errors.As(err, &startupErr) {
		t.Fatalf("exited launch should not be classified as startup timeout: %v", err)
	}
	cliErr := clierrors.ClassifyError(err, clierrors.ErrorContext{Command: clicore.LaunchCommandName})
	if cliErr.ErrorCode != clierrors.ErrorCodeUnityNotReachable {
		t.Fatalf("error code mismatch: %#v", cliErr)
	}
	if strings.Contains(cliErr.Message, "Unity is running") {
		t.Fatalf("message should not claim Unity is running: %#v", cliErr)
	}
}

func TestWaitForLaunchReadinessReportsAnEditorThatExitedDuringStartup(t *testing.T) {
	// Verifies an Editor that exited while launch waited for it is reported as not running, with launch
	// still safe to run again, rather than as a startup timeout that says Unity is running.
	deps := defaultLaunchDeps()
	deps.waitForToolReadiness = func(ctx context.Context, projectRoot string, timeout time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule, _ clicore.EditorLookup) error {
		return clierrors.UnityNotRunningError{ProjectRoot: projectRoot, ExitedDuringCommand: true}
	}

	_, err := waitForLaunchReadinessWithDeps(context.Background(), t.TempDir(), false, false, deps)

	var startupErr launchStartupTimeoutError
	if errors.As(err, &startupErr) {
		t.Fatalf("an exited Editor must not be classified as a startup timeout: %v", err)
	}
	cliErr := clierrors.ClassifyError(err, clierrors.ErrorContext{Command: clicore.LaunchCommandName})
	if cliErr.ErrorCode != clierrors.ErrorCodeUnityNotRunning || !cliErr.SafeToRetry {
		t.Fatalf("expected a SafeToRetry %s, got %#v", clierrors.ErrorCodeUnityNotRunning, cliErr)
	}
	if !strings.HasPrefix(cliErr.Message, "Unity exited before it finished starting") {
		t.Fatalf("message should say the Editor exited during startup: %#v", cliErr)
	}
}

func TestWaitForLaunchReadinessPreservesParentCancellation(t *testing.T) {
	// Verifies caller cancellation is not converted into a launch startup timeout.
	deps := defaultLaunchDeps()
	deps.waitForToolReadiness = func(ctx context.Context, projectRoot string, timeout time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule, _ clicore.EditorLookup) error {
		return ctx.Err()
	}
	ctx, cancel := context.WithCancel(context.Background())
	cancel()

	_, err := waitForLaunchReadinessWithDeps(ctx, t.TempDir(), false, false, deps)

	if !errors.Is(err, context.Canceled) {
		t.Fatalf("expected parent cancellation, got %v", err)
	}
}

func TestRunLaunchWritesStructuredResponseForExistingUnityProcess(t *testing.T) {
	// Verifies launch reports machine-readable readiness when Unity was already running.
	deps := defaultLaunchDeps()
	readinessChecked := false
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 111}, nil
	}
	deps.focusUnityProcess = func(context.Context, int) error {
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		readinessChecked = true
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
	}
	if !readinessChecked {
		t.Fatal("launch should verify tool readiness before reporting an existing Unity process as ready")
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if !response.Success || !response.Ready || !response.ServerReady || !response.ProjectIpcReady {
		t.Fatalf("ready flags mismatch: %#v", response)
	}
	if !response.AlreadyRunning || response.Launched || response.Restarted {
		t.Fatalf("process state flags mismatch: %#v", response)
	}
	if response.CurrentProcessId == nil || *response.CurrentProcessId != 111 {
		t.Fatalf("current process id mismatch: %#v", response.CurrentProcessId)
	}
	if response.PreviousProcessId != nil {
		t.Fatalf("existing launch should not report a previous process: %#v", response.PreviousProcessId)
	}
}

func TestRunLaunchRequiresRestartForEditorVersionWithExistingUnityProcess(t *testing.T) {
	// Verifies --editor-version cannot silently reuse an already running Editor process.
	deps := defaultLaunchDeps()
	readinessChecked := false
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 222}, nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		readinessChecked = true
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, editorVersion: "6000.0.0f1"},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 1 {
		t.Fatalf("exit code mismatch: %d stdout=%s stderr=%s", code, stdout.String(), stderr.String())
	}
	if readinessChecked {
		t.Fatal("launch should not report an existing process as ready for a different requested Editor version")
	}
	if !strings.Contains(stderr.String(), "`uloop launch --restart --editor-version 6000.0.0f1`") {
		t.Fatalf("stderr should guide restart with the requested version:\n%s", stderr.String())
	}
}

func TestRunLaunchRestartWritesProcessTransitionResponse(t *testing.T) {
	// Verifies restart reports both the stopped process and the newly launched process.
	deps := defaultLaunchDeps()
	killedPid := 0
	waitedPid := 0
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 222}, nil
	}
	deps.killUnityProcess = func(pid int) error {
		killedPid = pid
		return nil
	}
	deps.waitForUnityProcessExit = func(ctx context.Context, projectRoot string, pid int, pollInterval time.Duration, timeout time.Duration) error {
		waitedPid = pid
		return nil
	}
	fakeUnityPath := fakeUnityExecutablePath(t)
	deps.resolveUnityExecutablePath = func(string) (string, error) {
		return fakeUnityPath, nil
	}
	deps.waitForUnityStartupMarker = func(context.Context, string, time.Duration, time.Duration) error {
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		return nil
	}
	deps.focusUnityProcess = func(context.Context, int) error {
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, restart: true, editorVersion: "6000.0.0f1"},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
	}
	if killedPid != 222 {
		t.Fatalf("restart killed pid mismatch: %d", killedPid)
	}
	if waitedPid != 222 {
		t.Fatalf("restart waited pid mismatch: %d", waitedPid)
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if !response.Success || !response.Ready || !response.ServerReady || !response.ProjectIpcReady {
		t.Fatalf("ready flags mismatch: %#v", response)
	}
	if !response.Launched || !response.Restarted || response.AlreadyRunning {
		t.Fatalf("process state flags mismatch: %#v", response)
	}
	if response.PreviousProcessId == nil || *response.PreviousProcessId != 222 {
		t.Fatalf("previous process id mismatch: %#v", response.PreviousProcessId)
	}
	if response.CurrentProcessId == nil || *response.CurrentProcessId <= 0 {
		t.Fatalf("current process id mismatch: %#v", response.CurrentProcessId)
	}
}

func TestRunLaunchQuitWaitsForKilledUnityProcess(t *testing.T) {
	// Verifies quit does not report success before the killed Unity process disappears.
	deps := defaultLaunchDeps()
	waitedPid := 0
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 333}, nil
	}
	deps.findRunningUnityProcessDefinitively = deps.findRunningUnityProcess
	deps.killUnityProcess = func(pid int) error {
		return nil
	}
	deps.waitForUnityProcessExit = func(ctx context.Context, projectRoot string, pid int, pollInterval time.Duration, timeout time.Duration) error {
		waitedPid = pid
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, quit: true},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
	}
	if waitedPid != 333 {
		t.Fatalf("quit waited pid mismatch: %d", waitedPid)
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if !response.Success || !response.Quit {
		t.Fatalf("quit response mismatch: %#v", response)
	}
	if response.PreviousProcessId == nil || *response.PreviousProcessId != 333 {
		t.Fatalf("previous process id mismatch: %#v", response.PreviousProcessId)
	}
}

func TestRunLaunchRestartReportsProcessExitWaitFailure(t *testing.T) {
	// Verifies restart stops before Temp cleanup when the killed Unity process still holds files.
	deps := defaultLaunchDeps()
	resolverCalled := false
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 444}, nil
	}
	deps.killUnityProcess = func(pid int) error {
		return nil
	}
	deps.waitForUnityProcessExit = func(ctx context.Context, projectRoot string, pid int, pollInterval time.Duration, timeout time.Duration) error {
		return errors.New("still exiting")
	}
	fakeUnityPath := fakeUnityExecutablePath(t)
	deps.resolveUnityExecutablePath = func(string) (string, error) {
		resolverCalled = true
		return fakeUnityPath, nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, restart: true},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 1 {
		t.Fatalf("expected failure, got %d stdout=%s", code, stdout.String())
	}
	if resolverCalled {
		t.Fatal("restart should not launch a new Unity process before the old one exits")
	}
	if !strings.Contains(stderr.String(), "still exiting") {
		t.Fatalf("stderr should include wait failure: %s", stderr.String())
	}
}

// Verifies launch logs when it focuses an already-running Unity process.
func TestRunLaunchWritesExistingFocusSuccessVibeLog(t *testing.T) {
	enableCliVibeLog(t)

	deps := defaultLaunchDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 111}, nil
	}
	deps.focusUnityProcess = func(context.Context, int) error {
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	for _, expected := range []string{
		`"operation":"cli_launch_existing_focus_attempt"`,
		`"operation":"cli_launch_existing_focus_success"`,
		`"command":"launch"`,
		`"pid":111`,
	} {
		if !strings.Contains(logContent, expected) {
			t.Fatalf("CLI Vibe log missing %q:\n%s", expected, logContent)
		}
	}
	if strings.Contains(logContent, `"operation":"cli_launch_fresh_focus_attempt"`) {
		t.Fatalf("existing launch must not write a fresh-focus vibe log:\n%s", logContent)
	}
}

// Verifies launch logs focus failures without changing its existing success behavior.
func TestRunLaunchWritesExistingFocusFailureVibeLog(t *testing.T) {
	enableCliVibeLog(t)

	deps := defaultLaunchDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 222}, nil
	}
	deps.focusUnityProcess = func(context.Context, int) error {
		return fmt.Errorf("activation denied")
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 0 {
		t.Fatalf("launch should preserve existing focus failure behavior: code=%d stderr=%s", code, stderr.String())
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	for _, expected := range []string{
		`"operation":"cli_launch_existing_focus_attempt"`,
		`"operation":"cli_launch_existing_focus_failed"`,
		`"command":"launch"`,
		`"pid":222`,
		`"focusError":"activation denied"`,
	} {
		if !strings.Contains(logContent, expected) {
			t.Fatalf("CLI Vibe log missing %q:\n%s", expected, logContent)
		}
	}
}

func TestRunLaunchFocusesFreshUnityAfterStartupMarker(t *testing.T) {
	enableCliVibeLog(t)
	deps := defaultLaunchDeps()
	focusedPids := []int{}
	events := []string{}
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return nil, nil
	}
	deps.resolveUnityExecutablePath = func(string) (string, error) {
		return fakeUnityExecutablePath(t), nil
	}
	deps.waitForUnityStartupMarker = func(context.Context, string, time.Duration, time.Duration) error {
		events = append(events, "startup_marker")
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		return nil
	}
	deps.focusUnityProcess = func(_ context.Context, pid int) error {
		events = append(events, "focus")
		focusedPids = append(focusedPids, pid)
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, editorVersion: "6000.0.0f1"},
		projectRoot,
		&stdout,
		io.Discard,
		deps,
	)
	if code != 0 {
		t.Fatalf("exit code mismatch: %d", code)
	}
	if len(focusedPids) != 1 {
		t.Fatalf("focus calls mismatch: got %d want 1 pids=%v", len(focusedPids), focusedPids)
	}
	expectedEvents := []string{"startup_marker", "focus"}
	if !slices.Equal(events, expectedEvents) {
		t.Fatalf("call order mismatch: got %v want %v", events, expectedEvents)
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if response.CurrentProcessId == nil || *response.CurrentProcessId != focusedPids[0] {
		t.Fatalf("focused pid mismatch: focused=%v current=%#v", focusedPids, response.CurrentProcessId)
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	expectedAttempt := `"operation":"cli_launch_fresh_focus_attempt"`
	expectedSuccess := `"operation":"cli_launch_fresh_focus_success"`
	if !strings.Contains(logContent, expectedAttempt) {
		t.Fatalf("CLI Vibe log missing %q:\n%s", expectedAttempt, logContent)
	}
	if !strings.Contains(logContent, expectedSuccess) {
		t.Fatalf("CLI Vibe log missing %q:\n%s", expectedSuccess, logContent)
	}
}

func TestRunLaunchSucceedsWhenFreshFocusFails(t *testing.T) {
	enableCliVibeLog(t)
	deps := defaultLaunchDeps()
	focusCount := 0
	var slept time.Duration
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return nil, nil
	}
	deps.resolveUnityExecutablePath = func(string) (string, error) {
		return fakeUnityExecutablePath(t), nil
	}
	deps.waitForUnityStartupMarker = func(context.Context, string, time.Duration, time.Duration) error {
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		return nil
	}
	deps.focusUnityProcess = func(context.Context, int) error {
		focusCount++
		return errors.New("system events not ready")
	}
	deps.sleep = func(d time.Duration) {
		slept = d
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, editorVersion: "6000.0.0f1"},
		projectRoot,
		&stdout,
		io.Discard,
		deps,
	)
	if code != 0 {
		t.Fatalf("fresh focus failure must not fail launch: code=%d", code)
	}
	if focusCount != 2 {
		t.Fatalf("focus attempts mismatch: got %d want 2", focusCount)
	}
	if slept != launchFreshFocusRetryDelay {
		t.Fatalf("retry delay mismatch: got %s want %s", slept, launchFreshFocusRetryDelay)
	}
	logContent := readOnlyCliVibeLog(t, projectRoot)
	expectedFailure := `"operation":"cli_launch_fresh_focus_failure"`
	if !strings.Contains(logContent, expectedFailure) {
		t.Fatalf("CLI Vibe log missing %q:\n%s", expectedFailure, logContent)
	}
}

func TestNewUnityLaunchCommandIsNotContextCancelable(t *testing.T) {
	command := newUnityLaunchCommand("/bin/echo", []string{"hello"})

	if command.Cancel != nil {
		t.Fatal("Unity launch command must not be killed when the CLI context is canceled")
	}
}

func TestCleanStaleUnityTempDeletesTempWhenLockfileExists(t *testing.T) {
	// Verifies a stale lockfile makes cleanup delete the whole Temp directory and report it.
	projectRoot := createLaunchTestProject(t)
	tempPath := filepath.Join(projectRoot, launchTempDirectoryName)
	createStaleUnityLockfile(t, projectRoot)

	result, err := cleanStaleUnityTemp(context.Background(), projectRoot, defaultLaunchDeps())
	if err != nil {
		t.Fatalf("cleanStaleUnityTemp failed: %v", err)
	}
	if !result.lockfileRemoved {
		t.Fatal("expected stale Temp removal")
	}
	if result.leftoverError != nil {
		t.Fatalf("unexpected leftover error: %v", result.leftoverError)
	}
	if _, err := os.Stat(tempPath); !os.IsNotExist(err) {
		t.Fatalf("Temp still exists after cleanup: %v", err)
	}
}

func TestCleanStaleUnityTempSkipsRemovalWhenLockfileMissing(t *testing.T) {
	// Verifies cleanup touches nothing when no stale lockfile is left behind.
	projectRoot := createLaunchTestProject(t)
	deps := defaultLaunchDeps()
	removeCalls := 0
	deps.removePath = func(string) error {
		removeCalls++
		return nil
	}

	result, err := cleanStaleUnityTemp(context.Background(), projectRoot, deps)
	if err != nil {
		t.Fatalf("cleanStaleUnityTemp failed: %v", err)
	}
	if result.lockfileRemoved || result.leftoverError != nil {
		t.Fatalf("expected an empty cleanup result, got %#v", result)
	}
	if removeCalls != 0 {
		t.Fatalf("cleanup must not remove anything without a stale lockfile, got %d calls", removeCalls)
	}
}

func TestRunLaunchRestartRetriesLockfileRemovalWhileItIsHeld(t *testing.T) {
	// Verifies restart keeps retrying a lockfile that another process still holds, and
	// continues the launch once the retry succeeds.
	projectRoot := createLaunchTestProject(t)
	createStaleUnityLockfile(t, projectRoot)
	lockfilePath := unityLockfilePath(projectRoot)

	deps := newRestartLaunchTestDeps(t)
	resolverCalled := false
	fakeUnityPath := fakeUnityExecutablePath(t)
	deps.resolveUnityExecutablePath = func(string) (string, error) {
		resolverCalled = true
		return fakeUnityPath, nil
	}
	lockfileAttempts := 0
	deps.removePath = func(path string) error {
		if path != lockfilePath {
			return nil
		}
		lockfileAttempts++
		if lockfileAttempts < 3 {
			return errors.New("file is being used by another process")
		}
		return nil
	}
	sleepCalls := 0
	deps.sleep = func(time.Duration) {
		sleepCalls++
	}

	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, restart: true, editorVersion: "6000.0.0f1"},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
	}
	if !resolverCalled {
		t.Fatal("restart must continue launching once the lockfile is finally removed")
	}
	if lockfileAttempts != 3 {
		t.Fatalf("lockfile removal attempt count mismatch: %d", lockfileAttempts)
	}
	if sleepCalls != 2 {
		t.Fatalf("expected one wait between each lockfile retry, got %d", sleepCalls)
	}
}

func TestRunLaunchRestartRetriesLockfileInspectionWhileItIsHeld(t *testing.T) {
	// Verifies restart retries when it cannot even determine whether the stale lockfile is
	// there, so a transient inspection failure does not abort the launch.
	projectRoot := createLaunchTestProject(t)
	createStaleUnityLockfile(t, projectRoot)
	lockfilePath := unityLockfilePath(projectRoot)

	deps := newRestartLaunchTestDeps(t)
	resolverCalled := false
	fakeUnityPath := fakeUnityExecutablePath(t)
	deps.resolveUnityExecutablePath = func(string) (string, error) {
		resolverCalled = true
		return fakeUnityPath, nil
	}
	inspectAttempts := 0
	deps.statPath = func(path string) (os.FileInfo, error) {
		if path != lockfilePath {
			return os.Stat(path)
		}
		inspectAttempts++
		if inspectAttempts < 3 {
			return nil, errors.New("file is being used by another process")
		}
		return os.Stat(path)
	}
	sleepCalls := 0
	deps.sleep = func(time.Duration) {
		sleepCalls++
	}

	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, restart: true, editorVersion: "6000.0.0f1"},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
	}
	if !resolverCalled {
		t.Fatal("restart must continue launching once the lockfile can finally be inspected")
	}
	if inspectAttempts != 3 {
		t.Fatalf("lockfile inspection attempt count mismatch: %d", inspectAttempts)
	}
	if sleepCalls != 2 {
		t.Fatalf("expected one wait between each inspection retry, got %d", sleepCalls)
	}
}

func TestRunLaunchRestartFailsWhenLockfileStaysLocked(t *testing.T) {
	// Verifies restart stops instead of launching Unity when the stale lockfile can never be
	// removed, because the next Editor would refuse to open the project.
	projectRoot := createLaunchTestProject(t)
	createStaleUnityLockfile(t, projectRoot)
	lockfilePath := unityLockfilePath(projectRoot)

	deps := newRestartLaunchTestDeps(t)
	resolverCalled := false
	deps.resolveUnityExecutablePath = func(string) (string, error) {
		resolverCalled = true
		return fakeUnityExecutablePath(t), nil
	}
	deps.removePath = func(path string) error {
		if path != lockfilePath {
			return nil
		}
		return errors.New("file is being used by another process")
	}
	deps.sleep = func(time.Duration) {}
	currentTime := time.Now()
	deps.now = func() time.Time {
		currentTime = currentTime.Add(time.Second)
		return currentTime
	}

	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, restart: true, editorVersion: "6000.0.0f1"},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 1 {
		t.Fatalf("expected failure, got %d stdout=%s", code, stdout.String())
	}
	if resolverCalled {
		t.Fatal("restart must not launch Unity while the stale lockfile is still present")
	}
	relativeLockfilePath := filepath.Join(launchTempDirectoryName, unityLockfileName)
	if !strings.Contains(stderr.String(), jsonEncodedString(t, relativeLockfilePath)) {
		t.Fatalf("stderr should name the lockfile that could not be removed: %s", stderr.String())
	}
}

func TestRunLaunchRestartContinuesWhenLeftoverTempFilesStayLocked(t *testing.T) {
	// Verifies restart only warns and keeps launching when files other than the lockfile are
	// still held under Temp, since Unity recreates them on startup.
	projectRoot := createLaunchTestProject(t)
	createStaleUnityLockfile(t, projectRoot)
	lockfilePath := unityLockfilePath(projectRoot)

	deps := newRestartLaunchTestDeps(t)
	fakeUnityPath := fakeUnityExecutablePath(t)
	deps.resolveUnityExecutablePath = func(string) (string, error) {
		return fakeUnityPath, nil
	}
	deps.removePath = func(path string) error {
		if path == lockfilePath {
			return nil
		}
		return errors.New("file is being used by another process")
	}

	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, restart: true, editorVersion: "6000.0.0f1"},
		projectRoot,
		&stdout,
		&stderr,
		deps,
	)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
	}
	if !strings.Contains(stderr.String(), "could not be removed") {
		t.Fatalf("stderr should warn about the leftover Temp files: %s", stderr.String())
	}
	if !strings.Contains(stdout.String(), "Stale UnityLockfile found (no active Unity process)") {
		t.Fatalf("stdout should keep the existing cleanup message: %s", stdout.String())
	}
	if strings.Contains(stdout.String(), "Deleted Temp directory.") {
		t.Fatalf("stdout must not claim a full Temp deletion while files were left behind: %s", stdout.String())
	}
}

func TestKillUnityProcessWithFallbackKillsTheProcessAloneWhenTheTreeKillFails(t *testing.T) {
	// Verifies a tree kill that cannot be carried out still stops the Editor itself, so an
	// unavailable platform tool does not make a restart impossible.
	const unityProcessId int = 777
	treeKillError := errors.New("taskkill is not available")
	fallbackError := errors.New("process already gone")
	fallbackPid := 0

	err := killUnityProcessWithFallback(
		unityProcessId,
		func(int) error {
			return treeKillError
		},
		func(pid int) error {
			fallbackPid = pid
			return fallbackError
		},
	)

	if fallbackPid != unityProcessId {
		t.Fatalf("fallback kill must target the same process, got %d", fallbackPid)
	}
	if !errors.Is(err, fallbackError) {
		t.Fatalf("fallback kill result must be reported, got %v", err)
	}
}

func TestKillUnityProcessWithFallbackSkipsTheFallbackWhenTheTreeKillSucceeds(t *testing.T) {
	// Verifies a successful tree kill is not followed by a second kill, which would otherwise
	// target a process id the operating system may already have reused.
	fallbackCalls := 0

	err := killUnityProcessWithFallback(
		777,
		func(int) error {
			return nil
		},
		func(int) error {
			fallbackCalls++
			return nil
		},
	)
	if err != nil {
		t.Fatalf("a successful tree kill must not report an error: %v", err)
	}
	if fallbackCalls != 0 {
		t.Fatalf("fallback kill must not run after a successful tree kill, got %d calls", fallbackCalls)
	}
}

// newRestartLaunchTestDeps returns launch dependencies where every step of a restart succeeds,
// so a test only has to override the one behavior it exercises.
func newRestartLaunchTestDeps(t *testing.T) launchDeps {
	t.Helper()

	deps := defaultLaunchDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 555}, nil
	}
	deps.killUnityProcess = func(int) error {
		return nil
	}
	deps.waitForUnityProcessExit = func(context.Context, string, int, time.Duration, time.Duration) error {
		return nil
	}
	deps.waitForUnityStartupMarker = func(context.Context, string, time.Duration, time.Duration) error {
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		return nil
	}
	deps.focusUnityProcess = func(context.Context, int) error {
		return nil
	}
	return deps
}

// jsonEncodedString renders a value the way it appears inside the JSON error payload on stderr.
// A Windows path separator is escaped there, so comparing the raw filepath.Join result would
// only match on Unix.
func jsonEncodedString(t *testing.T, value string) string {
	t.Helper()

	encoded, err := json.Marshal(value)
	if err != nil {
		t.Fatalf("failed to encode %q as JSON: %v", value, err)
	}
	return strings.Trim(string(encoded), `"`)
}

// createStaleUnityLockfile writes the Temp directory and lockfile a previous Unity would have
// left behind after an unclean shutdown.
func createStaleUnityLockfile(t *testing.T, projectRoot string) {
	t.Helper()

	tempPath := filepath.Join(projectRoot, launchTempDirectoryName)
	if err := os.MkdirAll(tempPath, 0o755); err != nil {
		t.Fatalf("failed to create Temp: %v", err)
	}
	if err := os.WriteFile(filepath.Join(tempPath, unityLockfileName), []byte{}, 0o644); err != nil {
		t.Fatalf("failed to create UnityLockfile: %v", err)
	}
}

func TestWriteStaleUnityTempCleanupMessageDoesNotAssertCrash(t *testing.T) {
	// Verifies the stale-lockfile message states the observed fact (no active Unity
	// process) instead of overclaiming a crash, since a lockfile-only check cannot
	// distinguish a crash from a normal shutdown that left cleanup incomplete.
	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer

	writeStaleUnityTempCleanupMessage(&stdout, projectRoot, true)

	output := stdout.String()
	if strings.Contains(output, "crash") {
		t.Fatalf("message must not assert a crash, got: %s", output)
	}
	if !strings.Contains(output, "Stale UnityLockfile found (no active Unity process)") {
		t.Fatalf("message must state the observed fact neutrally, got: %s", output)
	}
}

func TestWaitForUnityStartupMarkerReturnsAfterLockfileAppears(t *testing.T) {
	// Verifies the startup marker wait returns as soon as Unity creates the lockfile.
	projectRoot := createLaunchTestProject(t)
	lockfilePath := unityLockfilePath(projectRoot)
	errChan := make(chan error, 1)

	go func() {
		errChan <- waitForUnityStartupMarkerOrTimeout(context.Background(), lockfilePath, time.Millisecond, time.Second)
	}()

	if err := os.MkdirAll(filepath.Dir(lockfilePath), 0o755); err != nil {
		t.Fatalf("failed to create Temp: %v", err)
	}
	if err := os.WriteFile(lockfilePath, []byte{}, 0o644); err != nil {
		t.Fatalf("failed to create UnityLockfile: %v", err)
	}

	select {
	case err := <-errChan:
		if err != nil {
			t.Fatalf("waitForUnityStartupMarkerOrTimeout failed: %v", err)
		}
	case <-time.After(time.Second):
		t.Fatal("timed out waiting for waitForUnityStartupMarkerOrTimeout")
	}
}

func TestWaitForUnityStartupMarkerReturnsNilWhenLockfileDoesNotAppear(t *testing.T) {
	// Verifies the startup marker is only a short hint before the real readiness wait.
	lockfilePath := filepath.Join(t.TempDir(), launchTempDirectoryName, unityLockfileName)

	err := waitForUnityStartupMarkerOrTimeout(context.Background(), lockfilePath, time.Millisecond, time.Millisecond)
	if err != nil {
		t.Fatalf("missing startup marker should not fail launch: %v", err)
	}
}

func TestWaitForUnityProcessExitBoundsProcessScan(t *testing.T) {
	// Verifies exit waiting applies the exit timeout to each running-process scan.
	deps := defaultLaunchDeps()
	deps.findRunningUnityProcess = func(ctx context.Context, projectRoot string) (*clicore.UnityProcess, error) {
		if _, ok := ctx.Deadline(); !ok {
			return nil, errors.New("missing process scan deadline")
		}
		<-ctx.Done()
		return nil, ctx.Err()
	}

	err := waitForUnityProcessExitWithDeps(context.Background(), t.TempDir(), 123, time.Hour, 10*time.Millisecond, deps)

	var timeoutErr launchProcessExitTimeoutError
	if !errors.As(err, &timeoutErr) {
		t.Fatalf("process exit timeout mismatch: %v", err)
	}
	if timeoutErr.pid != 123 {
		t.Fatalf("process exit timeout pid mismatch: %#v", timeoutErr)
	}
}

func TestResolveExistingUnityExecutablePathReportsSearchedCandidates(t *testing.T) {
	// Verifies missing Unity installs fail before command execution with actionable paths.
	missingPath := filepath.Join(t.TempDir(), "Unity")

	_, err := resolveExistingUnityExecutablePath("9999.9.9f9", []string{missingPath})

	if err == nil {
		t.Fatal("expected missing Unity executable error")
	}
	if !strings.Contains(err.Error(), missingPath) {
		t.Fatalf("error should include searched candidate: %v", err)
	}
}

// fakeUnityExecutablePath returns a no-op executable standing in for Unity in
// launch tests that really spawn the resolved path. Why: /usr/bin/true does
// not exist on Windows, so Windows needs a native no-op batch file instead.
func fakeUnityExecutablePath(t *testing.T) string {
	t.Helper()

	if runtime.GOOS != "windows" {
		return "/usr/bin/true"
	}
	path := filepath.Join(t.TempDir(), "fake-unity.bat")
	if err := os.WriteFile(path, []byte("@exit /b 0\r\n"), 0o755); err != nil {
		t.Fatalf("failed to write fake Unity executable: %v", err)
	}
	return path
}

func createLaunchTestProject(t *testing.T) string {
	t.Helper()

	projectRoot := t.TempDir()
	for _, directory := range []string{"Assets", "ProjectSettings"} {
		if err := os.MkdirAll(filepath.Join(projectRoot, directory), 0o755); err != nil {
			t.Fatalf("failed to create %s: %v", directory, err)
		}
	}
	return projectRoot
}

// readOnlyCliVibeLog and enableCliVibeLog are duplicated from
// internal/projectrunner's test helpers of the same name: test helpers
// cannot be shared across packages, and both packages exercise CLI Vibe log
// writes around launch and connection retry behavior.
func readOnlyCliVibeLog(t *testing.T, projectRoot string) string {
	t.Helper()
	logFiles, err := filepath.Glob(filepath.Join(projectRoot, vibelog.CLIVibeLogDirectory, vibelog.CLIVibeLogPrefix+"_*.json"))
	if err != nil {
		t.Fatalf("failed to glob CLI Vibe logs: %v", err)
	}
	if len(logFiles) != 1 {
		t.Fatalf("expected one CLI Vibe log, got %d: %#v", len(logFiles), logFiles)
	}
	content, err := os.ReadFile(logFiles[0])
	if err != nil {
		t.Fatalf("failed to read CLI Vibe log: %v", err)
	}
	return string(content)
}

func enableCliVibeLog(t *testing.T) {
	t.Helper()
	t.Setenv(vibelog.CLIVibeLogEnvName, "1")
}

func decodeLaunchResponseFromOutput(t *testing.T, output string) launchReadyResponse {
	t.Helper()

	jsonStart := strings.LastIndex(output, "{")
	if jsonStart < 0 {
		t.Fatalf("launch output did not contain a JSON object:\n%s", output)
	}
	var response launchReadyResponse
	if err := json.Unmarshal([]byte(output[jsonStart:]), &response); err != nil {
		t.Fatalf("failed to decode launch JSON: %v\n%s", err, output)
	}
	return response
}

// Verifies launch survives a blocked process scan (e.g. sandboxed /bin/ps) by
// probing the project IPC and reporting the running Editor instead of failing.
func TestRunLaunchFallsBackToIpcProbeWhenProcessScanFails(t *testing.T) {
	deps := defaultLaunchDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return nil, errors.New("failed to retrieve Unity process list: /bin/ps: operation not permitted")
	}
	deps.probeProjectIpcFallback = func(context.Context, string) error {
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(context.Background(), launchOptions{projectPath: projectRoot}, projectRoot, &stdout, &stderr, deps)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d stderr=%s", code, stderr.String())
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if !response.Success || !response.Ready || !response.AlreadyRunning {
		t.Fatalf("fallback response mismatch: %+v", response)
	}
	if response.CurrentProcessId != nil {
		t.Fatalf("fallback cannot know the process id: %+v", response)
	}
	if !strings.Contains(response.Message, "window was not focused") {
		t.Fatalf("message should explain the skipped focus: %+v", response)
	}
}

// Verifies launch still fails when the process scan is blocked and the project IPC is silent.
func TestRunLaunchReportsScanErrorWhenIpcProbeAlsoFails(t *testing.T) {
	deps := defaultLaunchDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return nil, errors.New("failed to retrieve Unity process list: /bin/ps: operation not permitted")
	}
	deps.probeProjectIpcFallback = func(context.Context, string) error {
		return errors.New("connection refused")
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(context.Background(), launchOptions{projectPath: projectRoot}, projectRoot, &stdout, &stderr, deps)

	if code != 1 {
		t.Fatalf("expected failure, got %d stdout=%s", code, stdout.String())
	}
	if !strings.Contains(stderr.String(), "operation not permitted") {
		t.Fatalf("stderr should carry the scan error: %s", stderr.String())
	}
}

// Verifies restart and quit refuse the fallback because they must kill a known process id.
func TestRunLaunchRestartDoesNotUseIpcProbeFallback(t *testing.T) {
	deps := defaultLaunchDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return nil, errors.New("failed to retrieve Unity process list: /bin/ps: operation not permitted")
	}
	deps.probeProjectIpcFallback = func(context.Context, string) error {
		t.Fatal("restart must not consult the IPC probe fallback")
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	var stderr bytes.Buffer

	code := runLaunchWithDeps(context.Background(), launchOptions{restart: true, projectPath: projectRoot}, projectRoot, &stdout, &stderr, deps)

	if code != 1 {
		t.Fatalf("expected failure, got %d stdout=%s", code, stdout.String())
	}
}

// Verifies the Linux Editor candidate points at the Unity Hub install under the home directory.
func TestLinuxUnityExecutableCandidatesUseUnityHubUnderHome(t *testing.T) {
	candidates := linuxUnityExecutableCandidates("6000.0.1f1", "/home/tester")
	expected := []string{"/home/tester/Unity/Hub/Editor/6000.0.1f1/Editor/Unity"}
	if len(candidates) != len(expected) || candidates[0] != expected[0] {
		t.Fatalf("candidates mismatch: %#v", candidates)
	}
}

// Verifies no Linux Editor candidate is produced when the home directory is unknown, so no relative path is searched.
func TestLinuxUnityExecutableCandidatesAreEmptyWithoutHome(t *testing.T) {
	candidates := linuxUnityExecutableCandidates("6000.0.1f1", "")
	if len(candidates) != 0 {
		t.Fatalf("expected no candidates, got %#v", candidates)
	}
}

// isolatedLaunchTestDeps replaces every dependency that could touch a real Unity
// process, IPC endpoint, or Editor install with a harmless fake, so a regression
// in the branch under test cannot kill, focus, or start a real Editor.
func isolatedLaunchTestDeps(t *testing.T) launchDeps {
	t.Helper()
	deps := defaultLaunchDeps()
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) { return nil, nil }
	deps.isProcessAlive = func(int) bool { return false }
	deps.findForkedEditorCopies = func(context.Context, string) ([]int, error) { return nil, nil }
	deps.focusUnityProcess = func(context.Context, int) error { return nil }
	deps.killUnityProcess = func(pid int) error {
		t.Fatalf("unexpected kill of pid %d", pid)
		return nil
	}
	deps.resolveUnityExecutablePath = func(string) (string, error) { return fakeUnityExecutablePath(t), nil }
	deps.waitForUnityProcessExit = func(context.Context, string, int, time.Duration, time.Duration) error { return nil }
	deps.waitForUnityStartupMarker = func(context.Context, string, time.Duration, time.Duration) error { return nil }
	deps.waitForFreshUnityLockfile = func(context.Context, string, time.Time, time.Duration, time.Duration) error { return nil }
	deps.waitForV2ServerReady = func(context.Context, string, string, *clicore.DialogLookout, time.Duration, time.Duration) error {
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		return nil
	}
	deps.probeProjectIpcFallback = func(context.Context, string) error { return errors.New("no IPC in tests") }
	deps.sleep = func(time.Duration) {}
	return deps
}

func createVersionedLaunchTestProject(t *testing.T) string {
	t.Helper()
	projectRoot := createLaunchTestProject(t)
	writeDispatcherTestFile(t, filepath.Join(projectRoot, projectVersionFilePath), "m_EditorVersion: 2022.3.0f1\n")
	return projectRoot
}

func TestTryHandleLaunchRequestReportsInvalidOptions(t *testing.T) {
	// Verifies an invalid launch option exits with code 1 before any project lookup or process scan.
	var stdout bytes.Buffer
	var stderr bytes.Buffer
	deps := isolatedLaunchTestDeps(t)
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		t.Fatal("no process scan may run for invalid options")
		return nil, nil
	}

	handled, code := tryHandleLaunchRequestWithDeps(context.Background(), []string{clicore.LaunchCommandName, "--bogus"}, t.TempDir(), "", &stdout, &stderr, deps)

	if !handled || code != 1 || !strings.Contains(stderr.String(), "Unknown launch option: --bogus") {
		t.Fatalf("unexpected result: handled=%t code=%d stderr=%s", handled, code, stderr.String())
	}
}

func TestRunLaunchReportsSearchAndProjectFailures(t *testing.T) {
	// Verifies an unlimited search is announced as such and a missing project stops the launch with code 1.
	var stdout bytes.Buffer
	var stderr bytes.Buffer
	startPath := t.TempDir()

	code := runLaunchWithDeps(context.Background(), launchOptions{maxDepth: -1}, startPath, &stdout, &stderr, isolatedLaunchTestDeps(t))

	if code != 1 || !strings.Contains(stderr.String(), "unity project not found") {
		t.Fatalf("expected the project error: code=%d stderr=%s", code, stderr.String())
	}
	if want := "Searching for Unity project under " + startPath + " (max-depth: unlimited)..."; !strings.Contains(stdout.String(), want) {
		t.Fatalf("missing search line %q: %s", want, stdout.String())
	}
}

func TestDeleteLaunchRecoveryIfRequested(t *testing.T) {
	// Verifies --delete-recovery removes Assets/_Recovery, and a removal failure stops the launch.
	projectRoot := createLaunchTestProject(t)
	recoveryFile := filepath.Join(projectRoot, filepath.FromSlash(recoveryDirectoryPath), "scene.unity")
	writeDispatcherTestFile(t, recoveryFile, "x")

	if !deleteLaunchRecoveryIfRequested(launchOptions{deleteRecovery: true}, projectRoot, io.Discard) {
		t.Fatal("expected the recovery directory to be removed")
	}
	if fileExists(filepath.Dir(recoveryFile)) {
		t.Fatal("Assets/_Recovery must be gone")
	}

	writeDispatcherTestFile(t, recoveryFile, "x")
	lockSkillsTestDirectory(t, filepath.Dir(recoveryFile), 0o555)
	var stderr bytes.Buffer
	if deleteLaunchRecoveryIfRequested(launchOptions{deleteRecovery: true}, projectRoot, &stderr) {
		t.Fatal("a failed removal must stop the launch")
	}
	if !strings.Contains(stderr.String(), "scene.unity: permission denied") {
		t.Fatalf("expected the removal error: %s", stderr.String())
	}
}

func TestRunLaunchReportsRunningProcessFailures(t *testing.T) {
	// Verifies a failed kill on restart and a failed readiness wait on an already running Editor each stop with code 1.
	t.Run("kill fails", func(t *testing.T) {
		deps := isolatedLaunchTestDeps(t)
		deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
			return &clicore.UnityProcess{Pid: 4242}, nil
		}
		deps.killUnityProcess = func(int) error { return errors.New("kill denied") }
		projectRoot := createVersionedLaunchTestProject(t)
		var stderr bytes.Buffer

		code := runLaunchWithDeps(context.Background(), launchOptions{restart: true, projectPath: projectRoot}, projectRoot, io.Discard, &stderr, deps)

		if code != 1 || !strings.Contains(stderr.String(), "kill denied") {
			t.Fatalf("expected the kill error: code=%d stderr=%s", code, stderr.String())
		}
	})
	t.Run("existing editor never ready", func(t *testing.T) {
		deps := isolatedLaunchTestDeps(t)
		deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
			return &clicore.UnityProcess{Pid: 4242}, nil
		}
		deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
			return errors.New("tools not ready")
		}
		projectRoot := createVersionedLaunchTestProject(t)
		var stderr bytes.Buffer

		code := runLaunchWithDeps(context.Background(), launchOptions{projectPath: projectRoot}, projectRoot, io.Discard, &stderr, deps)

		if code != 1 || !strings.Contains(stderr.String(), "tools not ready") {
			t.Fatalf("expected the readiness error: code=%d stderr=%s", code, stderr.String())
		}
	})
}

func TestRunLaunchReportsStartFailures(t *testing.T) {
	// Verifies each failure between resolving the Editor and readiness stops a fresh launch with its own error.
	cases := []struct {
		name        string
		noVersion   bool
		modify      func(t *testing.T, deps *launchDeps, projectRoot string)
		wantMessage string
	}{
		{name: "project version missing", noVersion: true, modify: func(*testing.T, *launchDeps, string) {}, wantMessage: "ProjectVersion.txt"},
		{name: "editor not installed", modify: func(_ *testing.T, deps *launchDeps, _ string) {
			// Echoing the received version proves the one from ProjectVersion.txt is what gets resolved.
			deps.resolveUnityExecutablePath = func(version string) (string, error) { return "", errors.New("editor " + version + " missing") }
		}, wantMessage: "editor 2022.3.0f1 missing"},
		{name: "editor cannot start", modify: func(t *testing.T, deps *launchDeps, _ string) {
			missing := filepath.Join(t.TempDir(), "missing-unity")
			deps.resolveUnityExecutablePath = func(string) (string, error) { return missing, nil }
		}, wantMessage: "missing-unity"},
		{name: "startup marker never appears", modify: func(t *testing.T, deps *launchDeps, projectRoot string) {
			deps.waitForUnityStartupMarker = func(_ context.Context, lockfilePath string, _ time.Duration, _ time.Duration) error {
				if lockfilePath != unityLockfilePath(projectRoot) {
					t.Errorf("startup marker wait got %q, want %q", lockfilePath, unityLockfilePath(projectRoot))
				}
				return errors.New("no lockfile")
			}
		}, wantMessage: "no lockfile"},
		{name: "tools never ready", modify: func(_ *testing.T, deps *launchDeps, _ string) {
			deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
				return errors.New("tools not ready")
			}
		}, wantMessage: "tools not ready"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			deps := isolatedLaunchTestDeps(t)
			projectRoot := createLaunchTestProject(t)
			if !testCase.noVersion {
				projectRoot = createVersionedLaunchTestProject(t)
			}
			testCase.modify(t, &deps, projectRoot)
			var stderr bytes.Buffer

			code := runLaunchWithDeps(context.Background(), launchOptions{projectPath: projectRoot}, projectRoot, io.Discard, &stderr, deps)

			if code != 1 || !strings.Contains(stderr.String(), testCase.wantMessage) {
				t.Fatalf("expected %q: code=%d stderr=%s", testCase.wantMessage, code, stderr.String())
			}
		})
	}
}

func TestWaitForUnityProcessExitWithDeps(t *testing.T) {
	// Verifies the exit wait returns once the process is gone, surfaces lookup errors, and times out on a process that stays.
	projectRoot := t.TempDir()
	deps := isolatedLaunchTestDeps(t)

	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 7}, nil
	}
	if err := waitForUnityProcessExitWithDeps(context.Background(), projectRoot, 8, time.Millisecond, time.Second, deps); err != nil {
		t.Fatalf("a different pid means the old process exited: %v", err)
	}

	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return nil, unityprocess.ForeignBatchEditorError{Pid: 7}
	}
	if err := waitForUnityProcessExitWithDeps(context.Background(), projectRoot, 8, time.Millisecond, time.Second, deps); err != nil {
		t.Fatalf("a batch Editor of another tool does not keep the stopped one alive: %v", err)
	}

	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) { return nil, errors.New("ps failed") }
	if err := waitForUnityProcessExitWithDeps(context.Background(), projectRoot, 8, time.Millisecond, time.Second, deps); err == nil || err.Error() != "ps failed" {
		t.Fatalf("expected the lookup error, got %v", err)
	}

	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 8}, nil
	}
	err := waitForUnityProcessExitWithDeps(context.Background(), projectRoot, 8, time.Millisecond, time.Millisecond, deps)
	var timeoutErr launchProcessExitTimeoutError
	if !errors.As(err, &timeoutErr) || timeoutErr.pid != 8 {
		t.Fatalf("expected the exit timeout error, got %v", err)
	}

	canceled, cancel := context.WithCancel(context.Background())
	cancel()
	if err := waitForUnityProcessExitWithDeps(canceled, projectRoot, 8, time.Millisecond, time.Second, deps); !errors.Is(err, context.Canceled) {
		t.Fatalf("expected the caller's cancellation, got %v", err)
	}
}

func TestWaitForUnityStartupMarkerOrTimeout(t *testing.T) {
	// Verifies the marker wait reports an uninspectable path and the caller's cancellation.
	if runtime.GOOS == "windows" {
		t.Skip("Windows reports a path below a file as not found rather than ENOTDIR.")
	}
	parentFile := filepath.Join(t.TempDir(), "file")
	writeDispatcherTestFile(t, parentFile, "x")
	err := waitForUnityStartupMarkerOrTimeout(context.Background(), filepath.Join(parentFile, "UnityLockfile"), time.Millisecond, time.Second)
	if err == nil || !strings.HasSuffix(err.Error(), "not a directory") {
		t.Fatalf("expected the stat error, got %v", err)
	}

	canceled, cancel := context.WithCancel(context.Background())
	cancel()
	err = waitForUnityStartupMarkerOrTimeout(canceled, filepath.Join(t.TempDir(), "UnityLockfile"), time.Millisecond, time.Second)
	if !errors.Is(err, context.Canceled) {
		t.Fatalf("expected the caller's cancellation, got %v", err)
	}
}

func TestResolveExistingUnityExecutablePathFindsCandidateOrRejectsPlatform(t *testing.T) {
	// Verifies the first existing candidate is returned and an empty candidate list reports an unsupported platform.
	missing := filepath.Join(t.TempDir(), "missing")
	existing := filepath.Join(t.TempDir(), "Unity")
	writeDispatcherTestFile(t, existing, "")

	path, err := resolveExistingUnityExecutablePath("2022.3.0f1", []string{missing, existing})
	if err != nil || path != existing {
		t.Fatalf("unexpected result: path=%q err=%v", path, err)
	}
	if _, err := resolveExistingUnityExecutablePath("2022.3.0f1", nil); err == nil || err.Error() != "unity launch is not supported on "+runtime.GOOS {
		t.Fatalf("expected the unsupported platform error, got %v", err)
	}
}

// Verifies the exit wait keeps waiting while the process id is still alive after the scan stops listing it,
// as an exiting Editor whose arguments can no longer be read looks, and returns once the id is gone.
func TestWaitForUnityProcessExitWaitsForThePidItself(t *testing.T) {
	deps := isolatedLaunchTestDeps(t)
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) { return nil, nil }
	checks := 0
	deps.isProcessAlive = func(pid int) bool {
		checks++
		return pid == 8 && checks < 3
	}

	if err := waitForUnityProcessExitWithDeps(context.Background(), t.TempDir(), 8, time.Millisecond, time.Second, deps); err != nil {
		t.Fatalf("wait failed: %v", err)
	}
	if checks != 3 {
		t.Fatalf("liveness checks = %d, want 3", checks)
	}

	deps.isProcessAlive = func(int) bool { return true }
	err := waitForUnityProcessExitWithDeps(context.Background(), t.TempDir(), 8, time.Millisecond, 20*time.Millisecond, deps)
	var timeout launchProcessExitTimeoutError
	if !errors.As(err, &timeout) {
		t.Fatalf("a pid that stays alive must time out, got %v", err)
	}
}
