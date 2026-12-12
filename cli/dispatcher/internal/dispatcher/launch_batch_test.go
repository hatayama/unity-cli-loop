package dispatcher

import (
	"bytes"
	"context"
	"io"
	"slices"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/ui"
)

// Verifies --batch sets the batch launch option and still takes the project path.
func TestParseLaunchOptionsSupportsBatchFlag(t *testing.T) {
	options, err := parseLaunchOptions([]string{"--batch", "/tmp/project"}, "")
	if err != nil {
		t.Fatalf("parseLaunchOptions failed: %v", err)
	}
	if !options.batch || options.projectPath != "/tmp/project" {
		t.Fatalf("batch option mismatch: %#v", options)
	}
}

// Verifies a batch launch adds -batchmode before the uloop marker, and a GUI launch does not add it.
func TestBuildUnityLaunchArgsAddsBatchmodeOnlyForBatchLaunch(t *testing.T) {
	batchArgs := buildUnityLaunchArgs("/tmp/project", launchOptions{batch: true})
	expectedBatchArgs := []string{"-projectPath", "/tmp/project", "-batchmode", "-launchedByUloop"}
	if !slices.Equal(batchArgs, expectedBatchArgs) {
		t.Fatalf("batch Unity launch args mismatch: got %#v want %#v", batchArgs, expectedBatchArgs)
	}

	guiArgs := buildUnityLaunchArgs("/tmp/project", launchOptions{})
	if slices.Contains(guiArgs, "-batchmode") {
		t.Fatalf("GUI Unity launch must not start in batch mode: %#v", guiArgs)
	}
}

// Verifies launch help lists the --batch option so users can discover it.
func TestPrintLaunchHelpListsBatchOption(t *testing.T) {
	var stdout bytes.Buffer
	printLaunchHelp(&stdout)
	if !strings.Contains(stdout.String(), "--batch") {
		t.Fatalf("launch help missing --batch:\n%s", stdout.String())
	}
}

// Verifies a reused V2 batch Editor is still focused, because V2 server readiness depends on the focus as it does on a fresh V2 launch.
func TestWaitForExistingV2LaunchReadinessFocusesBatchEditor(t *testing.T) {
	deps := defaultLaunchDeps()
	var focusedPids []int
	deps.focusUnityProcess = func(_ context.Context, pid int) error {
		focusedPids = append(focusedPids, pid)
		return nil
	}
	deps.waitForV2ServerReady = func(context.Context, string, string, *clicore.DialogLookout, time.Duration, time.Duration) error {
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	code := waitForExistingV2LaunchReadiness(
		context.Background(),
		projectRoot,
		&clicore.UnityProcess{Pid: 111, Batch: true},
		&stdout,
		io.Discard,
		deps,
	)
	if code != 0 {
		t.Fatalf("reused V2 batch Editor did not become ready: exit %d\n%s", code, stdout.String())
	}
	if !slices.Equal(focusedPids, []int{111}) {
		t.Fatalf("reused V2 batch Editor focus calls mismatch: got %#v want [111]", focusedPids)
	}
}

// Verifies --batch refuses to reuse a running GUI Editor without --restart, because reusing it would return a window the user did not ask for.
func TestRunLaunchBatchRejectsRunningGuiEditorWithoutRestart(t *testing.T) {
	deps := defaultLaunchDeps()
	focusCalls := 0
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 111, Batch: false}, nil
	}
	deps.focusUnityProcess = func(context.Context, int) error {
		focusCalls++
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule) error {
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stderr bytes.Buffer
	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, batch: true},
		projectRoot,
		io.Discard,
		&stderr,
		deps,
	)

	if code != 1 {
		t.Fatalf("exit code = %d, want 1 for a batch launch over a GUI Editor\n%s", code, stderr.String())
	}
	if !strings.Contains(stderr.String(), "--batch requires --restart") {
		t.Fatalf("stderr missing the restart requirement:\n%s", stderr.String())
	}
	if focusCalls != 0 {
		t.Fatalf("focus calls = %d, want 0 when the launch is refused", focusCalls)
	}
}

