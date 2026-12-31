package dispatcher

import (
	"context"
	"errors"
	"fmt"
	"io"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/ui"
)

const installEditorOption = "--install-editor"

// installOffer is what a command that lacks its Editor can say about installing it itself.
type installOffer int

const (
	// noInstallOffer is for a command without the option, and for a system on which it does not work.
	noInstallOffer installOffer = iota
	// installOffered means that the option would solve the problem.
	installOffered
	// installRefused means that the option was given on a system on which it does not work.
	installRefused
)

func newInstallOffer(wasAskedFor bool, deps launchDeps) installOffer {
	switch {
	case wasAskedFor && !deps.canInstallEditor:
		return installRefused
	case !wasAskedFor && deps.canInstallEditor:
		return installOffered
	default:
		return noInstallOffer
	}
}

// refusal is what an error about a missing Editor adds when the option was of no use.
func (offer installOffer) refusal() string {
	if offer != installRefused {
		return ""
	}
	return " `" + installEditorOption + "` works only on macOS and Windows so far."
}

// installOfferAction leaves the decision to the user, because a download of that size can cost money or take long.
func installOfferAction(editor string, goos string) string {
	action := "If the user agrees to a download of several GB, run the same command again with `" + installEditorOption +
		"`: it installs " + editor + " and goes on."
	if goos == "windows" {
		action += " After the download Windows usually asks for permission to install it, so tell the user to be at the machine and to confirm."
	}
	return action
}

// withInstallOffer adds to an error about a missing version what the command can do about it itself.
func withInstallOffer(err error, offer installOffer) error {
	var notInstalled unityEditorNotInstalledError
	if errors.As(err, &notInstalled) {
		notInstalled.offer = offer
		return notInstalled
	}
	return err
}

// installableVersion returns the version to install when err is about a missing Editor, and "" for the newest one. An
// installation that was begun comes before another one. The result is false when err is about something else, or when
// there can be no Editor of that version.
func installableVersion(err error) (string, bool) {
	var notInstalled unityEditorNotInstalledError
	if errors.As(err, &notInstalled) {
		return notInstalled.version, wholeUnityVersionPattern.MatchString(notInstalled.version)
	}
	var noneInstalled noUnityEditorInstalledError
	isNoneInstalled := errors.As(err, &noneInstalled)
	return noneInstalled.unfinishedVersion, isNoneInstalled
}

// installMissingEditor installs the Editor of version, or the newest one when it is empty, and returns its version.
func installMissingEditor(
	ctx context.Context,
	version string,
	stdout io.Writer,
	stderr io.Writer,
	deps launchDeps,
) (string, error) {
	spinner := ui.NewLaunchSpinner(stdout, stderr)
	defer spinner.Stop()
	installed, err := deps.installEditor(ctx, version, func(line string) {
		spinner.Update(line)
		if !spinner.Enabled {
			clicore.WriteLine(stdout, line)
		}
	})
	if err != nil {
		return "", err
	}
	spinner.Stop()
	clicore.WriteFormat(stdout, "Installed Unity %s\n", installed.Version)
	if installed.Remark != "" {
		clicore.WriteLine(stdout, installed.Remark)
	}
	if ctx.Err() != nil {
		return "", interruptedAfterInstallationError{version: installed.Version, cause: ctx.Err()}
	}
	return installed.Version, nil
}

// interruptedAfterInstallationError reports an interruption that came too late to stop the installation of an Editor, but
// in time to stop what was to follow.
type interruptedAfterInstallationError struct {
	version string
	cause   error
}

func (err interruptedAfterInstallationError) Error() string {
	return fmt.Sprintf("Unity %s was installed. The command was interrupted before it did anything with it.", err.version)
}

func (err interruptedAfterInstallationError) Unwrap() error {
	return err.cause
}

func (err interruptedAfterInstallationError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	interrupted := clierrors.ClassifyError(err.cause, context)
	interrupted.Message = err.Error()
	interrupted.SafeToRetry = true
	interrupted.NextActions = []string{"Run the same command again to go on with the installed Editor."}
	return interrupted
}
