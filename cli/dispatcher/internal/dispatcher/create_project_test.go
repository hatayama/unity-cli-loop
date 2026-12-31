package dispatcher

import (
	"archive/tar"
	"bytes"
	"compress/gzip"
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
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/projectcreate"
)

const (
	newestTestEditorVersion = "6000.7.0f1"
	newestTestPackage       = "3.99.0"
	testCompileSkill        = "---\nname: uloop-compile\ndescription: Compile\n---\n"
)

// createProjectMachine stands in for the machine create-project runs on: its Editors, Unity itself, and OpenUPM.
type createProjectMachine struct {
	deps dispatcherRunDeps
	// versions are the versions of the Editors, by their paths.
	versions map[string]string
	// requests are the projects Unity was asked to make.
	requests []projectcreate.Request
	// packageAtLaunch is what the manifest said about the uloop package when the Editor was started.
	packageAtLaunch string
}

func newCreateProjectMachine(t *testing.T) *createProjectMachine {
	t.Helper()
	machine := &createProjectMachine{
		deps:     fakeDispatcherRunDeps(t),
		versions: map[string]string{"<NEWEST_EDITOR>": newestTestEditorVersion},
	}
	machine.deps.launch = isolatedLaunchTestDeps(t)
	machine.deps.launch.lacksXDisplay = func() bool { return false }
	// Why here: Unity downloads the package when it opens the project, so the skills are not there before.
	machine.deps.launch.waitForToolReadiness = func(_ context.Context, projectRoot string, _ time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule, _ clicore.EditorLookup) error {
		manifest, err := os.ReadFile(filepath.Join(projectRoot, "Packages", "manifest.json"))
		if err != nil {
			t.Fatal(err)
		}
		status, err := inspectPackageManifestStatus(manifest)
		if err != nil {
			t.Fatal(err)
		}
		machine.packageAtLaunch = status.dependencyVersion
		writeTestSkill(t, projectRoot, "Packages/src/Editor/FirstPartyTools/Compile/Skill", testCompileSkill)
		return nil
	}
	machine.deps.createProject = createProjectDeps{
		findNewestEditor: func() (editorinstall.Editor, bool) {
			return editorinstall.Editor{Version: newestTestEditorVersion, ExecutablePath: "<NEWEST_EDITOR>"}, true
		},
		findEmptyTemplate: func(editorPath string, dimension editorinstall.Dimension) (editorinstall.Template, bool) {
			return editorinstall.Template{Path: templateOf(editorPath, dimension), Name: "empty." + string(dimension), Version: "1.2.3"}, true
		},
		createProject: func(_ context.Context, request projectcreate.Request) error {
			machine.requests = append(machine.requests, request)
			for path, content := range map[string]string{
				"ProjectSettings/ProjectVersion.txt": "m_EditorVersion: " + machine.versions[request.EditorPath] + "\n",
				"Packages/manifest.json":             `{"dependencies":{}}`,
				"Assets/Scenes/SampleScene.unity":    "",
			} {
				writeVerifyProjectFile(t, filepath.Join(request.Folder, filepath.FromSlash(path)), content)
			}
			return nil
		},
		latestPackageVersion: func(context.Context) (string, error) { return newestTestPackage, nil },
	}
	return machine
}

func templateOf(editorPath string, dimension editorinstall.Dimension) string {
	return editorPath + "/templates/" + string(dimension)
}

type createProjectCall struct {
	code   int
	stdout string
	stderr string
}

func (machine *createProjectMachine) run(args ...string) createProjectCall {
	return machine.runUntil(context.Background(), args...)
}

// runUntil runs the command until it ends or ctx does.
func (machine *createProjectMachine) runUntil(ctx context.Context, args ...string) createProjectCall {
	var stdout, stderr bytes.Buffer
	code := runDispatcherWithDeps(ctx, append([]string{"create-project"}, args...), &stdout, &stderr, machine.deps)
	return createProjectCall{code: code, stdout: stdout.String(), stderr: stderr.String()}
}

func (call createProjectCall) response(t *testing.T) createProjectResponse {
	t.Helper()
	if call.code != 0 {
		t.Fatalf("exit code %d\nstdout: %s\nstderr: %s", call.code, call.stdout, call.stderr)
	}
	lines := strings.Split(strings.TrimSpace(call.stdout), "\n")
	response := createProjectResponse{}
	if err := json.Unmarshal([]byte(lines[len(lines)-1]), &response); err != nil {
		t.Fatalf("the last line is not the answer: %v\n%s", err, call.stdout)
	}
	return response
}

