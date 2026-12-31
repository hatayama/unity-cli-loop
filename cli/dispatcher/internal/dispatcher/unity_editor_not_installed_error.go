package dispatcher

import (
	"fmt"
	"regexp"
	"runtime"
	"strings"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
)

const (
	errorCodeUnityEditorNotInstalled = "UNITY_EDITOR_NOT_INSTALLED"
	// waitForInstallerAction comes first when an Editor is not completely installed.
	waitForInstallerAction = "If Unity's installer is still at work, wait a few minutes, then run the same command again."
)

// wholeUnityVersionPattern matches a complete Unity version and nothing around it. Why it is checked: the version comes
// from a project file or the command line, and goes into commands the reader of the error may run.
var wholeUnityVersionPattern = regexp.MustCompile(`^\d+\.\d+\.\d+[a-z]\d+(?:[a-z]\d+)?$`)

// unityEditorNotInstalledError reports that the Editor a command has to work with is not installed. A command that ends
// with it has neither stopped nor started an Editor.
type unityEditorNotInstalledError struct {
	version string
	// requested is true when --editor-version named the version, and false when the project did.
	requested bool
	// revision identifies the build in Unity Hub's links, and is empty when the project does not say it.
	revision      string
	searchedPaths []string
	// isUnfinished is true when uloop has begun to install the Editor, and its installer has not written everything yet.
	isUnfinished   bool
	hasOfficialCLI bool
	// newestInstalled is an Editor the command could work with instead, and empty where another version would convert an
	// existing project.
	newestInstalled string
	// offer is what the command can do about it itself.
	offer installOffer
}

func (err unityEditorNotInstalledError) Error() string {
	state := "not installed"
	if err.isUnfinished {
		state = "not completely installed"
	}
	message := fmt.Sprintf("This project needs Unity %s, which is %s.", err.version, state)
	if err.requested {
		message = fmt.Sprintf("Unity %s, which --editor-version asks for, is %s.", err.version, state)
	}
	return message + err.offer.refusal()
}

func (err unityEditorNotInstalledError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	return clierrors.CLIError{
		ErrorCode:   errorCodeUnityEditorNotInstalled,
		Phase:       clierrors.ErrorPhaseExecution,
		Message:     err.Error(),
		Retryable:   false,
		SafeToRetry: true,
		ProjectRoot: context.ProjectRoot,
		Command:     context.Command,
		NextActions: err.nextActions(runtime.GOOS),
		Details: map[string]any{
			"EditorVersion": err.version,
			"SearchedPaths": err.searchedPaths,
		},
	}
}

// nextActions says how to install the missing Editor, or how to do without it where that is possible.
func (err unityEditorNotInstalledError) nextActions(goos string) []string {
	actions := err.installActions(goos)
	if err.isUnfinished {
		actions = append([]string{waitForInstallerAction}, actions...)
	}
	if err.newestInstalled == "" {
		return actions
	}
	return append(actions, fmt.Sprintf("Or leave out `--editor-version` to use Unity %s, the newest installed one.", err.newestInstalled))
}

// installActions says how to install the missing Editor, beginning with the way this machine is ready for.
// Why it never offers one of the installed versions: Unity converts a project it opens with another version.
func (err unityEditorNotInstalledError) installActions(goos string) []string {
	if !wholeUnityVersionPattern.MatchString(err.version) {
		return []string{err.correctVersionAction()}
	}

	if err.offer == installOffered {
		return []string{
			installOfferAction("Unity "+err.version, goos),
			"Or " + lowerFirst(err.unityHubAction(goos)) + " Then run the same command again.",
		}
	}
	steps := []string{
		err.unityHubAction(goos),
		fmt.Sprintf("Install the official Unity CLI (https://docs.unity.com/en-us/unity-cli) and run `unity install %s` (a download of several GB).", err.version),
	}
	if err.hasOfficialCLI {
		steps = []string{
			fmt.Sprintf("Run `unity install %s` (a download of several GB).", err.version),
			err.unityHubAction(goos),
		}
	}
	return []string{
		steps[0],
		"Or " + lowerFirst(steps[1]),
		"Then run the same command again.",
	}
}

func lowerFirst(sentence string) string {
	return strings.ToLower(sentence[:1]) + sentence[1:]
}

func (err unityEditorNotInstalledError) correctVersionAction() string {
	if err.requested {
		return "Pass a whole version to `--editor-version`, such as 6000.0.1f1."
	}
	return fmt.Sprintf("Check the version in %s. A whole version looks like 6000.0.1f1.", projectVersionFilePath)
}

// unityHubAction opens the version in Unity Hub with the command goos has for links. The Hub's links need the revision;
// without it the user has to look the version up.
func (err unityEditorNotInstalledError) unityHubAction(goos string) string {
	if err.revision == "" {
		return "Ask the user to install it with Unity Hub. Versions the Hub does not list are at https://unity.com/releases/editor/archive."
	}
	openCommand := "xdg-open"
	switch goos {
	case "darwin":
		openCommand = "open"
	case "windows":
		// Why without the empty title `start` is often given: PowerShell would open that title instead of the link.
		openCommand = "start"
	}
	return fmt.Sprintf("Run `%s unityhub://%s/%s` to open it in Unity Hub, and ask the user to confirm the install there.",
		openCommand, err.version, err.revision)
}
