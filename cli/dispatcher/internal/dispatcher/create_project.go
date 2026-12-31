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
	"regexp"
	"strconv"
	"strings"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/ui"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/projectcreate"
)

// The oldest Unity the uloop package works in, as its package.json says.
const (
	oldestSupportedUnityMajor = 2022
	oldestSupportedUnityMinor = 3
)

var (
	unityMajorMinorPattern = regexp.MustCompile(`^(\d+)\.(\d+)\.`)
	// createProjectSkillTargetIDs are the agent folders that create-project installs the skills into.
	createProjectSkillTargetIDs = []string{"claude", "agents"}
)

// createProjectDeps is what create-project needs from the machine.
type createProjectDeps struct {
	findNewestEditor     func() (editorinstall.Editor, bool)
	findEmptyTemplate    func(string, editorinstall.Dimension) (editorinstall.Template, bool)
	createProject        func(context.Context, projectcreate.Request) error
	latestPackageVersion func(context.Context) (string, error)
	// endEditor ends an Editor that create-project has started itself.
	endEditor func(pid int) error
}

func defaultCreateProjectDeps() createProjectDeps {
	return createProjectDeps{
		findNewestEditor:     editorinstall.FindNewest,
		findEmptyTemplate:    editorinstall.FindEmptyTemplate,
		createProject:        projectcreate.Create,
		latestPackageVersion: resolveLatestPackageVersion,
		endEditor:            killStartedUnityProcess,
	}
}

// createProjectPlan is everything create-project settles before it changes anything.
type createProjectPlan struct {
	folder string
	editor requestedEditor
	// templatePath is what Unity gets, and templateName what the caller is told.
	templatePath   string
	templateName   string
	packageVersion string
	batch          bool
}

type createProjectResponse struct {
	Success           bool   `json:"Success"`
	Ready             bool   `json:"Ready"`
	ProjectRoot       string `json:"ProjectRoot"`
	EditorVersion     string `json:"EditorVersion"`
	Template          string `json:"Template"`
	PackageVersion    string `json:"PackageVersion"`
	SkillCount        int    `json:"SkillCount"`
	CurrentProcessId  *int   `json:"CurrentProcessId,omitempty"`
	NoGraphics        bool   `json:"NoGraphics,omitempty"`
	CompileErrorCount *int   `json:"CompileErrorCount,omitempty"`
	Message           string `json:"Message"`
}

func tryHandleCreateProjectRequest(
	ctx context.Context,
	args []string,
	globalProjectPath string,
	stdout io.Writer,
	stderr io.Writer,
	deps dispatcherRunDeps,
) (bool, int) {
	if len(args) == 0 || args[0] != clicore.CreateProjectCommandName {
		return false, 0
	}
	if clicore.ContainsHelpRequest(args[1:]) {
		printCreateProjectHelp(stdout)
		return true, 0
	}
	options, err := parseCreateProjectOptions(args[1:], globalProjectPath)
	if err != nil {
		return true, writeCreateProjectError(stderr, err)
	}
	return true, runCreateProject(ctx, options, stdout, stderr, deps)
}

func writeCreateProjectError(stderr io.Writer, err error) int {
	clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{Command: clicore.CreateProjectCommandName})
	return 1
}