func (call createProjectCall) failure(t *testing.T) clierrors.CLIError {
	t.Helper()
	if call.code != 1 {
		t.Fatalf("exit code %d, want 1\nstdout: %s", call.code, call.stdout)
	}
	return decodeErrorEnvelope(t, call.stderr)
}

func TestCreateProjectBringsTheProjectToWhereCommandsWork(t *testing.T) {
	// Verifies the whole way without options: the newest Editor makes a 3D project in the folder below the current one,
	// the package is in the manifest when Unity opens it, the skills come after that, and the answer describes it all.
	t.Chdir(t.TempDir())
	machine := newCreateProjectMachine(t)

	response := machine.run("game").response(t)

	currentFolder, err := os.Getwd()
	if err != nil {
		t.Fatal(err)
	}
	folder := filepath.Join(currentFolder, "game")
	if len(machine.requests) != 1 || machine.requests[0].Folder != folder ||
		machine.requests[0].EditorPath != "<NEWEST_EDITOR>" || machine.requests[0].Template != templateOf("<NEWEST_EDITOR>", editorinstall.Empty3D) {
		t.Fatalf("Unity was asked for %+v", machine.requests)
	}
	if machine.packageAtLaunch != newestTestPackage {
		t.Fatalf("Unity opened the project with package %q, want %s", machine.packageAtLaunch, newestTestPackage)
	}
	for _, agentFolder := range []string{".claude", ".agents"} {
		if _, err := os.Stat(filepath.Join(folder, agentFolder, "skills", "uloop-compile", "SKILL.md")); err != nil {
			t.Fatalf("the skill is not in %s: %v", agentFolder, err)
		}
	}
	if response.CurrentProcessId == nil || filepath.Base(response.ProjectRoot) != "game" {
		t.Fatalf("the answer does not say which Editor has which project: %+v", response)
	}
	want := createProjectResponse{
		Success: true, Ready: true, EditorVersion: newestTestEditorVersion, Template: "empty.3d 1.2.3",
		PackageVersion: newestTestPackage, SkillCount: 1,
		ProjectRoot: response.ProjectRoot, CurrentProcessId: response.CurrentProcessId, Message: response.Message,
	}
	if response != want {
		t.Fatalf("answer %+v, want %+v", response, want)
	}
}

func TestCreateProjectFollowsItsOptions(t *testing.T) {
	// Verifies that the Editor, the template and the missing window that were asked for reach Unity, and that the same
	// Editor brings the template and opens the project.
	folder := filepath.Join(t.TempDir(), "game")
	machine := newCreateProjectMachine(t)
	resolved := []string{}
	fakeUnity := fakeUnityExecutablePath(t)
	machine.versions[fakeUnity] = "6000.0.1f1"
	machine.deps.launch.resolveUnityExecutablePath = func(version string) (string, error) {
		resolved = append(resolved, version)
		return fakeUnity, nil
	}
	machine.deps.launch.lacksXDisplay = func() bool { return true }

	response := machine.run(folder, "--editor-version=6000.0.1f1", "--template", "2d", "--batch").response(t)

	if !slices.Equal(slices.Compact(resolved), []string{"6000.0.1f1"}) || response.EditorVersion != "6000.0.1f1" {
		t.Fatalf("looked for %q and answered %q", resolved, response.EditorVersion)
	}
	if request := machine.requests[0]; request.EditorPath != fakeUnity || request.Template != templateOf(fakeUnity, editorinstall.Empty2D) || !request.WithoutGraphics {
		t.Fatalf("Unity was asked for %+v", request)
	}
	if !response.NoGraphics {
		t.Fatalf("a batch Editor without a display was not reported: %+v", response)
	}
}

func TestCreateProjectTakesATemplateFromAPath(t *testing.T) {
	// Verifies that a template of the user's own is taken as a file or as a folder, from a path below the current one.
	current := t.TempDir()
	t.Chdir(current)
	writeArchive(t, filepath.Join(current, "mine.tgz"), "package/package.json", "package/ProjectData~/Packages/manifest.json")
	writeVerifyProjectFile(t, filepath.Join(current, "unpacked", "package.json"), `{"name":"com.example.template"}`)
	writeVerifyProjectFile(t, filepath.Join(current, "unpacked", "ProjectData~", "Packages", "manifest.json"), "{}")
	for _, template := range []string{"mine.tgz", "unpacked"} {
		t.Run(template, func(t *testing.T) {
			machine := newCreateProjectMachine(t)

			machine.run(filepath.Join(t.TempDir(), "game"), "--template", template).response(t)

			got := machine.requests[0].Template
			if !filepath.IsAbs(got) || filepath.Base(got) != template {
				t.Fatalf("Unity got the template %q", got)
			}
		})
	}
}

