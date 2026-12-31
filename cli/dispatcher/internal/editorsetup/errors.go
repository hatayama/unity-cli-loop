package editorsetup

import (
	"errors"
	"fmt"
	"os/exec"
	"regexp"
	"strings"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/nativepath"
)

const (
	errorCodeEditorInstallFailed = "UNITY_EDITOR_INSTALL_FAILED"
	// shownOutputLength is how much of the output of a program an error shows, from its end.
	shownOutputLength = 1000

	sameCommandAction = "Run the same command again."
	solveCauseAction  = "Solve what Details.Cause says, then run the same command again."
	unityHubAction    = "Ask the user to install it with Unity Hub (https://unity.com/download)."
)

// Error reports that an Editor was not installed. No complete one is where Editors are looked for, unless the message says
// that it is installed and only the cleanup failed, that the installer goes on, or that all of its files are there.
type Error struct {
	message string
	actions []string
	// isPassing is true when the same command can work a moment later without any change.
	isPassing bool
	// isInterruption is true when the caller stopped the command.
	isInterruption bool
	// isPackageUseless is true when no later attempt can go on from what was downloaded.
	isPackageUseless bool
	// leftDownloadIn is the folder with a download that the next attempt goes on from, and empty when there is none.
	// leftDownloadOf is its version.
	leftDownloadIn string
	leftDownloadOf string
	// unfinishedEditor is the folder of an Editor that is not complete, and only the folder with the download says so.
	unfinishedEditor string
	cause            error
}

func (err Error) Error() string {
	return err.message
}

func (err Error) Unwrap() error {
	return err.cause
}

// ToCLIError describes the failure and says what to do about it.
func (err Error) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	result := clierrors.CLIError{
		ErrorCode:   errorCodeEditorInstallFailed,
		Phase:       clierrors.ErrorPhaseExecution,
		Retryable:   err.isPassing,
		SafeToRetry: true,
		ProjectRoot: context.ProjectRoot,
		Command:     context.Command,
	}
	if err.isInterruption {
		result = clierrors.ClassifyError(err.cause, context)
		// Why, unlike for other commands: the next attempt goes on from what this one left.
		result.SafeToRetry = true
	}
	result.Message = err.message
	result.NextActions = err.actions
	result.Details = map[string]any{}
	if err.cause != nil {
		result.Details["Cause"] = err.cause.Error()
	}
	if err.leftDownloadIn != "" {
		result.Details["DownloadFolder"] = err.leftDownloadIn
		result.NextActions = append(result.NextActions[:len(result.NextActions):len(result.NextActions)],
			fmt.Sprintf("What was downloaded stays in Details.DownloadFolder, and the same command goes on from there. "+
				"If you gave `create-project` no version, add `--editor-version %s`: a newer one may be out by then. "+
				"Delete that folder only when this Unity is not wanted any more.", err.leftDownloadOf))
	}
	if err.unfinishedEditor != "" {
		result.NextActions = append(result.NextActions, fmt.Sprintf(
			"%s holds an Editor that is not complete, and only Details.DownloadFolder says so. If you delete them, delete that Editor first.",
			err.unfinishedEditor))
	}
	return result
}

func isInterruption(err error) bool {
	var failure Error
	return errors.As(err, &failure) && failure.isInterruption
}

func interruptedError(version string, cause error) Error {
	return Error{
		message:        fmt.Sprintf("The command was interrupted before %s was installed.", editorName(version)),
		actions:        []string{"Run the same command again to install it."},
		isInterruption: true,
		cause:          cause,
	}
}

func releaseServiceError(version string, cause error) Error {
	return Error{
		message:   fmt.Sprintf("Unity's release service gave no usable answer about %s.", editorName(version)),
		actions:   []string{"Details.Cause says why. Run the same command again a moment later, when the network is available."},
		isPassing: true,
		cause:     cause,
	}
}

func notOfferedError(version string) Error {
	return Error{
		message: fmt.Sprintf("Unity offers no download of %s for this machine.", editorName(version)),
		actions: []string{"Check the version. All released ones are at https://unity.com/releases/editor/archive."},
	}
}

func downloadError(version string, cause error) Error {
	failure := Error{
		message:   fmt.Sprintf("The download of %s failed.", editorName(version)),
		actions:   []string{solveCauseAction},
		isPassing: isWorthRetrying(cause),
		cause:     cause,
	}
	if failure.isPassing {
		failure.actions = []string{"Run the same command again when the network is available. Details.Cause says what went wrong."}
	}
	return failure
}

func damagedError(version string) Error {
	return Error{
		message:          fmt.Sprintf("The download of %s was damaged.", editorName(version)),
		actions:          []string{sameCommandAction},
		isPassing:        true,
		isPackageUseless: true,
	}
}

func foreignPackageError(version string, cause error) Error {
	return Error{
		message:          fmt.Sprintf("The download of %s is not signed by Unity.", editorName(version)),
		actions:          []string{unityHubAction, "Something between this machine and Unity's servers may have replaced the file. Tell the user."},
		isPackageUseless: true,
		cause:            cause,
	}
}

func leftoverError(version string, folder string, cause error) Error {
	return Error{
		message: fmt.Sprintf("%s is installed, but the files its installation needed could not be deleted.", editorName(version)),
		actions: []string{deleteAction(folder), "Then run the same command again: it goes on with the installed Editor."},
		cause:   cause,
	}
}

func deleteAction(path string) string {
	return fmt.Sprintf("Delete %s, which takes several GB.", path)
}

