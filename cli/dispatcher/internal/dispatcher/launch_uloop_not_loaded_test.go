package dispatcher

import (
	"context"
	"encoding/json"
	"errors"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityprocess/unitydialog"
)

const (
	testCompileRequested = "[ScriptCompilation] Requested script compilation because: Assembly Definition File(s) changed"
	testCompileFailed    = "*** Tundra build failed (1.78 seconds), 320 items updated, 784 evaluated"
	testProjectLoaded    = "[Project] Loading completed in 10.481 seconds"
	testSafeModeEntered  = "Safe Mode: Only loading a subset of assemblies"
	testPackageError     = "Packages/com.example.input/Input.cs(2,44): error CS0246: The type or namespace name 'Missing' could not be found"
)

// launchedTestProject is a project on disk with the traces an Editor leaves while it opens it.
type launchedTestProject struct {
	t       *testing.T
	root    string
	logPath string
}

func newLaunchedTestProject(t *testing.T, logLines ...string) launchedTestProject {
	t.Helper()
	root := t.TempDir()
	project := launchedTestProject{t: t, root: root, logPath: filepath.Join(root, "Logs", "Editor.log")}
	project.write(project.logPath, strings.Join(logLines, "\n")+"\n")
	return project
}

func (project launchedTestProject) write(path string, content string) {
	project.t.Helper()
	if err := os.MkdirAll(filepath.Dir(path), 0o700); err != nil {
		project.t.Fatal(err)
	}
	if err := os.WriteFile(path, []byte(content), 0o600); err != nil {
		project.t.Fatal(err)
	}
}

func (project launchedTestProject) compileUloop() {
	project.write(filepath.Join(project.root, "Library", "ScriptAssemblies", uloopServerAssemblyName+".dll"), "")
}

func (project launchedTestProject) watch(settle time.Duration, now func() time.Time) *uloopLoadWatch {
	return &uloopLoadWatch{
		projectRoot: project.root,
		logPath:     func() string { return project.logPath },
		settle:      settle,
		now:         now,
	}
}

// Verifies the assembly that launch looks for is one the package has. Under another name it would be missing from every
// project, and launch would give up on Editors that are only slow.
func TestUloopServerAssemblyIsInThePackage(t *testing.T) {
	path := filepath.Join("..", "..", "..", "..", "Packages", "src", "Editor", "CompositionRoot", uloopServerAssemblyName+".asmdef")
	content, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	var definition struct {
		Name string `json:"name"`
	}
	if err := json.Unmarshal(content, &definition); err != nil {
		t.Fatal(err)
	}
	if definition.Name != uloopServerAssemblyName {
		t.Fatalf("assembly name = %q, launch looks for %q", definition.Name, uloopServerAssemblyName)
	}
}

// silentServer is a look at an Editor whose server does not answer while its log can be read.
var silentServer = launchStallReading{editorLogKnown: true}

// Verifies the watch gives up only after uloop's code has been missing from a loaded project for the settle time, and
// then names the compile errors and the log they come from.
func TestUloopLoadWatchGivesUpOnceUloopStaysMissing(t *testing.T) {
	project := newLaunchedTestProject(t, testCompileRequested, testPackageError, testCompileFailed, testProjectLoaded)
	clock := time.Unix(1_700_000_000, 0)
	watch := project.watch(10*time.Second, func() time.Time { return clock })

	for range 2 {
		if reason := watch.look(silentServer); reason != nil {
			t.Fatalf("gave up before the settle time: %v", reason)
		}
		clock = clock.Add(5 * time.Second)
	}
	reason := watch.look(silentServer)

	var notLoaded launchUloopNotLoadedError
	if !errors.As(reason, &notLoaded) {
		t.Fatalf("reason = %v, want uloop not loaded", reason)
	}
	if !slices.Equal(notLoaded.compileErrors, []string{testPackageError}) || notLoaded.editorLogPath != project.logPath {
		t.Fatalf("reason = %+v", notLoaded)
	}
}

