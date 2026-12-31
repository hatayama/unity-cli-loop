package projectcreate

import (
	"cmp"
	"fmt"
	"os"
	"strings"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

const (
	errorCodeProjectFolderInUse  = "PROJECT_FOLDER_IN_USE"
	errorCodeProjectNotCreated   = "PROJECT_NOT_CREATED"
	missingLicenseMarker         = "No valid Unity Editor license"
	unityHubDownloadURL          = "https://unity.com/download"
	detailsKeyEditorLog          = "EditorLog"
	detailsKeyEditorLogLastLines = "EditorLogLastLines"
)

// FolderInUseError refuses a folder that already holds something a new project could mix with.
type FolderInUseError struct {
	Folder string
	// Entry is one of the things in the folder, and empty when Folder itself is a file.
	Entry string
}

func (err FolderInUseError) Error() string {
	if err.Entry == "" {
		return fmt.Sprintf("%s is a file, not a folder.", err.Folder)
	}
	return fmt.Sprintf("%s already contains %s. A new project needs a folder that is empty or does not exist yet.", err.Folder, err.Entry)
}

func (err FolderInUseError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	return clierrors.CLIError{
		ErrorCode:   errorCodeProjectFolderInUse,
		Phase:       clierrors.ErrorPhaseArgumentParsing,
		Message:     err.Error(),
		SafeToRetry: true,
		Command:     context.Command,
		NextActions: []string{"Pass another folder, or delete this one if it is left from an attempt that was not finished. Nothing was changed."},
		Details:     map[string]any{"Folder": err.Folder},
	}
}

// UnityFailedError reports that Unity ended without having made the project.
type UnityFailedError struct {
	Folder string
	// LogPath is the log of that run, which stays for the reader of the error.
	LogPath        string
	lastLines      []string
	missingLicense bool
	cause          error
}

func newUnityFailedError(folder string, logPath string, startedAt time.Time, cause error) UnityFailedError {
	lines, _ := unityprocess.ReadEditorLogEnd(logPath, startedAt.Truncate(time.Second))
	content, _ := os.ReadFile(logPath)
	return UnityFailedError{
		Folder:         folder,
		LogPath:        logPath,
		lastLines:      lines,
		missingLicense: strings.Contains(string(content), missingLicenseMarker),
		cause:          cause,
	}
}

func (err UnityFailedError) Error() string {
	if err.missingLicense {
		return "Unity did not create the project, because it has no valid license on this machine."
	}
	if err.cause == nil {
		return "Unity ended without creating the project."
	}
	return fmt.Sprintf("Unity did not create the project: %v", err.cause)
}

func (err UnityFailedError) Unwrap() error {
	return err.cause
}

func (err UnityFailedError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	return clierrors.CLIError{
		ErrorCode:   errorCodeProjectNotCreated,
		Phase:       clierrors.ErrorPhaseExecution,
		Message:     err.Error(),
		SafeToRetry: true,
		ProjectRoot: cmp.Or(context.ProjectRoot, err.Folder),
		Command:     context.Command,
		NextActions: err.nextActions(),
		Details: map[string]any{
			detailsKeyEditorLog:          err.LogPath,
			detailsKeyEditorLogLastLines: err.lastLines,
		},
	}
}

func (err UnityFailedError) nextActions() []string {
	first := "Read Details." + detailsKeyEditorLog + " for why Unity ended."
	if err.missingLicense {
		first = "Ask the user to sign in to Unity Hub (" + unityHubDownloadURL + ") and to activate a license there."
	}
	return []string{first, retryAction(err.Folder)}
}

// retryAction says how to try again after an attempt that made no complete project in folder.
func retryAction(folder string) string {
	if CheckFolder(folder) != nil {
		return "Delete " + folder + ", which holds an unfinished project now, and run the same command again."
	}
	return "Run the same command again."
}

// InterruptedError reports that the caller stopped the command while Unity was making the project.
type InterruptedError struct {
	Folder string
	cause  error
}

func (err InterruptedError) Error() string {
	return "The command was interrupted before Unity had finished the project."
}

func (err InterruptedError) Unwrap() error {
	return err.cause
}

func (err InterruptedError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	interrupted := clierrors.ClassifyError(err.cause, context)
	interrupted.Message = err.Error()
	// Why not the usual advice to look at Unity: this Unity has been ended.
	interrupted.NextActions = []string{retryAction(err.Folder)}
	return interrupted
}