func noEditorInPackageError(version string) Error {
	return Error{
		message: fmt.Sprintf("The package of %s is not laid out as expected.", editorName(version)),
		actions: []string{unityHubAction},
	}
}

func folderError(folder string, cause error) Error {
	return Error{
		message: fmt.Sprintf("Cannot write to %s, which the installation needs.", folder),
		actions: []string{"Ask the user to install it with Unity Hub (https://unity.com/download), which can ask for a password, or to choose a folder of their own in the Hub's settings."},
		cause:   cause,
	}
}

// cacheError is folderError for the folder of uloop itself.
func cacheError(folder string, cause error) Error {
	return Error{
		message: fmt.Sprintf("Cannot write to %s, which the installation needs.", folder),
		actions: []string{fmt.Sprintf("Details.Cause says why. Make that folder writable, or set %s to a folder the user may write to. Then run the same command again.", nativepath.CacheDirEnvName)},
		cause:   cause,
	}
}

func targetInUseError(version string, target string) Error {
	return Error{
		message: fmt.Sprintf("%s exists, but %s cannot be found in it.", target, editorName(version)),
		actions: []string{"Look at what is in that folder and whether the user may read it. Delete it only if it is what an unfinished installation left. " +
			"Then run the same command again."},
	}
}

func busyError(version string, cause error) Error {
	return Error{
		message:   fmt.Sprintf("Another uloop is installing %s right now.", editorName(version)),
		actions:   []string{"Wait until it is done, then run the same command again."},
		isPassing: true,
		cause:     cause,
	}
}

func installerAtWorkError(version string) Error {
	return Error{
		message:   fmt.Sprintf("Unity's installer, which an earlier command started, is still installing %s.", editorName(version)),
		actions:   []string{"Wait a few minutes, then run the same command again: it goes on with the installed Editor."},
		isPassing: true,
	}
}

func installerGoesOnError(version string, cause error) Error {
	return Error{
		message:        fmt.Sprintf("The command was interrupted, but Unity's installer goes on without it and installs %s.", editorName(version)),
		actions:        []string{"Wait a few minutes, then run the same command again: it goes on with the installed Editor."},
		isInterruption: true,
		// Once the installer is done, nobody needs the package any more.
		isPackageUseless: true,
		cause:            cause,
	}
}

func notConfirmedError(version string) Error {
	return Error{
		message: fmt.Sprintf("Windows did not let Unity's installer install %s: the dialog that asks for permission was declined, or closed without an answer.", editorName(version)),
		actions: []string{"Ask the user to be at the machine and to confirm the dialog, which names Unity as the publisher. Then run the same command again: the dialog comes up soon after its start."},
	}
}

// installerComplaintError reports an installer that has written everything and says all the same that it failed.
func installerComplaintError(version string, cause error) Error {
	return Error{
		message: fmt.Sprintf("Unity's installer reported a problem at its end. All files of %s are in their place.", editorName(version)),
		actions: []string{"Details.Cause says what it reported. Tell the user. Run the same command again to go on with this Editor. " +
			"If it does not work, ask the user to install it anew with Unity Hub (https://unity.com/download)."},
		isPackageUseless: true,
		cause:            cause,
	}
}

func installerFailedError(version string, cause error) Error {
	return Error{
		message: fmt.Sprintf("Unity's installer ended without having installed %s.", editorName(version)),
		actions: []string{"Run the same command again. If the installer fails once more: " + "ask the user to install it with Unity Hub (https://unity.com/download)."},
		cause:   cause,
	}
}

func spaceError(version string, folder string, needed int64, free int64) Error {
	return Error{
		message: fmt.Sprintf("There is not enough space for %s: the installation needs %s on the disk of %s, and %s are free.",
			editorName(version), gigabytes(needed), folder, gigabytes(free)),
		actions: []string{"Ask the user to free some space. Then run the same command again."},
	}
}

func otherError(version string, cause error) Error {
	return Error{
		message: fmt.Sprintf("%s was not installed. Details.Cause says why.", editorName(version)),
		actions: []string{solveCauseAction},
		cause:   cause,
	}
}

func editorName(version string) string {
	if version == "" {
		return "the newest Unity"
	}
	return "Unity " + version
}

var (
	errNotSignedByUnity = errors.New("the signature is not Unity's")
	// unityTeamPattern matches the ids Apple gave Unity as a developer. The second one signed the Editors before 2024,
	// when another company of the Unity group published them.
	unityTeamPattern = regexp.MustCompile(`\((?:9QW8UQUTAA|BVPN9UFA9B)\)`)
)

// macSignerError returns an error unless output, which is what macOS says about a signed package, names Unity as the signer.
func macSignerError(output string, runErr error) error {
	var ended *exec.ExitError
	if runErr != nil && (!errors.As(runErr, &ended) || !ended.Exited()) {
		// macOS was not asked at all, or did not get to an answer.
		return commandError(output, runErr)
	}
	if runErr != nil || strings.Contains(output, "untrusted") || !unityTeamPattern.MatchString(output) {
		return commandError(output, errors.Join(errNotSignedByUnity, runErr))
	}
	return nil
}

// commandError adds the end of what a program wrote to the error it ended with.
func commandError(output string, runErr error) error {
	if runErr == nil {
		return nil
	}
	output = strings.TrimSpace(output)
	if len(output) > shownOutputLength {
		output = output[len(output)-shownOutputLength:]
	}
	return fmt.Errorf("%w: %s", runErr, output)
}