// Verifies the watch waits on whenever uloop can still come up: its code compiled, the project is still loading, a
// compile is running, the server answers, or there is no log to read.
func TestUloopLoadWatchWaitsWhileUloopCanStillComeUp(t *testing.T) {
	for name, testCase := range map[string]struct {
		logLines      []string
		uloopCompiled bool
		look          launchStallReading
	}{
		"only other code fails to compile": {
			logLines: []string{testCompileRequested, testPackageError, testCompileFailed, testProjectLoaded}, uloopCompiled: true, look: silentServer,
		},
		"still loading":   {logLines: []string{testCompileRequested, testPackageError, testCompileFailed}, look: silentServer},
		"compiling again": {logLines: []string{testProjectLoaded, testCompileRequested}, look: silentServer},
		"server answers":  {logLines: []string{testProjectLoaded}, look: launchStallReading{mainThreadStallSeconds: 1}},
	} {
		t.Run(name, func(t *testing.T) {
			project := newLaunchedTestProject(t, testCase.logLines...)
			if testCase.uloopCompiled {
				project.compileUloop()
			}
			clock := time.Unix(1_700_000_000, 0)
			watch := project.watch(10*time.Second, func() time.Time { return clock })

			for range 5 {
				if reason := watch.look(testCase.look); reason != nil {
					t.Fatalf("gave up: %v", reason)
				}
				clock = clock.Add(10 * time.Second)
			}
		})
	}
}

// Verifies Safe Mode counts as uloop missing although its compiled code is still on disk, because Unity loads no packages
// there.
func TestUloopLoadWatchGivesUpInSafeMode(t *testing.T) {
	project := newLaunchedTestProject(t, testPackageError, testCompileFailed, testSafeModeEntered, testProjectLoaded)
	project.compileUloop()

	reason := project.watch(0, time.Now).look(silentServer)

	var notLoaded launchUloopNotLoadedError
	if !errors.As(reason, &notLoaded) || !notLoaded.inSafeMode || !slices.Equal(notLoaded.compileErrors, []string{testPackageError}) {
		t.Fatalf("reason = %+v, want uloop not loaded in Safe Mode", reason)
	}
}

// Verifies a log last written before launch started the Editor is not read: it is the one of the session before, which
// stays in place until the new Editor opens its own.
func TestUloopLoadWatchIgnoresTheLogOfAnEarlierSession(t *testing.T) {
	project := newLaunchedTestProject(t, testPackageError, testCompileFailed, testProjectLoaded)
	watch := project.watch(0, time.Now)
	watch.editorStartedAt = time.Now()
	if err := os.Chtimes(project.logPath, time.Time{}, watch.editorStartedAt.Add(-time.Minute)); err != nil {
		t.Fatal(err)
	}

	if reason := watch.look(silentServer); reason != nil {
		t.Fatalf("gave up over the log of an earlier session: %v", reason)
	}

	if err := os.Chtimes(project.logPath, time.Time{}, watch.editorStartedAt.Add(time.Minute)); err != nil {
		t.Fatal(err)
	}
	if reason := watch.look(silentServer); reason == nil {
		t.Fatal("did not read the log of the started Editor")
	}
}

// Verifies the log of an Editor that was running already is read, although that Editor opened it before it took the
// project and still holds it open. Windows documents the time of a file as final only once its writer has closed it.
func TestUloopLoadWatchReadsALogThatItsEditorHoldsOpen(t *testing.T) {
	project := newLaunchedTestProject(t)
	openedAt := time.Now().Add(-time.Hour)
	if err := os.Chtimes(project.logPath, openedAt, openedAt); err != nil {
		t.Fatal(err)
	}
	log, err := os.OpenFile(project.logPath, os.O_WRONLY|os.O_APPEND, 0)
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _ = log.Close() }()
	lines := []string{testCompileRequested, testPackageError, testCompileFailed, testProjectLoaded}
	if _, err := log.WriteString(strings.Join(lines, "\n") + "\n"); err != nil {
		t.Fatal(err)
	}
	watch := project.watch(0, time.Now)
	watch.editorStartedAt = openedAt.Add(time.Minute)

	if reason := watch.look(silentServer); reason == nil {
		t.Fatal("the log of the running Editor was taken for one of an earlier session")
	}
}

