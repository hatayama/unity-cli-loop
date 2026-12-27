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

// Verifies a batch launch adds -batchmode and -ignorecompilererrors before the uloop marker, and a GUI
// launch adds neither.
func TestBuildUnityLaunchArgsAddsBatchmodeOnlyForBatchLaunch(t *testing.T) {
	batchArgs := buildUnityLaunchArgs("/tmp/project", launchOptions{batch: true})
	expectedBatchArgs := []string{"-projectPath", "/tmp/project", "-batchmode", "-ignorecompilererrors", "-launchedByUloop"}
	if !slices.Equal(batchArgs, expectedBatchArgs) {
		t.Fatalf("batch Unity launch args mismatch: got %#v want %#v", batchArgs, expectedBatchArgs)
	}

	guiArgs := buildUnityLaunchArgs("/tmp/project", launchOptions{})
	if slices.Contains(guiArgs, "-batchmode") || slices.Contains(guiArgs, "-ignorecompilererrors") {
		t.Fatalf("GUI Unity launch must get neither -batchmode nor -ignorecompilererrors: %#v", guiArgs)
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
		true,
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
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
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

// Verifies a batch restart starts the Editor with -batchmode, -ignorecompilererrors and the uloop marker, the
// same as a fresh batch launch.
func TestBuildUnityLaunchArgsKeepsBatchmodeOnBatchRestart(t *testing.T) {
	args := buildUnityLaunchArgs("/tmp/project", launchOptions{batch: true, restart: true})
	expectedArgs := []string{"-projectPath", "/tmp/project", "-batchmode", "-ignorecompilererrors", "-launchedByUloop"}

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
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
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
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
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

// Verifies plain launch that reuses a running batch Editor says it runs in batch mode and how to get a GUI
// Editor, while launch --batch reusing it, and plain launch reusing a GUI Editor, keep the plain ready message.
func TestRunLaunchReusingEditorWordsMessageForEditorAndRequestedMode(t *testing.T) {
	for _, testCase := range []struct {
		name            string
		reusedBatch     bool
		batchRequested  bool
		expectedMessage string
	}{
		{name: "PlainLaunchOverBatch_SaysBatchAndHowToGetWindow", reusedBatch: true, batchRequested: false, expectedMessage: launchAlreadyRunningBatchReadyMessage},
		{name: "BatchLaunchOverBatch_KeepsReadyMessage", reusedBatch: true, batchRequested: true, expectedMessage: launchAlreadyRunningReadyMessage},
		{name: "PlainLaunchOverGui_KeepsReadyMessage", reusedBatch: false, batchRequested: false, expectedMessage: launchAlreadyRunningReadyMessage},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			deps := defaultLaunchDeps()
			deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
				return &clicore.UnityProcess{Pid: 111, Batch: testCase.reusedBatch}, nil
			}
			deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
				return nil
			}

			projectRoot := createLaunchTestProject(t)
			var stdout bytes.Buffer
			code := runLaunchWithDeps(
				context.Background(),
				launchOptions{projectPath: projectRoot, batch: testCase.batchRequested},
				projectRoot,
				&stdout,
				io.Discard,
				deps,
			)

			if code != 0 {
				t.Fatalf("exit code mismatch: %d", code)
			}
			response := decodeLaunchResponseFromOutput(t, stdout.String())
			if !response.AlreadyRunning || response.Message != testCase.expectedMessage {
				t.Fatalf("reuse response mismatch: got message %q want %q (%#v)", response.Message, testCase.expectedMessage, response)
			}
		})
	}
}

// Verifies the batch reuse message still carries the notes the readiness wait adds after it.
func TestExistingLaunchReadyMessageAppendsNotesAfterBatchMessage(t *testing.T) {
	message := existingLaunchReadyMessage(true, false, launchReadiness{safeModePromptIgnored: true})

	expected := launchAlreadyRunningBatchReadyMessage + " " + launchSafeModePromptIgnoredNote
	if message != expected {
		t.Fatalf("message mismatch: got %q want %q", message, expected)
	}
}