// writeArchive packs files of these names the way a package is packed.
func writeArchive(t *testing.T, path string, names ...string) {
	t.Helper()
	var archive bytes.Buffer
	compressed := gzip.NewWriter(&archive)
	files := tar.NewWriter(compressed)
	content := `{"name":"com.example.template"}`
	for _, name := range names {
		headerErr := files.WriteHeader(&tar.Header{Name: name, Mode: 0o644, Size: int64(len(content))})
		_, writeErr := files.Write([]byte(content))
		if err := errors.Join(headerErr, writeErr); err != nil {
			t.Fatal(err)
		}
	}
	if err := errors.Join(files.Close(), compressed.Close()); err != nil {
		t.Fatal(err)
	}
	writeVerifyProjectFile(t, path, archive.String())
}

func TestCreateProjectTakesAPathWithoutADrive(t *testing.T) {
	// Verifies that a path from the root of the drive is not taken for one below the current folder. Only on Windows is
	// it different from an absolute path.
	current, err := filepath.EvalSymlinks(t.TempDir())
	if err != nil {
		t.Fatal(err)
	}
	t.Chdir(current)
	want := filepath.Join(filepath.Dir(current), "game")
	machine := newCreateProjectMachine(t)

	machine.run(strings.TrimPrefix(want, filepath.VolumeName(want))).response(t)

	if got := machine.requests[0].Folder; got != want {
		t.Fatalf("Unity was asked for %q, want %q", got, want)
	}
}

func TestCreateProjectCountsTheSkillsThatAreInstalled(t *testing.T) {
	// Verifies that the skill of a tool that the project turned off is not in the count, because it is not installed, and
	// that skills which the repository already has are in it, whether they are the same or older.
	cases := map[string]struct {
		path    string
		content string
		want    int
	}{
		"turned off": {".uloop/settings.tools.json", `{"disabledTools":["compile"]}`, 0},
		"same skill": {".agents/skills/uloop-compile/SKILL.md", testCompileSkill, 1},
		"older one":  {".agents/skills/uloop-compile/SKILL.md", "---\nname: uloop-compile\ndescription: Old\n---\n", 1},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			folder := filepath.Join(t.TempDir(), "game")
			writeVerifyProjectFile(t, filepath.Join(folder, filepath.FromSlash(testCase.path)), testCase.content)

			response := newCreateProjectMachine(t).run(folder).response(t)

			if response.SkillCount != testCase.want {
				t.Fatalf("the answer counts %d skills, want %d", response.SkillCount, testCase.want)
			}
		})
	}
}

func TestCreateProjectHandsAnInterruptionOnToUnity(t *testing.T) {
	// Verifies that Ctrl+C reaches the run that makes the project, and that it can end that Unity.
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	machine := newCreateProjectMachine(t)
	ended := []int{}
	machine.deps.createProject.endEditor = func(pid int) error {
		ended = append(ended, pid)
		return nil
	}
	machine.deps.createProject.createProject = func(ctx context.Context, request projectcreate.Request) error {
		cancel()
		if ctx.Err() == nil {
			t.Error("the run that makes the project does not end with the command")
		}
		if err := request.EndEditor(42); err != nil {
			t.Error(err)
		}
		return ctx.Err()
	}

	failure := machine.runUntil(ctx, filepath.Join(t.TempDir(), "game")).failure(t)

	if failure.ErrorCode != "INTERRUPTED" || !slices.Equal(ended, []int{42}) {
		t.Fatalf("got %+v, ended %v", failure, ended)
	}
}

