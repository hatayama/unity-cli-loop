package dispatcher

import (
	"bytes"
	"context"
	"errors"
	"path/filepath"
	"slices"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorsetup"
)

const projectTestEditorVersion = "2022.3.0f1"

// editorShelf stands in for the Editors of a machine that has none at first.
type editorShelf struct {
	// installed are the versions that were installed, in order.
	installed []string
	// newest is what is installed when no version is named.
	newest  string
	failure error
	// remark is what there is to say about each installed Editor.
	remark string
	// executable is the path of every Editor on the shelf.
	executable string
}

// put makes deps look for Editors on the shelf and install missing ones there.
func (shelf *editorShelf) put(t *testing.T, deps *launchDeps) {
	t.Helper()
	shelf.executable = fakeUnityExecutablePath(t)
	deps.resolveUnityExecutablePath = func(version string) (string, error) {
		if !slices.Contains(shelf.installed, version) {
			return noEditorInstalled(version)
		}
		return shelf.executable, nil
	}
	deps.installEditor = func(_ context.Context, version string, report func(string)) (editorsetup.Installed, error) {
		if shelf.failure != nil {
			return editorsetup.Installed{}, shelf.failure
		}
		if version == "" {
			version = shelf.newest
		}
		report("Downloading Unity " + version)
		shelf.installed = append(shelf.installed, version)
		return editorsetup.Installed{Version: version, Remark: shelf.remark}, nil
	}
}

// noNewestEditor is createProjectDeps.findNewestEditor on a machine without an Editor.
func noNewestEditor() (editorinstall.Editor, error) {
	return editorinstall.Editor{}, editorinstall.NotFoundError{}
}

func launchInTest(projectRoot string, deps launchDeps, args ...string) createProjectCall {
	var stdout, stderr bytes.Buffer
	_, code := tryHandleLaunchRequestWithDeps(
		context.Background(), append([]string{clicore.LaunchCommandName, projectRoot}, args...), projectRoot, "", &stdout, &stderr, deps)
	return createProjectCall{code: code, stdout: stdout.String(), stderr: stderr.String()}
}

func TestLaunchInstallsAMissingEditorAndStartsIt(t *testing.T) {
	// Verifies that the version the project needs is installed once and started, and that the reader sees how far it is and
	// what there is to say about the Editor.
	projectRoot := createVersionedLaunchTestProject(t)
	deps := isolatedLaunchTestDeps(t)
	starts := countEditorStarts(t, &deps)
	shelf := &editorShelf{remark: "no modules"}
	shelf.put(t, &deps)

	call := launchInTest(projectRoot, deps, "--install-editor")

	if call.code != 0 || *starts != 1 || !slices.Equal(shelf.installed, []string{projectTestEditorVersion}) {
		t.Fatalf("code %d, %d starts, installed %q\n%s", call.code, *starts, shelf.installed, call.stderr)
	}
	for _, line := range []string{"Downloading Unity " + projectTestEditorVersion, "Installed Unity " + projectTestEditorVersion + "\nno modules"} {
		if !strings.Contains(call.stdout, line+"\n") {
			t.Fatalf("the output lacks %q:\n%s", line, call.stdout)
		}
	}
}

func TestLaunchLooksAgainForTheEditorAfterAnInstallation(t *testing.T) {
	// Verifies that a project which was opened during the minutes of an installation is not opened a second time.
	projectRoot := createVersionedLaunchTestProject(t)
	deps := isolatedLaunchTestDeps(t)
	starts := countEditorStarts(t, &deps)
	shelf := &editorShelf{}
	shelf.put(t, &deps)
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		if len(shelf.installed) == 0 {
			return nil, nil
		}
		return &clicore.UnityProcess{Pid: 333}, nil
	}

	call := launchInTest(projectRoot, deps, "--install-editor")

	if call.code != 0 || *starts != 0 || !strings.Contains(call.stdout, `"AlreadyRunning":true`) {
		t.Fatalf("code %d, %d starts\n%s%s", call.code, *starts, call.stdout, call.stderr)
	}
}

