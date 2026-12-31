package dispatcher

import (
	"errors"
	"fmt"
	"runtime"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
)

// noUnityEditorInstalledError reports that there is no Editor that could make a project.
type noUnityEditorInstalledError struct {
	// unfinishedVersion is an Editor that uloop has begun to install, and empty when there is none or when it would be of no
	// use for a project.
	unfinishedVersion string
	hasOfficialCLI    bool
	// offer is what the command can do about it itself.
	offer installOffer
}

// newNoUnityEditorInstalledError takes what the search for the newest Editor returned.
func newNoUnityEditorInstalledError(findErr error, offer installOffer) noUnityEditorInstalledError {
	result := noUnityEditorInstalledError{hasOfficialCLI: editorinstall.HasOfficialCLI(), offer: offer}
	var notFound editorinstall.NotFoundError
	if errors.As(findErr, &notFound) && notFound.IsUnfinished && supportsUloopPackage(notFound.Version) {
		result.unfinishedVersion = notFound.Version
	}
	return result
}

func (err noUnityEditorInstalledError) Error() string {
	if err.unfinishedVersion != "" {
		return fmt.Sprintf("No Unity Editor is completely installed. The installation of Unity %s was begun and not finished.", err.unfinishedVersion) + err.offer.refusal()
	}
	return "No Unity Editor is installed in a place Unity Hub knows." + err.offer.refusal()
}

func (err noUnityEditorInstalledError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	const again = "Then run the same command again."
	hub := fmt.Sprintf("Ask the user to install Unity %d.%d or newer with Unity Hub (https://unity.com/download).",
		oldestSupportedUnityMajor, oldestSupportedUnityMinor)
	actions := []string{hub, again}
	switch {
	case err.offer == installOffered:
		editor := "the newest Unity with long-term support"
		if err.unfinishedVersion != "" {
			editor = "Unity " + err.unfinishedVersion
		}
		actions = []string{installOfferAction(editor, runtime.GOOS), "Or " + lowerFirst(hub) + " " + again}
	case err.hasOfficialCLI:
		actions = []string{"Run `unity install lts` (a download of several GB).", again}
	}
	if err.unfinishedVersion != "" {
		actions = append([]string{waitForInstallerAction}, actions...)
	}
	return clierrors.CLIError{
		ErrorCode:   errorCodeUnityEditorNotInstalled,
		Phase:       clierrors.ErrorPhaseExecution,
		Message:     err.Error(),
		SafeToRetry: true,
		Command:     context.Command,
		NextActions: actions,
	}
}

func unsupportedUnityVersionError(version string) error {
	return &clierrors.ArgumentError{
		Message: fmt.Sprintf("The uloop package needs Unity %d.%d or newer, and the Editor for the new project is %s.",
			oldestSupportedUnityMajor, oldestSupportedUnityMinor, version),
		Option:      createProjectEditorVersionOption,
		Received:    version,
		Command:     clicore.CreateProjectCommandName,
		NextActions: []string{"Pass a newer installed version to `--editor-version`, or install one."},
	}
}

func editorWithoutTemplateError(version string, dimension string) error {
	return &clierrors.ArgumentError{
		Message:  fmt.Sprintf("Unity %s has no empty %s template of its own.", version, dimension),
		Option:   createProjectTemplateOption,
		Received: dimension,
		Command:  clicore.CreateProjectCommandName,
		NextActions: []string{
			"Pass another installed version to `--editor-version`: an Editor normally brings its templates with it.",
			"Or pass the path of a template file (.tgz) or folder to `--template`.",
		},
	}
}

func notATemplateError(path string) error {
	return &clierrors.ArgumentError{
		Message:  path + " is not a template of a Unity project.",
		Option:   createProjectTemplateOption,
		Received: path,
		Command:  clicore.CreateProjectCommandName,
		NextActions: []string{
			"Pass the archive (.tgz) of a template, or the folder that contains its package.json and its ProjectData~ folder.",
		},
	}
}

// windowWithoutDisplayError reports a machine on which an Editor with a window would end at once.
func windowWithoutDisplayError() error {
	return &clierrors.ArgumentError{
		Message:     "Unity cannot open a window here, because there is no X display (DISPLAY is not set).",
		Option:      launchBatchOption,
		Command:     clicore.CreateProjectCommandName,
		NextActions: []string{"Add `" + launchBatchOption + "` to work without a window, or set DISPLAY to an X display."},
	}
}

// createProjectRegistryError reports that the version of the uloop package could not be looked up. It differs from the
// error of `uloop package install` in that no project exists yet.
type createProjectRegistryError struct {
	cause error
}

func (err createProjectRegistryError) Error() string {
	return "Could not look up the newest uloop package on OpenUPM. No project was created."
}

func (err createProjectRegistryError) Unwrap() error {
	return err.cause
}

func (err createProjectRegistryError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	return clierrors.CLIError{
		ErrorCode:   clierrors.ErrorCodePackageRegistryUnavailable,
		Phase:       clierrors.ErrorPhaseExecution,
		Message:     err.Error(),
		Retryable:   true,
		SafeToRetry: true,
		Command:     context.Command,
		NextActions: []string{"Run the same command again when the network is available."},
		Details:     map[string]any{"Cause": err.cause.Error()},
	}
}