func TestCreateProjectRefusesBeforeAnythingIsMade(t *testing.T) {
	// Verifies that everything that can be known beforehand stops the command while there is still no project.
	inUse := t.TempDir()
	writeVerifyProjectFile(t, filepath.Join(inUse, "Assets", "Player.cs"), "")
	notATemplate := t.TempDir()
	writeVerifyProjectFile(t, filepath.Join(notATemplate, "package.json"), `{"name":"com.example.package"}`)
	notAnArchive := filepath.Join(t.TempDir(), "mine.tgz")
	writeVerifyProjectFile(t, notAnArchive, "")
	otherPackage := filepath.Join(t.TempDir(), "other.tgz")
	writeArchive(t, otherPackage, "package/package.json", "package/Editor/Tool.cs")
	newFolder := filepath.Join(t.TempDir(), "game")
	cases := map[string]struct {
		args     []string
		change   func(*createProjectMachine)
		wantCode string
		wantText string
	}{
		"no folder":                {args: []string{"--batch"}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "needs the folder"},
		"two folders":              {args: []string{newFolder, "other"}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "other"},
		"unknown option":           {args: []string{newFolder, "--bogus"}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "--bogus"},
		"option without its value": {args: []string{newFolder, "--template"}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "--template"},
		"project path option":      {args: []string{newFolder, "--project-path", inUse}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "--project-path"},
		"folder in use":            {args: []string{inUse}, wantCode: "PROJECT_FOLDER_IN_USE", wantText: "Assets"},
		"template that is missing": {args: []string{newFolder, "--template", "3D"}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "--template"},
		"folder that is no template": {
			args: []string{newFolder, "--template", notATemplate}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "not a template",
		},
		"file that is no template": {
			args: []string{newFolder, "--template", notAnArchive}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "not a template",
		},
		"package that is no template": {
			args: []string{newFolder, "--template", otherPackage}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "not a template",
		},
		"empty version": {
			args: []string{newFolder, "--editor-version", ""}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "--editor-version requires a value",
		},
		"empty template": {
			args: []string{newFolder, "--template", " "}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "--template requires a value",
		},
		"window without a display": {
			args: []string{newFolder},
			change: func(machine *createProjectMachine) {
				machine.deps.launch.lacksXDisplay = func() bool { return true }
			},
			wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "--batch",
		},
		"Editor that is not installed": {
			args: []string{newFolder, "--editor-version", "6000.9.9f1"},
			change: func(machine *createProjectMachine) {
				machine.deps.launch.resolveUnityExecutablePath = noEditorInstalled
			},
			wantCode: errorCodeUnityEditorNotInstalled, wantText: "6000.9.9f1",
		},
		"no Editor at all": {
			args: []string{newFolder},
			change: func(machine *createProjectMachine) {
				machine.deps.createProject.findNewestEditor = func() (editorinstall.Editor, bool) { return editorinstall.Editor{}, false }
			},
			wantCode: errorCodeUnityEditorNotInstalled, wantText: "No Unity Editor",
		},
		"Editor too old for the package": {
			args: []string{newFolder, "--editor-version", "2022.2.21f1"}, wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "2022.3",
		},
		"Editor without templates": {
			args: []string{newFolder},
			change: func(machine *createProjectMachine) {
				machine.deps.createProject.findEmptyTemplate = func(string, editorinstall.Dimension) (editorinstall.Template, bool) {
					return editorinstall.Template{}, false
				}
			},
			wantCode: clierrors.ErrorCodeInvalidArgument, wantText: "no empty 3d template",
		},
		"no network": {
			args: []string{newFolder},
			change: func(machine *createProjectMachine) {
				machine.deps.createProject.latestPackageVersion = func(context.Context) (string, error) { return "", errors.New("offline") }
			},
			wantCode: clierrors.ErrorCodePackageRegistryUnavailable, wantText: "No project was created",
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			machine := newCreateProjectMachine(t)
			if testCase.change != nil {
				testCase.change(machine)
			}

			failure := machine.run(testCase.args...).failure(t)

			if failure.ErrorCode != testCase.wantCode || !strings.Contains(failure.Message+failure.Command+toText(failure.Details), testCase.wantText) {
				t.Fatalf("got %+v, want %s about %q", failure, testCase.wantCode, testCase.wantText)
			}
			if len(failure.NextActions) == 0 {
				t.Fatal("the error does not say what to do")
			}
			if len(machine.requests) != 0 {
				t.Fatalf("Unity was started: %+v", machine.requests)
			}
			if _, err := os.Stat(newFolder); !os.IsNotExist(err) {
				t.Fatalf("the folder was made: %v", err)
			}
		})
	}
}

func toText(details map[string]any) string {
	encoded, err := json.Marshal(details)
	if err != nil {
		return err.Error()
	}
	return string(encoded)
}

func TestCreateProjectOffersTheNewestEditorForAMissingOne(t *testing.T) {
	// Verifies that the error about an Editor that is not installed names the one the new project could get instead.
	machine := newCreateProjectMachine(t)
	machine.deps.launch.resolveUnityExecutablePath = noEditorInstalled

	failure := machine.run(filepath.Join(t.TempDir(), "game"), "--editor-version", "6000.9.9f1").failure(t)

	if last := failure.NextActions[len(failure.NextActions)-1]; !strings.Contains(last, newestTestEditorVersion) {
		t.Fatalf("next actions %q do not name %s", failure.NextActions, newestTestEditorVersion)
	}
}