// Verifies a reused V2 batch Editor reached by plain launch says it runs in batch mode and keeps the V2 notice,
// while launch --batch, and plain launch reusing a GUI Editor, keep the plain V2 ready message.
func TestWaitForExistingV2LaunchReadinessWordsMessageForEditorAndRequestedMode(t *testing.T) {
	for _, testCase := range []struct {
		name            string
		reusedBatch     bool
		batchRequested  bool
		expectedMessage string
	}{
		{name: "PlainLaunchOverBatch_SaysBatchAndKeepsV2Notice", reusedBatch: true, batchRequested: false, expectedMessage: launchAlreadyRunningBatchReadyMessage + " " + launchV2Notice},
		{name: "BatchLaunchOverBatch_KeepsV2ReadyMessage", reusedBatch: true, batchRequested: true, expectedMessage: launchAlreadyRunningV2ReadyMessage},
		{name: "PlainLaunchOverGui_KeepsV2ReadyMessage", reusedBatch: false, batchRequested: false, expectedMessage: launchAlreadyRunningV2ReadyMessage},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			deps := defaultLaunchDeps()
			deps.focusUnityProcess = func(context.Context, int) error {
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
				&clicore.UnityProcess{Pid: 111, Batch: testCase.reusedBatch},
				testCase.batchRequested,
				&stdout,
				io.Discard,
				deps,
			)

			if code != 0 {
				t.Fatalf("exit code mismatch: %d", code)
			}
			response := decodeLaunchResponseFromOutput(t, stdout.String())
			if response.Message != testCase.expectedMessage {
				t.Fatalf("V2 reuse message mismatch: got %q want %q", response.Message, testCase.expectedMessage)
			}
		})
	}
}

// Verifies only a Linux run without an X display counts as lacking one: Unity on Linux opens the display even in
// batch mode, while macOS and Windows never need DISPLAY.
func TestLaunchLacksXDisplay(t *testing.T) {
	cases := []struct {
		name    string
		goos    string
		display string
		want    bool
	}{
		{name: "linux without DISPLAY", goos: "linux", display: "", want: true},
		{name: "linux with a blank DISPLAY", goos: "linux", display: "  ", want: true},
		{name: "linux with DISPLAY", goos: "linux", display: ":99", want: false},
		{name: "macOS without DISPLAY", goos: "darwin", display: "", want: false},
		{name: "Windows without DISPLAY", goos: "windows", display: "", want: false},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			if got := launchLacksXDisplay(testCase.goos, testCase.display); got != testCase.want {
				t.Fatalf("launchLacksXDisplay(%q, %q) = %v, want %v", testCase.goos, testCase.display, got, testCase.want)
			}
		})
	}
}

// Verifies a batch launch without graphics adds -nographics after the other batch switches and before the marker.
func TestBuildUnityLaunchArgsAddsNographicsForBatchWithoutGraphics(t *testing.T) {
	args := buildUnityLaunchArgs("/tmp/project", launchOptions{batch: true, noGraphics: true})
	expectedArgs := []string{"-projectPath", "/tmp/project", "-batchmode", "-ignorecompilererrors", "-nographics", "-launchedByUloop"}

	if !slices.Equal(args, expectedArgs) {
		t.Fatalf("batch Unity launch args without graphics mismatch: got %#v want %#v", args, expectedArgs)
	}
}