// Verifies the settle time starts again after a compile that ran in between, since that compile could have brought uloop.
func TestUloopLoadWatchStartsOverAfterAnotherCompile(t *testing.T) {
	loaded := []string{testCompileRequested, testPackageError, testCompileFailed, testProjectLoaded}
	project := newLaunchedTestProject(t, loaded...)
	clock := time.Unix(1_700_000_000, 0)
	watch := project.watch(10*time.Second, func() time.Time { return clock })
	steps := []struct {
		name string
		// waited is how much time passed before this look.
		waited time.Duration
		// logged is what Unity wrote since the project was loaded.
		logged []string
		ends   bool
	}{
		{name: "missing for the first time"},
		{name: "compiling again", waited: 9 * time.Second, logged: []string{testCompileRequested}},
		{name: "that compile failed too", waited: time.Second, logged: []string{testCompileRequested, testPackageError, testCompileFailed}},
		{name: "missing since then", waited: 10 * time.Second, logged: []string{testCompileRequested, testPackageError, testCompileFailed}, ends: true},
	}
	for _, step := range steps {
		clock = clock.Add(step.waited)
		project.write(project.logPath, strings.Join(append(slices.Clone(loaded), step.logged...), "\n")+"\n")

		if reason := watch.look(silentServer); (reason != nil) != step.ends {
			t.Fatalf("%s: reason = %v, want an end: %v", step.name, reason, step.ends)
		}
	}
}

// Verifies how long uloop must be missing: longer for an Editor with a window that was running already, because launch
// has only just made it look for changed files.
func TestUloopLoadWatchSettleTime(t *testing.T) {
	for name, testCase := range map[string]struct {
		editor launchWatchedEditor
		batch  bool
		want   time.Duration
	}{
		"started here":            {editor: launchWatchedEditor{startedHere: true}, want: launchUloopMissingSettle},
		"batch Editor, running":   {batch: true, want: launchUloopMissingSettle},
		"window, already running": {want: launchUloopMissingAfterFocusSettle},
	} {
		t.Run(name, func(t *testing.T) {
			if watch := newUloopLoadWatch("/project", testCase.editor, testCase.batch, launchDeps{now: time.Now}); watch.settle != testCase.want {
				t.Fatalf("settle = %v, want %v", watch.settle, testCase.want)
			}
		})
	}
}

// waitUntilStopped stands in for the readiness wait of a server that never comes up.
func waitUntilStopped(
	ctx context.Context, _ string, _ time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule, _ clicore.EditorLookup,
) error {
	select {
	case <-ctx.Done():
		return ctx.Err()
	case <-time.After(5 * time.Second):
		return errors.New("nothing ended the wait")
	}
}

// uloopMissingDeps are launch deps whose clock runs a minute per reading, so the settle time passes within two looks.
func uloopMissingDeps(t *testing.T) launchDeps {
	deps := isolatedLaunchTestDeps(t)
	deps.launchStallWatchInterval = time.Millisecond
	deps.readMainThreadStall = func(context.Context, string) (float64, bool) { return 0, false }
	clock := time.Now()
	deps.now = func() time.Time {
		clock = clock.Add(time.Minute)
		return clock
	}
	return deps
}

// Verifies the launch wait ends with the compile errors as soon as the watch gives up, instead of running out its time.
func TestWaitForLaunchReadinessEndsWhenUloopIsNotLoaded(t *testing.T) {
	project := newLaunchedTestProject(t, testCompileRequested, testPackageError, testCompileFailed, testProjectLoaded)
	deps := uloopMissingDeps(t)
	deps.waitForToolReadiness = waitUntilStopped

	_, err := waitForLaunchReadinessWatchingStall(context.Background(), project.root, false, true,
		launchWatchedEditor{pid: 4321, startedHere: true, logFile: project.logPath}, func(string) {}, deps)

	var notLoaded launchUloopNotLoadedError
	if !errors.As(err, &notLoaded) || !slices.Equal(notLoaded.compileErrors, []string{testPackageError}) || !notLoaded.batch {
		t.Fatalf("err = %#v, want uloop not loaded with the compile error", err)
	}
}