func TestLaunchDeletesTheRecoveryFolderOnlyBeforeAnInstallation(t *testing.T) {
	// Verifies that recovery files which Unity writes during the minutes of an installation survive --delete-recovery.
	projectRoot := createVersionedLaunchTestProject(t)
	deps := isolatedLaunchTestDeps(t)
	countEditorStarts(t, &deps)
	(&editorShelf{}).put(t, &deps)
	folder := filepath.Join(projectRoot, "Assets", "_Recovery")
	writeVerifyProjectFile(t, filepath.Join(folder, "old.unity"), "")
	install := deps.installEditor
	deps.installEditor = func(ctx context.Context, version string, report func(string)) (editorsetup.Installed, error) {
		writeVerifyProjectFile(t, filepath.Join(folder, "new.unity"), "")
		return install(ctx, version, report)
	}

	call := launchInTest(projectRoot, deps, "--delete-recovery", "--install-editor")

	left, err := filepath.Glob(filepath.Join(folder, "*"))
	if err != nil || call.code != 0 || len(left) != 1 || filepath.Base(left[0]) != "new.unity" {
		t.Fatalf("code %d, left %q, %v\n%s", call.code, left, err, call.stderr)
	}
}

func TestAnInterruptionDuringAnInstallationStopsWhatFollows(t *testing.T) {
	// Verifies for both commands that nothing follows when the caller stopped the command too late to stop the
	// installation itself, and that the error says what has been done.
	machine := newCreateProjectMachine(t)
	starts := countEditorStarts(t, &machine.deps.launch)
	(&editorShelf{}).put(t, &machine.deps.launch)
	ctx := context.Background()
	install := machine.deps.launch.installEditor
	stop := func() {}
	machine.deps.launch.installEditor = func(ctx context.Context, version string, report func(string)) (editorsetup.Installed, error) {
		stop()
		return install(ctx, version, report)
	}
	projectRoot := createVersionedLaunchTestProject(t)
	commands := map[string]func(context.Context) createProjectCall{
		"launch": func(ctx context.Context) createProjectCall {
			var stdout, stderr bytes.Buffer
			_, code := tryHandleLaunchRequestWithDeps(
				ctx, []string{clicore.LaunchCommandName, projectRoot, "--install-editor"}, projectRoot, "", &stdout, &stderr, machine.deps.launch)
			return createProjectCall{code: code, stdout: stdout.String(), stderr: stderr.String()}
		},
		"create-project": func(ctx context.Context) createProjectCall {
			return machine.runUntil(ctx, filepath.Join(t.TempDir(), "game"), "--editor-version", testEditorVersion, "--install-editor")
		},
	}
	for name, run := range commands {
		t.Run(name, func(t *testing.T) {
			interrupted, cancel := context.WithCancel(ctx)
			defer cancel()
			stop = cancel

			failure := run(interrupted).failure(t)

			if failure.ErrorCode != "INTERRUPTED" || !strings.Contains(failure.Message, "was installed. The command was interrupted before") ||
				!strings.Contains(failure.NextActions[0], "go on with the installed Editor") {
				t.Errorf("got %+v", failure)
			}
			if *starts != 0 || len(machine.requests) != 0 {
				t.Errorf("%d starts, %d projects", *starts, len(machine.requests))
			}
		})
	}
}

func TestAnInterruptionAfterAnInstallationKeepsItsCause(t *testing.T) {
	// Verifies that a caller can still tell from the error that the user stopped the command.
	err := error(interruptedAfterInstallationError{version: testEditorVersion, cause: context.Canceled})

	if !errors.Is(err, context.Canceled) {
		t.Fatalf("%v lost its cause", err)
	}
}

