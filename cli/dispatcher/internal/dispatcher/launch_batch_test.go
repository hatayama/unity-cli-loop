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