// Verifies a wait that pressed Ignore on the Safe Mode prompt and then gave up on uloop says that it pressed.
func TestWaitForLaunchReadinessReportsTheSafeModePressWhenUloopIsNotLoaded(t *testing.T) {
	project := newLaunchedTestProject(t, testCompileRequested, testPackageError, testCompileFailed, testProjectLoaded)
	deps := uloopMissingDeps(t)
	promptDeps, presses := safeModePromptLaunchDeps(t, []unitydialog.Dialog{safeModePromptDialog()}, nil)
	deps.lookForDialogs = promptDeps.lookForDialogs
	deps.answerDialog = promptDeps.answerDialog
	pressed := make(chan struct{})
	deps.readMainThreadStall = func(context.Context, string) (float64, bool) {
		<-pressed
		return 0, false
	}
	deps.waitForToolReadiness = func(
		ctx context.Context, projectRoot string, timeout time.Duration,
		find clicore.DialogFinder, schedule clicore.DialogLookSchedule, lookup clicore.EditorLookup,
	) error {
		_, err := find(ctx)
		close(pressed)
		if err != nil {
			return err
		}
		return waitUntilStopped(ctx, projectRoot, timeout, find, schedule, lookup)
	}

	_, err := waitForLaunchReadinessWatchingStall(context.Background(), project.root, false, false,
		launchWatchedEditor{pid: 4321, startedHere: true, logFile: project.logPath}, func(string) {}, deps)

	assertOneIgnorePressOnThePrompt(t, presses)
	var notLoaded launchUloopNotLoadedError
	if !errors.As(err, &notLoaded) || !notLoaded.safeModePromptIgnored {
		t.Fatalf("err = %#v, want uloop not loaded with the pressed prompt", err)
	}
}

// Verifies the answer knows whether launch could bring the Editor's window to the front.
func TestUloopLoadWatchKnowsWhetherAWindowCanBeRaised(t *testing.T) {
	for _, canFocus := range []bool{true, false} {
		project := newLaunchedTestProject(t, testProjectLoaded)
		deps := uloopMissingDeps(t)
		deps.canFocusUnity = canFocus
		watch := newUloopLoadWatch(project.root, launchWatchedEditor{logFile: project.logPath}, false, deps)
		watch.settle = 0

		var notLoaded launchUloopNotLoadedError
		if reason := watch.look(silentServer); !errors.As(reason, &notLoaded) || notLoaded.windowStaysBehind == canFocus {
			t.Fatalf("reason = %#v, want windowStaysBehind %v", reason, !canFocus)
		}
	}
}

// Verifies another end of the wait keeps its own answer although uloop is missing too: the Editor exited, or launch was
// cancelled.
func TestWaitForLaunchReadinessKeepsAnotherEndOverAMissingUloop(t *testing.T) {
	cancelled, cancel := context.WithCancel(context.Background())
	cancel()
	for name, testCase := range map[string]struct {
		ctx    context.Context
		end    func(context.Context) error
		isKept func(error) bool
	}{
		"Editor exited": {
			ctx: context.Background(),
			end: func(context.Context) error { return clierrors.UnityNotRunningError{} },
			isKept: func(err error) bool {
				var notRunning clierrors.UnityNotRunningError
				return errors.As(err, &notRunning)
			},
		},
		"launch cancelled": {
			ctx:    cancelled,
			end:    context.Context.Err,
			isKept: func(err error) bool { return errors.Is(err, context.Canceled) },
		},
	} {
		t.Run(name, func(t *testing.T) {
			project := newLaunchedTestProject(t, testProjectLoaded)
			deps := uloopMissingDeps(t)
			deps.waitForToolReadiness = func(
				ctx context.Context, _ string, _ time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule, _ clicore.EditorLookup,
			) error {
				<-ctx.Done()
				return testCase.end(ctx)
			}

			_, err := waitForLaunchReadinessWatchingStall(testCase.ctx, project.root, false, true,
				launchWatchedEditor{pid: 4321, startedHere: true, logFile: project.logPath}, func(string) {}, deps)

			if !testCase.isKept(err) {
				t.Fatalf("err = %v", err)
			}
		})
	}
}