// runCreateProject makes the project and brings it to the point where uloop commands work in it. A step that fails
// keeps what the steps before it made, and the output names the commands that do the rest.
func runCreateProject(
	ctx context.Context,
	options createProjectOptions,
	stdout io.Writer,
	stderr io.Writer,
	deps dispatcherRunDeps,
) int {
	plan, err := planCreateProject(ctx, options, stdout, stderr, deps)
	if err != nil {
		return writeCreateProjectError(stderr, err)
	}
	if err := createProjectWithUnity(ctx, plan, stdout, stderr, deps); err != nil {
		return writeCreateProjectError(stderr, err)
	}
	clicore.WriteFormat(stdout, "Created %s\n", plan.folder)

	if code := runPackageInstall(ctx, []string{"--" + packageVersionFlagName, plan.packageVersion}, plan.folder, plan.folder, io.Discard, stderr); code != 0 {
		writeRemainingCreateProjectSteps(stdout, plan, packageInstallStep, launchStep, skillsInstallStep)
		return code
	}
	clicore.WriteFormat(stdout, "Added %s %s\n", dispatcherUnityPackageName, plan.packageVersion)

	launched, code := launchCreatedProject(ctx, plan, stdout, stderr, deps.launch)
	if code != 0 {
		writeRemainingCreateProjectSteps(stdout, plan, launchStep, skillsInstallStep)
		return code
	}
	// Why only now: the skills are part of the package, which Unity downloads when it opens the project.
	skillCount, err := installSkillsIntoCreatedProject(plan.folder)
	if err != nil {
		writeRemainingCreateProjectSteps(stdout, plan, skillsInstallStep)
		return writeCreateProjectError(stderr, err)
	}
	return writeCreateProjectResponse(stdout, stderr, plan, launched, skillCount)
}

// planCreateProject settles which Editor, template and package version the project gets, and installs the Editor when
// that is wanted. Why all of it comes first: making a project takes a while, and what would stop a later step should not
// leave half a project behind. For the same reason an Editor is installed only after everything else has been checked.
func planCreateProject(
	ctx context.Context,
	options createProjectOptions,
	stdout io.Writer,
	stderr io.Writer,
	deps dispatcherRunDeps,
) (createProjectPlan, error) {
	if !options.batch && deps.launch.lacksXDisplay() {
		return createProjectPlan{}, windowWithoutDisplayError()
	}
	if err := projectcreate.CheckFolder(options.folder); err != nil {
		return createProjectPlan{}, err
	}
	templatePath, err := findGivenTemplate(options.template)
	if err != nil {
		return createProjectPlan{}, err
	}
	editor, err := findCreateProjectEditor(options, deps)
	missingVersion, isInstallable := installableVersion(err)
	isInstallable = isInstallable && options.installEditor && deps.launch.canInstallEditor
	if err != nil && !isInstallable {
		return createProjectPlan{}, err
	}
	packageVersion, err := findCreateProjectPackage(ctx, deps.createProject)
	if err != nil {
		return createProjectPlan{}, err
	}
	if isInstallable {
		editor, err = installCreateProjectEditor(ctx, missingVersion, options, stdout, stderr, deps)
		if err != nil {
			return createProjectPlan{}, err
		}
	}
	plan := createProjectPlan{
		folder: options.folder, editor: editor, batch: options.batch, packageVersion: packageVersion,
		templatePath: templatePath, templateName: templatePath,
	}
	if templatePath != "" {
		return plan, nil
	}
	plan.templatePath, plan.templateName, err = findEditorTemplate(options.template, editor, deps.createProject)
	if err != nil {
		return createProjectPlan{}, err
	}
	return plan, nil
}

func findCreateProjectPackage(ctx context.Context, deps createProjectDeps) (string, error) {
	version, err := deps.latestPackageVersion(ctx)
	if ctx.Err() != nil {
		return "", ctx.Err()
	}
	if err != nil {
		return "", createProjectRegistryError{cause: err}
	}
	return version, nil
}

// installCreateProjectEditor installs the missing Editor and returns it.
func installCreateProjectEditor(
	ctx context.Context,
	version string,
	options createProjectOptions,
	stdout io.Writer,
	stderr io.Writer,
	deps dispatcherRunDeps,
) (requestedEditor, error) {
	installed, err := installMissingEditor(ctx, version, stdout, stderr, deps.launch)
	if err != nil {
		return requestedEditor{}, err
	}
	options.editorVersion = installed
	return findCreateProjectEditor(options, deps)
}