func TestLaunchInstallsNothingItDoesNotNeed(t *testing.T) {
	// Verifies that the option downloads nothing when the Editor is installed, when the project is open already, and when
	// Unity is only to be quit.
	running := &clicore.UnityProcess{Pid: 333}
	cases := map[string]struct {
		installed []string
		running   *clicore.UnityProcess
		args      []string
	}{
		"installed": {installed: []string{projectTestEditorVersion}},
		"open":      {running: running},
		"quit":      {args: []string{"--quit"}},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			deps := isolatedLaunchTestDeps(t)
			refuseInstallation := deps.installEditor
			(&editorShelf{installed: testCase.installed}).put(t, &deps)
			deps.installEditor = refuseInstallation
			deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) { return testCase.running, nil }
			deps.findRunningUnityProcessDefinitively = deps.findRunningUnityProcess

			call := launchInTest(createVersionedLaunchTestProject(t), deps, append(testCase.args, "--install-editor")...)

			if call.code != 0 {
				t.Fatalf("code %d\n%s", call.code, call.stderr)
			}
		})
	}
}

func TestLaunchKeepsTheRunningEditorWhenAnInstallationFails(t *testing.T) {
	// Verifies that the reason of a failed installation reaches the caller, and that the Editor which was to be restarted
	// still runs: isolated deps fail the test when launch stops one.
	deps := isolatedLaunchTestDeps(t)
	starts := countEditorStarts(t, &deps)
	(&editorShelf{failure: errors.New("disk full")}).put(t, &deps)
	deps.requestUnityQuit = func(context.Context, string) bool {
		t.Fatal("asked the running Editor to quit")
		return false
	}
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) {
		return &clicore.UnityProcess{Pid: 333}, nil
	}

	call := launchInTest(createVersionedLaunchTestProject(t), deps, "--restart", "--install-editor")

	if failure := call.failure(t); !strings.Contains(failure.Message+toText(failure.Details), "disk full") || *starts != 0 {
		t.Fatalf("%d starts, got %+v", *starts, failure)
	}
}

func TestAMissingEditorIsOfferedOnlyWhereItCanBeInstalled(t *testing.T) {
	// Verifies what the error says about the option for both commands: it is offered where it works and was not given, it
	// is refused where it was given and does not work, and nobody hears of it otherwise.
	const offer = "If the user agrees to a download of several GB, run the same command again with `--install-editor`"
	const refusal = "`--install-editor` works only on macOS and Windows"
	cases := map[string]struct {
		canInstall  bool
		version     string
		args        []string
		wantOffer   bool
		wantRefusal bool
	}{
		"not given":                   {canInstall: true, version: testEditorVersion, wantOffer: true},
		"given elsewhere":             {version: testEditorVersion, args: []string{"--install-editor"}, wantRefusal: true},
		"not given elsewhere":         {version: testEditorVersion},
		"version that cannot be one":  {canInstall: true, version: "6000.0"},
		"given for no usable version": {canInstall: true, version: "6000.0", args: []string{"--install-editor"}},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			args := append([]string{"--editor-version", testCase.version}, testCase.args...)
			launch := isolatedLaunchTestDeps(t)
			launch.resolveUnityExecutablePath = noEditorInstalled
			launch.canInstallEditor = testCase.canInstall
			machine := newCreateProjectMachine(t)
			machine.deps.launch = launch
			machine.deps.launch.lacksXDisplay = func() bool { return false }

			for _, failure := range []clierrors.CLIError{
				launchInTest(createVersionedLaunchTestProject(t), launch, args...).failure(t),
				machine.run(append([]string{filepath.Join(t.TempDir(), "game")}, args...)...).failure(t),
			} {
				if failure.ErrorCode != errorCodeUnityEditorNotInstalled {
					t.Fatalf("got %+v", failure)
				}
				if got := strings.HasPrefix(failure.NextActions[0], offer); got != testCase.wantOffer {
					t.Errorf("%s: offered %t: %q", failure.Command, got, failure.NextActions)
				}
				if got := strings.Contains(failure.Message, refusal); got != testCase.wantRefusal {
					t.Errorf("%s: refused %t: %q", failure.Command, got, failure.Message)
				}
			}
		})
	}
}