// Verifies a fresh V2 batch launch focuses the Editor once for its server start, the one batch startup that keeps focus.
func TestWaitForV2ProjectOpenedFocusesFreshBatchEditorOnce(t *testing.T) {
	deps := defaultLaunchDeps()
	var focusedPids []int
	deps.waitForFreshUnityLockfile = func(context.Context, string, time.Time, time.Duration, time.Duration) error {
		return nil
	}
	deps.focusUnityProcess = func(_ context.Context, pid int) error {
		focusedPids = append(focusedPids, pid)
		return nil
	}
	deps.waitForV2ServerReady = func(context.Context, string, string, *clicore.DialogLookout, time.Duration, time.Duration) error {
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	spinner := ui.NewLaunchSpinner(&stdout, io.Discard)
	code := waitForV2ProjectOpened(
		context.Background(),
		projectRoot,
		false,
		nil,
		"",
		111,
		&stdout,
		io.Discard,
		time.Now(),
		"",
		spinner,
		deps,
	)

	if code != 0 {
		t.Fatalf("fresh V2 batch launch did not succeed: exit %d\n%s", code, stdout.String())
	}
	if !slices.Equal(focusedPids, []int{111}) {
		t.Fatalf("fresh V2 batch focus calls mismatch: got %#v want [111]", focusedPids)
	}
}

// Verifies a batch restart starts the Editor with -batchmode and the uloop marker, the same as a fresh batch launch.
func TestBuildUnityLaunchArgsKeepsBatchmodeOnBatchRestart(t *testing.T) {
	args := buildUnityLaunchArgs("/tmp/project", launchOptions{batch: true, restart: true})
	expectedArgs := []string{"-projectPath", "/tmp/project", "-batchmode", "-launchedByUloop"}

	if !slices.Equal(args, expectedArgs) {
		t.Fatalf("batch restart Unity launch args mismatch: got %#v want %#v", args, expectedArgs)
	}
}

// Verifies a fresh batch launch reports readiness and never focuses the Editor, which has no window to bring forward.
func TestRunLaunchBatchDoesNotFocusFreshEditor(t *testing.T) {
	deps := defaultLaunchDeps()
	focusCalls := 0
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return nil, nil
	}
	deps.resolveUnityExecutablePath = func(string) (string, error) {
		return fakeUnityExecutablePath(t), nil
	}
	deps.waitForUnityStartupMarker = func(context.Context, string, time.Duration, time.Duration) error {
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule) error {
		return nil
	}
	deps.focusUnityProcess = func(context.Context, int) error {
		focusCalls++
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot, editorVersion: "6000.0.0f1", batch: true},
		projectRoot,
		&stdout,
		io.Discard,
		deps,
	)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d", code)
	}
	if focusCalls != 0 {
		t.Fatalf("batch launch must not focus the Editor: focus calls=%d", focusCalls)
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if !response.Launched || !response.Ready {
		t.Fatalf("batch launch response mismatch: %#v", response)
	}
}

// Verifies plain launch reuses a running batch Editor without focusing it, because it has no window to bring forward.
func TestRunLaunchReusesRunningBatchEditorWithoutFocus(t *testing.T) {
	deps := defaultLaunchDeps()
	focusCalls := 0
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 111, Batch: true}, nil
	}
	deps.focusUnityProcess = func(context.Context, int) error {
		focusCalls++
		return nil
	}
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule) error {
		return nil
	}

	projectRoot := createLaunchTestProject(t)
	var stdout bytes.Buffer
	code := runLaunchWithDeps(
		context.Background(),
		launchOptions{projectPath: projectRoot},
		projectRoot,
		&stdout,
		io.Discard,
		deps,
	)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d", code)
	}
	if focusCalls != 0 {
		t.Fatalf("reusing a batch Editor must not focus it: focus calls=%d", focusCalls)
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if !response.AlreadyRunning || response.Launched || !response.Ready {
		t.Fatalf("reuse response mismatch: %#v", response)
	}
}
