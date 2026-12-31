package dispatcher

import (
	"io"
	"path/filepath"
	"strings"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/tooldocs"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
)

const (
	createProjectEditorVersionOption = "--editor-version"
	createProjectTemplateOption      = "--template"
	createProjectTemplateExpected    = "3d, 2d, or the path of a template"
	createProjectUsage               = "uloop create-project <path> [options]"
)

// createProjectOptions is what the caller of create-project asked for.
type createProjectOptions struct {
	// folder is the absolute path of the new project.
	folder string
	// editorVersion is empty when the newest installed Editor is wanted.
	editorVersion string
	// template is "3d", "2d", or a path as it was typed.
	template string
	batch    bool
	// installEditor is true when a missing Editor is to be installed.
	installEditor bool
}

func parseCreateProjectOptions(args []string, globalProjectPath string) (createProjectOptions, error) {
	if globalProjectPath != "" {
		return createProjectOptions{}, &clierrors.ArgumentError{
			Message:     "create-project does not take --" + tooldocs.ProjectPathFlagName + ", because the project does not exist yet.",
			Option:      "--" + tooldocs.ProjectPathFlagName,
			Command:     clicore.CreateProjectCommandName,
			NextActions: []string{"Pass the folder of the new project as the argument: `" + createProjectUsage + "`."},
		}
	}
	options := createProjectOptions{template: string(editorinstall.Empty3D)}
	for index := 0; index < len(args); index++ {
		next, err := applyCreateProjectArgument(&options, args, index)
		if err != nil {
			return createProjectOptions{}, err
		}
		index = next
	}
	if options.folder == "" {
		return createProjectOptions{}, &clierrors.ArgumentError{
			Message:     "create-project needs the folder of the new project.",
			Command:     clicore.CreateProjectCommandName,
			NextActions: []string{"Pass a folder that is empty or does not exist yet: `" + createProjectUsage + "`."},
		}
	}
	folder, err := filepath.Abs(options.folder)
	if err != nil {
		return createProjectOptions{}, err
	}
	options.folder = folder
	return options, nil
}

// applyCreateProjectArgument takes args[index] into options and returns the index of the last argument it used.
func applyCreateProjectArgument(options *createProjectOptions, args []string, index int) (int, error) {
	arg := args[index]
	name, _, _ := strings.Cut(arg, "=")
	switch {
	case arg == launchBatchOption:
		options.batch = true
		return index, nil
	case arg == installEditorOption:
		options.installEditor = true
		return index, nil
	case name == createProjectEditorVersionOption:
		value, consumed, err := readCreateProjectOptionValue(arg, args, index)
		options.editorVersion = value
		return nextLaunchOptionIndex(index, consumed), err
	case name == createProjectTemplateOption:
		value, consumed, err := readCreateProjectOptionValue(arg, args, index)
		options.template = value
		return nextLaunchOptionIndex(index, consumed), err
	case strings.HasPrefix(arg, "-"):
		return index, &clierrors.ArgumentError{
			Message:     "Unknown create-project option: " + arg,
			Option:      arg,
			Command:     clicore.CreateProjectCommandName,
			NextActions: []string{"Run `uloop create-project --help` to inspect supported options."},
		}
	case options.folder != "":
		return index, &clierrors.ArgumentError{
			Message:     "Unexpected extra create-project argument: " + arg,
			Received:    arg,
			Command:     clicore.CreateProjectCommandName,
			NextActions: []string{"Pass only one folder. Put quotes around a path that contains spaces."},
		}
	case strings.TrimSpace(arg) == "":
		return index, clierrors.InvalidValueArgumentError("<path>", arg, "folder path")
	default:
		options.folder = arg
		return index, nil
	}
}

// readCreateProjectOptionValue reads the value of an option and refuses an empty one. Why: a script passes one when its
// variable is not set, and the project would then be made with another Editor than was meant.
func readCreateProjectOptionValue(arg string, args []string, index int) (string, bool, error) {
	value, consumed, err := readLaunchOptionValue(arg, args, index)
	if err == nil && strings.TrimSpace(value) == "" {
		option, _, _ := strings.Cut(arg, "=")
		return "", false, clierrors.MissingValueArgumentError(option)
	}
	return value, consumed, err
}

func printCreateProjectHelp(stdout io.Writer) {
	for _, line := range []string{
		"Usage:",
		"  " + createProjectUsage,
		"",
		"Creates a Unity project that is ready for uloop: it makes the project from a template of the Editor, adds the",
		"uloop package and a .gitignore, starts Unity, waits until it takes commands, and installs the agent skills into",
		".claude and .agents of the project. <path> must be empty or not exist yet; a new Git repository is fine too.",
		"",
		"Options:",
		"  --editor-version <version>  Use this installed Unity Editor (default: the newest installed release)",
		"  --install-editor            Download and install the Editor when it is missing, which takes several GB; without",
		"                              --editor-version and without any Editor, the newest with long-term support (macOS, Windows)",
		"  --template <3d|2d|path>     Start from the Editor's empty 3D or 2D project, or from a template file or folder",
		"                              (default: 3d)",
		"  --batch                     Start Unity without a window, as `uloop launch --batch` does",
	} {
		clicore.WriteLine(stdout, line)
	}
}