func TestTheOfferSaysWhenTheUserIsNeeded(t *testing.T) {
	// Verifies that the reader learns before the download of the dialog that only a person can confirm, and only on the
	// system that shows one.
	for goos, want := range map[string]bool{"windows": true, "darwin": false} {
		if action := installOfferAction("Unity "+testEditorVersion, goos); strings.Contains(action, "confirm") != want {
			t.Errorf("%s: %q", goos, action)
		}
	}
}

func TestLaunchTellsAnUnfinishedEditorFromAMissingOne(t *testing.T) {
	// Verifies that an Editor whose installer has not finished is not started, that the reader is told to wait first, and
	// that the option installs it all the same.
	projectRoot := createVersionedLaunchTestProject(t)
	deps := isolatedLaunchTestDeps(t)
	starts := countEditorStarts(t, &deps)
	shelf := &editorShelf{}
	shelf.put(t, &deps)
	resolve := deps.resolveUnityExecutablePath
	deps.resolveUnityExecutablePath = func(version string) (string, error) {
		if len(shelf.installed) == 0 {
			return "", editorinstall.NotFoundError{Version: version, IsUnfinished: true}
		}
		return resolve(version)
	}

	failure := launchInTest(projectRoot, deps).failure(t)

	if failure.ErrorCode != errorCodeUnityEditorNotInstalled || !strings.Contains(failure.Message, "not completely installed") ||
		!strings.Contains(failure.NextActions[0], "wait a few minutes") || !strings.Contains(failure.NextActions[1], "--install-editor") {
		t.Fatalf("got %+v", failure)
	}
	if call := launchInTest(projectRoot, deps, "--install-editor"); call.code != 0 || *starts != 1 {
		t.Fatalf("code %d, %d starts\n%s", call.code, *starts, call.stderr)
	}
}

func TestCreateProjectOffersNoInstallationThatWouldNotHelp(t *testing.T) {
	// Verifies that a missing version the uloop package does not support is refused for that reason: the project could
	// not be finished after its installation either.
	machine := newCreateProjectMachine(t)
	machine.deps.launch.resolveUnityExecutablePath = noEditorInstalled

	failure := machine.run(filepath.Join(t.TempDir(), "game"), "--editor-version", "2021.3.1f1").failure(t)

	if failure.ErrorCode != clierrors.ErrorCodeInvalidArgument || strings.Contains(strings.Join(failure.NextActions, " "), "--install-editor") {
		t.Fatalf("got %+v", failure)
	}
}

func TestCreateProjectWithoutAnyEditorNamesEveryWay(t *testing.T) {
	// Verifies that a machine without any Editor is offered the installation first and Unity Hub as well, for a user who
	// does not agree to the download.
	machine := newCreateProjectMachine(t)
	machine.deps.createProject.findNewestEditor = noNewestEditor

	failure := machine.run(filepath.Join(t.TempDir(), "game")).failure(t)

	if len(failure.NextActions) != 2 || !strings.Contains(failure.NextActions[0], "--install-editor") || !strings.Contains(failure.NextActions[1], "Unity Hub") {
		t.Fatalf("got %+v", failure)
	}
}

func TestCreateProjectEndsAnInstallationThatWasBegun(t *testing.T) {
	// Verifies that a machine whose only Editor is not complete is not told that it has none, that the reader learns to
	// wait first, and that the option installs that Editor and not the newest one. One that is of no use for a project
	// does not count.
	cases := map[string]struct {
		unfinished string
		want       string
		wantToSay  bool
	}{
		"usable":  {unfinished: testEditorVersion, want: testEditorVersion, wantToSay: true},
		"too old": {unfinished: "2021.3.1f1", want: "6000.9.1f1"},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			machine := newCreateProjectMachine(t)
			shelf := &editorShelf{newest: "6000.9.1f1"}
			shelf.put(t, &machine.deps.launch)
			machine.versions[shelf.executable] = testCase.want
			machine.deps.createProject.findNewestEditor = func() (editorinstall.Editor, error) {
				return editorinstall.Editor{}, editorinstall.NotFoundError{Version: testCase.unfinished, IsUnfinished: true}
			}

			failure := machine.run(filepath.Join(t.TempDir(), "game")).failure(t)

			saysSo := strings.Contains(failure.Message, "Unity "+testCase.unfinished+", is not completely installed") &&
				strings.Contains(failure.NextActions[0], "wait a few minutes") && strings.Contains(failure.NextActions[1], "installs Unity "+testCase.unfinished)
			if failure.ErrorCode != errorCodeUnityEditorNotInstalled || saysSo != testCase.wantToSay {
				t.Fatalf("got %+v", failure)
			}
			response := machine.run(filepath.Join(t.TempDir(), "game"), "--install-editor").response(t)
			if response.EditorVersion != testCase.want || !slices.Equal(shelf.installed, []string{testCase.want}) {
				t.Fatalf("made a project for %s, installed %q", response.EditorVersion, shelf.installed)
			}
		})
	}
}