func findCreateProjectEditor(options createProjectOptions, deps dispatcherRunDeps) (requestedEditor, error) {
	// Why before looking for it: the project could not be finished with such an Editor after its installation either.
	if wholeUnityVersionPattern.MatchString(options.editorVersion) && !supportsUloopPackage(options.editorVersion) {
		return requestedEditor{}, unsupportedUnityVersionError(options.editorVersion)
	}
	editor := requestedEditor{}
	if options.editorVersion != "" {
		found, err := findRequestedEditor(options.folder, options.editorVersion, deps.launch.resolveUnityExecutablePath)
		if err != nil {
			return requestedEditor{}, withNewestInstalledEditor(withInstallOffer(err, newInstallOffer(options.installEditor, deps.launch)), deps.createProject)
		}
		editor = found
	} else {
		newest, isInstalled := deps.createProject.findNewestEditor()
		if !isInstalled {
			return requestedEditor{}, noUnityEditorInstalledError{
				hasOfficialCLI: editorinstall.HasOfficialCLI(),
				offer:          newInstallOffer(options.installEditor, deps.launch),
			}
		}
		editor = requestedEditor{version: newest.Version, executablePath: newest.ExecutablePath}
	}
	if !supportsUloopPackage(editor.version) {
		return requestedEditor{}, unsupportedUnityVersionError(editor.version)
	}
	return editor, nil
}

// withNewestInstalledEditor adds to an error about a missing Editor which one the new project could get instead. A new
// project has nothing yet that another version would convert.
func withNewestInstalledEditor(err error, deps createProjectDeps) error {
	var notInstalled unityEditorNotInstalledError
	if !errors.As(err, &notInstalled) {
		return err
	}
	if newest, isInstalled := deps.findNewestEditor(); isInstalled && supportsUloopPackage(newest.Version) {
		notInstalled.newestInstalled = newest.Version
	}
	return notInstalled
}

// supportsUloopPackage reports whether the uloop package works in this version of Unity.
func supportsUloopPackage(version string) bool {
	parts := unityMajorMinorPattern.FindStringSubmatch(version)
	if parts == nil {
		return false
	}
	major, majorErr := strconv.Atoi(parts[1])
	minor, minorErr := strconv.Atoi(parts[2])
	if majorErr != nil || minorErr != nil {
		return false
	}
	return major > oldestSupportedUnityMajor || (major == oldestSupportedUnityMajor && minor >= oldestSupportedUnityMinor)
}

// findGivenTemplate returns the absolute path of a template that is not one of the Editor's own, and "" for one that is.
func findGivenTemplate(wanted string) (string, error) {
	dimension := editorinstall.Dimension(wanted)
	if dimension == editorinstall.Empty3D || dimension == editorinstall.Empty2D {
		return "", nil
	}
	path, err := filepath.Abs(wanted)
	if err != nil {
		return "", err
	}
	if _, err := os.Stat(path); err != nil {
		return "", clierrors.InvalidValueArgumentError(createProjectTemplateOption, wanted, createProjectTemplateExpected)
	}
	if !editorinstall.IsTemplate(path) {
		return "", notATemplateError(path)
	}
	return path, nil
}

// findEditorTemplate returns the path of the Editor's own empty template and the name to report it by.
func findEditorTemplate(dimension string, editor requestedEditor, deps createProjectDeps) (string, string, error) {
	template, isThere := deps.findEmptyTemplate(editor.executablePath, editorinstall.Dimension(dimension))
	if !isThere {
		return "", "", editorWithoutTemplateError(editor.version, dimension)
	}
	return template.Path, strings.TrimSpace(template.Name + " " + template.Version), nil
}

func createProjectWithUnity(
	ctx context.Context,
	plan createProjectPlan,
	stdout io.Writer,
	stderr io.Writer,
	deps dispatcherRunDeps,
) error {
	message := fmt.Sprintf("Creating a project with Unity %s from %s...", plan.editor.version, plan.templateName)
	spinner := ui.NewLaunchSpinner(stdout, stderr)
	defer spinner.Stop()
	spinner.Update(message)
	if !spinner.Enabled {
		clicore.WriteLine(stdout, message)
	}
	return deps.createProject.createProject(ctx, projectcreate.Request{
		Folder:          plan.folder,
		EditorPath:      plan.editor.executablePath,
		Template:        plan.templatePath,
		WithoutGraphics: deps.launch.lacksXDisplay(),
		NewCommand:      newUnityLaunchCommand,
		EndEditor:       deps.createProject.endEditor,
	})
}