// Verifies a fresh batch launch with no X display starts without graphics and says so, with what it takes to
// render again, and that a GUI launch or a launch with a display reports nothing of the kind.
func TestRunLaunchReportsNoGraphicsOnlyForBatchWithoutXDisplay(t *testing.T) {
	cases := []struct {
		name          string
		batch         bool
		lacksDisplay  bool
		wantNoGraphic bool
	}{
		{name: "batch without a display", batch: true, lacksDisplay: true, wantNoGraphic: true},
		{name: "batch with a display", batch: true, lacksDisplay: false, wantNoGraphic: false},
		{name: "GUI without a display", batch: false, lacksDisplay: true, wantNoGraphic: false},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			deps := defaultLaunchDeps()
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
				return nil
			}
			deps.lacksXDisplay = func() bool {
				return testCase.lacksDisplay
			}

			projectRoot := createLaunchTestProject(t)
			var stdout bytes.Buffer
			code := runLaunchWithDeps(
				context.Background(),
				launchOptions{projectPath: projectRoot, editorVersion: "6000.0.0f1", batch: testCase.batch},
				projectRoot,
				&stdout,
				io.Discard,
				deps,
			)

			if code != 0 {
				t.Fatalf("exit code mismatch: %d\n%s", code, stdout.String())
			}
			response := decodeLaunchResponseFromOutput(t, stdout.String())
			if response.NoGraphics != testCase.wantNoGraphic {
				t.Fatalf("NoGraphics mismatch: got %v want %v (%#v)", response.NoGraphics, testCase.wantNoGraphic, response)
			}
			mentionsNoGraphics := strings.Contains(response.Message, "-nographics")
			if mentionsNoGraphics != testCase.wantNoGraphic {
				t.Fatalf("message mismatch for %s: %q", testCase.name, response.Message)
			}
			if testCase.wantNoGraphic && !strings.Contains(response.Message, "uloop launch --restart --batch") {
				t.Fatalf("message must say how to render again: %q", response.Message)
			}
		})
	}
}

// Verifies a V2 project's batch launch with no X display reports that its Editor runs without graphics too, since
// the -nographics switch does not depend on the package generation.
func TestRunLaunchV2ReportsNoGraphicsForBatchWithoutXDisplay(t *testing.T) {
	deps := isolatedLaunchTestDeps(t)
	deps.lacksXDisplay = func() bool {
		return true
	}
	projectRoot := createV2LaunchTestProject(t)
	var stdout bytes.Buffer

	code := runLaunchWithDeps(context.Background(), launchOptions{projectPath: projectRoot, batch: true}, projectRoot, &stdout, io.Discard, deps)

	if code != 0 {
		t.Fatalf("exit code mismatch: %d\n%s", code, stdout.String())
	}
	response := decodeLaunchResponseFromOutput(t, stdout.String())
	if !response.NoGraphics || !strings.Contains(response.Message, "-nographics") {
		t.Fatalf("V2 response does not report no graphics: %#v", response)
	}
}

// Verifies reusing a running Editor that was started with -nographics reports NoGraphics and how to render again,
// for launch --batch and plain launch on V3 and V2 projects, and that a reused Editor with graphics reports neither.
func TestRunLaunchReusedEditorReportsNoGraphics(t *testing.T) {
	cases := []struct {
		name           string
		v2             bool
		batchRequested bool
		noGraphics     bool
	}{
		{name: "V3 batch launch over an Editor without graphics", batchRequested: true, noGraphics: true},
		{name: "V3 plain launch over an Editor without graphics", batchRequested: false, noGraphics: true},
		{name: "V3 batch launch over an Editor with graphics", batchRequested: true, noGraphics: false},
		{name: "V2 batch launch over an Editor without graphics", v2: true, batchRequested: true, noGraphics: true},
		{name: "V2 plain launch over an Editor without graphics", v2: true, batchRequested: false, noGraphics: true},
		{name: "V2 batch launch over an Editor with graphics", v2: true, batchRequested: true, noGraphics: false},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			deps := isolatedLaunchTestDeps(t)
			deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
				return &clicore.UnityProcess{Pid: 111, Batch: true, NoGraphics: testCase.noGraphics}, nil
			}
			projectRoot := createLaunchTestProject(t)
			if testCase.v2 {
				projectRoot = createV2LaunchTestProject(t)
			}
			var stdout bytes.Buffer

			code := runLaunchWithDeps(
				context.Background(),
				launchOptions{projectPath: projectRoot, batch: testCase.batchRequested},
				projectRoot,
				&stdout,
				io.Discard,
				deps,
			)

			if code != 0 {
				t.Fatalf("exit code mismatch: %d\n%s", code, stdout.String())
			}
			response := decodeLaunchResponseFromOutput(t, stdout.String())
			if !response.AlreadyRunning || response.NoGraphics != testCase.noGraphics {
				t.Fatalf("reuse response mismatch: %#v", response)
			}
			says := strings.Contains(response.Message, "-nographics") &&
				strings.Contains(response.Message, "uloop launch --restart --batch")
			if says != testCase.noGraphics {
				t.Fatalf("message mismatch: %q", response.Message)
			}
		})
	}
}