func TestCreateProjectInstallsAMissingEditor(t *testing.T) {
	// Verifies that the project is made with the Editor that was missing: the version asked for, or the newest one when
	// no Editor is installed at all.
	cases := map[string]struct {
		args []string
		want string
	}{
		"version asked for": {args: []string{"--editor-version", testEditorVersion}, want: testEditorVersion},
		"no Editor at all":  {want: "6000.9.1f1"},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			machine := newCreateProjectMachine(t)
			shelf := &editorShelf{newest: "6000.9.1f1"}
			shelf.put(t, &machine.deps.launch)
			machine.deps.createProject.findNewestEditor = noNewestEditor
			machine.versions[shelf.executable] = testCase.want

			response := machine.run(append([]string{filepath.Join(t.TempDir(), "game"), "--install-editor"}, testCase.args...)...).response(t)

			if response.EditorVersion != testCase.want || !slices.Equal(shelf.installed, []string{testCase.want}) || len(machine.requests) != 1 {
				t.Fatalf("answered %+v, installed %q, made %d projects", response, shelf.installed, len(machine.requests))
			}
		})
	}
}

func TestCreateProjectInstallsAnEditorOnlyWhenNothingElseIsInTheWay(t *testing.T) {
	// Verifies that nothing is downloaded for a project that could not be made with it, nor when an installed Editor can
	// make it.
	inUse := t.TempDir()
	writeVerifyProjectFile(t, filepath.Join(inUse, "Assets", "Player.cs"), "")
	cases := map[string]struct {
		folder   string
		args     []string
		change   func(*createProjectMachine)
		wantCode string
	}{
		"folder in use":           {folder: inUse, args: []string{"--editor-version", testEditorVersion}, wantCode: "PROJECT_FOLDER_IN_USE"},
		"missing template":        {args: []string{"--editor-version", testEditorVersion, "--template", "missing.tgz"}, wantCode: clierrors.ErrorCodeInvalidArgument},
		"too old for the package": {args: []string{"--editor-version", "2021.3.1f1"}, wantCode: clierrors.ErrorCodeInvalidArgument},
		"no uloop package available": {
			args: []string{"--editor-version", testEditorVersion},
			change: func(machine *createProjectMachine) {
				machine.deps.createProject.latestPackageVersion = func(context.Context) (string, error) { return "", errors.New("offline") }
			},
			wantCode: clierrors.ErrorCodePackageRegistryUnavailable,
		},
		"another Editor is there": {},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			machine := newCreateProjectMachine(t)
			resolve := machine.deps.launch.resolveUnityExecutablePath
			machine.deps.launch.resolveUnityExecutablePath = func(version string) (string, error) {
				if version == newestTestEditorVersion {
					return resolve(version)
				}
				return noEditorInstalled(version)
			}
			if testCase.change != nil {
				testCase.change(machine)
			}
			folder := testCase.folder
			if folder == "" {
				folder = filepath.Join(t.TempDir(), "game")
			}

			call := machine.run(append([]string{folder, "--install-editor"}, testCase.args...)...)

			if testCase.wantCode == "" {
				call.response(t)
			} else if failure := call.failure(t); failure.ErrorCode != testCase.wantCode {
				t.Fatalf("got %+v, want %s", failure, testCase.wantCode)
			}
		})
	}
}