// launchCreatedProject opens the project and waits until it takes commands. Why it reads launch's answer back: the
// caller of create-project gets one answer about the whole, and launch's is a part of it.
func launchCreatedProject(
	ctx context.Context,
	plan createProjectPlan,
	stdout io.Writer,
	stderr io.Writer,
	deps launchDeps,
) (launchReadyResponse, int) {
	clicore.WriteLine(stdout, "Opening it in Unity and waiting until it takes commands...")
	var output bytes.Buffer
	if code := runLaunchWithDeps(ctx, launchOptions{projectPath: plan.folder, batch: plan.batch}, plan.folder, &output, stderr, deps); code != 0 {
		return launchReadyResponse{}, code
	}
	lines := strings.Split(strings.TrimSpace(output.String()), "\n")
	response := launchReadyResponse{}
	if err := json.Unmarshal([]byte(lines[len(lines)-1]), &response); err != nil {
		return launchReadyResponse{}, writeCreateProjectError(stderr, fmt.Errorf("read the answer of uloop launch: %w", err))
	}
	return response, 0
}

// installSkillsIntoCreatedProject returns how many skills each agent folder has afterwards. Why not the number the
// package brings: the skill of a tool that the project turned off is left out.
func installSkillsIntoCreatedProject(projectRoot string) (int, error) {
	options := skillCommandOptions{}
	for _, id := range createProjectSkillTargetIDs {
		options.targets = append(options.targets, targetConfigs[id])
	}
	options, err := resolveSkillsInstallLocation(projectRoot, options)
	if err != nil {
		return 0, err
	}
	skills, err := collectSkillDefinitions(projectRoot)
	if err != nil {
		return 0, err
	}
	if len(skills) == 0 {
		return 0, errors.New("the uloop package in the project has no skills")
	}
	count := 0
	for _, target := range options.targets {
		result, err := installSkillsForTarget(projectRoot, skillsInstallRootFor(projectRoot, options), target, skills, false, groupManagedSkillsForOptions(options))
		if err != nil {
			return 0, err
		}
		count = result.installed + result.updated + result.skipped
	}
	return count, nil
}

func writeCreateProjectResponse(
	stdout io.Writer,
	stderr io.Writer,
	plan createProjectPlan,
	launched launchReadyResponse,
	skillCount int,
) int {
	payload, err := json.Marshal(createProjectResponse{
		Success:           true,
		Ready:             launched.Ready,
		ProjectRoot:       launched.ProjectRoot,
		EditorVersion:     plan.editor.version,
		Template:          plan.templateName,
		PackageVersion:    plan.packageVersion,
		SkillCount:        skillCount,
		CurrentProcessId:  launched.CurrentProcessId,
		NoGraphics:        launched.NoGraphics,
		CompileErrorCount: launched.CompileErrorCount,
		Message:           "Created the project. Run uloop commands in its folder. " + launched.Message,
	})
	if err != nil {
		return writeCreateProjectError(stderr, err)
	}
	clicore.WriteJSON(stdout, payload)
	return 0
}

// createProjectStep is a part of create-project that a command of its own can do later.
type createProjectStep string

const (
	packageInstallStep createProjectStep = "uloop package install"
	launchStep         createProjectStep = "uloop launch"
	skillsInstallStep  createProjectStep = "uloop skills install --claude --agents"
)

// writeRemainingCreateProjectSteps says how to go on with a project that a failed step left unfinished. Why on stdout:
// stderr has the error of the step, and that must stay the only document there.
func writeRemainingCreateProjectSteps(stdout io.Writer, plan createProjectPlan, steps ...createProjectStep) {
	clicore.WriteFormat(stdout, "The project exists at %s, but it is not finished. Once the error is solved, run there:\n", plan.folder)
	for _, step := range steps {
		command := string(step)
		if step == launchStep && plan.batch {
			command += " " + launchBatchOption
		}
		clicore.WriteFormat(stdout, "  %s\n", command)
	}
}