// Verifies the answer shows the first compile errors and how many there are, puts those outside Assets first because
// uloop's code depends on nothing in Assets, whichever way the platform writes a path, and says how to go on with and
// without a window, and with one that uloop cannot bring to the front.
func TestLaunchUloopNotLoadedErrorNamesTheCompileErrors(t *testing.T) {
	compileErrors := []string{}
	for _, file := range []string{"Assets/A", "Assets/B", "Assets/C", `Assets\D`, `Assets\E`, `Assets\F`} {
		compileErrors = append(compileErrors, file+".cs(1,1): error CS0103: The name 'x' does not exist")
	}
	compileErrors = append(compileErrors, testPackageError)
	for name, testCase := range map[string]struct {
		batch             bool
		windowStaysBehind bool
		// wantCommands are the commands of the actions after the first one, which asks for the repair.
		wantCommands []string
	}{
		"window":                         {wantCommands: []string{"`uloop launch`", "`uloop launch --restart`"}},
		"window that uloop cannot raise": {windowStaysBehind: true, wantCommands: []string{"`uloop launch --restart`"}},
		"batch":                          {batch: true, wantCommands: []string{"`uloop launch --restart --batch`"}},
		"batch where windows stay behind": {
			batch: true, windowStaysBehind: true, wantCommands: []string{"`uloop launch --restart --batch`"},
		},
	} {
		t.Run(name, func(t *testing.T) {
			err := launchUloopNotLoadedError{
				projectRoot: "/project", batch: testCase.batch, windowStaysBehind: testCase.windowStaysBehind,
				compileErrors: compileErrors, editorLogPath: "/logs/Editor.log",
			}

			cliError := err.ToCLIError(clierrors.ErrorContext{Command: clicore.LaunchCommandName})

			shown, _ := cliError.Details["CompileErrors"].([]string)
			if cliError.ErrorCode != "ULOOP_NOT_LOADED" || len(shown) != launchShownCompileErrors || shown[0] != testPackageError ||
				shown[1] != compileErrors[0] || cliError.Details["CompileErrorCount"] != len(compileErrors) ||
				cliError.Details["EditorLog"] != "/logs/Editor.log" {
				t.Fatalf("code %s, details %#v", cliError.ErrorCode, cliError.Details)
			}
			if !strings.Contains(cliError.Message, "because of compile errors") {
				t.Fatalf("message = %q", cliError.Message)
			}
			assertLaterActionsName(t, cliError.NextActions, testCase.wantCommands)
		})
	}
}

// assertLaterActionsName checks that each action after the first names its command, and that there is no other action.
func assertLaterActionsName(t *testing.T, actions []string, commands []string) {
	t.Helper()
	if len(actions) != len(commands)+1 {
		t.Fatalf("actions = %#v, want one repair and %q", actions, commands)
	}
	for index, command := range commands {
		if !strings.Contains(actions[index+1], command) {
			t.Fatalf("actions = %#v, want %s in action %d", actions, command, index+2)
		}
	}
}

// Verifies the answer for Safe Mode names it and offers both ways out: repairing the errors, or opening the project
// with them.
func TestLaunchUloopNotLoadedErrorInSafeMode(t *testing.T) {
	err := launchUloopNotLoadedError{inSafeMode: true, compileErrors: []string{testPackageError}}

	cliError := err.ToCLIError(clierrors.ErrorContext{Command: clicore.LaunchCommandName})

	if !strings.Contains(cliError.Message, "Safe Mode") {
		t.Fatalf("message = %q", cliError.Message)
	}
	assertLaterActionsName(t, cliError.NextActions, []string{"`uloop launch`", "`uloop launch --restart`"})
	if !strings.Contains(cliError.NextActions[2], "with its errors") {
		t.Fatalf("last action = %q, want the way to open the project with its errors", cliError.NextActions[2])
	}
}