func TestCreateProjectSaysHowToGoOnAfterAFailedStep(t *testing.T) {
	// Verifies that a step that fails after the project was made reports its own error, keeps the project, and names
	// exactly the commands that are still to be run.
	cases := map[string]struct {
		change func(*createProjectMachine)
		// wantCommand is the command whose error the caller gets.
		wantCommand string
		want        []string
	}{
		"package": {
			change: func(machine *createProjectMachine) {
				create := machine.deps.createProject.createProject
				machine.deps.createProject.createProject = func(ctx context.Context, request projectcreate.Request) error {
					if err := create(ctx, request); err != nil {
						return err
					}
					return os.WriteFile(filepath.Join(request.Folder, "Packages", "manifest.json"), []byte("broken"), 0o644)
				}
			},
			wantCommand: "package",
			want:        []string{"uloop package install", "uloop launch --batch", "uloop skills install --claude --agents"},
		},
		"launch": {
			change: func(machine *createProjectMachine) {
				machine.deps.launch.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
					return errors.New("Unity did not answer")
				}
			},
			wantCommand: "launch",
			want:        []string{"uloop launch --batch", "uloop skills install --claude --agents"},
		},
		"skills": {
			change: func(machine *createProjectMachine) {
				machine.deps.launch.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
					return nil
				}
			},
			wantCommand: "create-project",
			want:        []string{"uloop skills install --claude --agents"},
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			folder := filepath.Join(t.TempDir(), "game")
			machine := newCreateProjectMachine(t)
			testCase.change(machine)

			call := machine.run(folder, "--batch")

			if failure := call.failure(t); failure.Command != testCase.wantCommand {
				t.Fatalf("the error is about %q, want %q", failure.Command, testCase.wantCommand)
			}
			commands := []string{}
			for _, line := range strings.Split(call.stdout, "\n") {
				if command, isCommand := strings.CutPrefix(line, "  "); isCommand {
					commands = append(commands, command)
				}
			}
			if !slices.Equal(commands, testCase.want) {
				t.Fatalf("still to be run: %q, want %q\n%s", commands, testCase.want, call.stdout)
			}
			if _, err := os.Stat(filepath.Join(folder, "Assets")); err != nil {
				t.Fatalf("the project is gone: %v", err)
			}
		})
	}
}

func TestCreateProjectReportsWhenUnityMakesNone(t *testing.T) {
	// Verifies that nothing is done after Unity failed to make the project, and that its error is the only answer.
	machine := newCreateProjectMachine(t)
	machine.deps.createProject.createProject = func(_ context.Context, request projectcreate.Request) error {
		return projectcreate.UnityFailedError{Folder: request.Folder, LogPath: "<LOG>"}
	}

	call := machine.run(filepath.Join(t.TempDir(), "game"), "--batch")

	if failure := call.failure(t); failure.ErrorCode != "PROJECT_NOT_CREATED" || failure.Command != "create-project" {
		t.Fatalf("got %+v", failure)
	}
	if strings.Contains(call.stdout, "uloop launch") || machine.packageAtLaunch != "" {
		t.Fatalf("it went on after the failure: %s", call.stdout)
	}
}

func TestCreateProjectIsNotTakenOverByAV2ProjectAround(t *testing.T) {
	// Verifies that the command does its own work also when it is typed in a project that uses uloop V2.
	t.Chdir(createV2LaunchTestProject(t))
	machine := newCreateProjectMachine(t)

	machine.run(filepath.Join(t.TempDir(), "game")).response(t)
}

func TestCreateProjectHelp(t *testing.T) {
	// Verifies that the help names every option, needs nothing installed, and creates nothing.
	machine := newCreateProjectMachine(t)

	call := machine.run("--help")

	for _, expected := range []string{createProjectUsage, "--editor-version", "--template", "--batch"} {
		if call.code != 0 || !strings.Contains(call.stdout, expected) {
			t.Fatalf("exit code %d, help without %q:\n%s", call.code, expected, call.stdout)
		}
	}
	if len(machine.requests) != 0 {
		t.Fatal("the help created a project")
	}
}

func TestCreateProjectStartsUnityTheWayLaunchDoes(t *testing.T) {
	// Verifies that Unity is started for the new project with the same care as by launch, which resets signals on macOS.
	machine := newCreateProjectMachine(t)
	editorPath := fakeUnityExecutablePath(t)

	machine.run(filepath.Join(t.TempDir(), "game")).response(t)

	got := machine.requests[0].NewCommand(editorPath, []string{"-quit"})
	want := newUnityLaunchCommand(editorPath, []string{"-quit"})
	if !slices.Equal(got.Args, want.Args) || got.Path != want.Path {
		t.Fatalf("got %q, want %q", got.Args, want.Args)
	}
}