// Verifies a project that lacks the uloop package while Unity is in Safe Mode is told about both, because uloop loads only
// once both are repaired.
func TestLaunchUloopNotLoadedErrorInSafeModeWithoutThePackage(t *testing.T) {
	err := launchUloopNotLoadedError{inSafeMode: true, packageMissing: true, compileErrors: []string{testPackageError}}

	cliError := err.ToCLIError(clierrors.ErrorContext{Command: clicore.LaunchCommandName})

	if !strings.Contains(cliError.Message, "does not contain the uloop package") || !strings.Contains(cliError.Message, "Safe Mode") {
		t.Fatalf("message = %q", cliError.Message)
	}
	if !strings.Contains(cliError.NextActions[0], "`uloop package install`") {
		t.Fatalf("first action = %q, want the install step", cliError.NextActions[0])
	}
	assertLaterActionsName(t, cliError.NextActions, []string{"Details.CompileErrors", "`uloop launch`", "`uloop launch --restart`"})
}

// Verifies a project without the uloop package is told to install it, and that the answer claims this only when Unity's
// own list of the project's packages lacks it.
func TestLaunchUloopNotLoadedErrorOfAProjectWithoutThePackage(t *testing.T) {
	for name, testCase := range map[string]struct {
		lockFile    string
		wantInstall bool
	}{
		"package not listed": {lockFile: `{"dependencies":{"com.unity.ugui":{"version":"1.0.0"}}}`, wantInstall: true},
		"package listed":     {lockFile: `{"dependencies":{"io.github.hatayama.uloopmcp":{"version":"3.0.0"}}}`},
		"no list":            {},
		"unreadable list":    {lockFile: `{`},
	} {
		t.Run(name, func(t *testing.T) {
			project := newLaunchedTestProject(t, testProjectLoaded)
			if testCase.lockFile != "" {
				project.write(filepath.Join(project.root, "Packages", "packages-lock.json"), testCase.lockFile)
			}
			reason := project.watch(0, time.Now).look(silentServer)
			var notLoaded launchUloopNotLoadedError
			if !errors.As(reason, &notLoaded) {
				t.Fatalf("reason = %v, want uloop not loaded", reason)
			}

			cliError := notLoaded.ToCLIError(clierrors.ErrorContext{Command: clicore.LaunchCommandName})

			saysInstall := strings.Contains(strings.Join(cliError.NextActions, " "), "`uloop package install`")
			if saysInstall != testCase.wantInstall || saysInstall != strings.Contains(cliError.Message, "does not contain the uloop package") {
				t.Fatalf("message %q, actions %#v, want the install step: %v", cliError.Message, cliError.NextActions, testCase.wantInstall)
			}
			if _, found := cliError.Details["CompileErrors"]; found || cliError.Details["EditorLog"] != project.logPath {
				t.Fatalf("details = %#v", cliError.Details)
			}
		})
	}
}

// Verifies the answer reports a Safe Mode prompt that launch pressed on the way, as every other end of the wait does.
func TestLaunchUloopNotLoadedErrorCarriesTheSafeModePress(t *testing.T) {
	pressed := launchUloopNotLoadedError{safeModePromptIgnored: true}.ToCLIError(clierrors.ErrorContext{})
	if pressed.Details["SafeModePromptIgnored"] != true {
		t.Fatalf("details = %#v", pressed.Details)
	}
	notPressed := launchUloopNotLoadedError{}.ToCLIError(clierrors.ErrorContext{})
	if _, found := notPressed.Details["SafeModePromptIgnored"]; found {
		t.Fatalf("details = %#v", notPressed.Details)
	}
}
