package dispatcher

import (
	"context"
	"errors"
	"io"

	"github.com/hatayama/unity-cli-loop/common/clicore"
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
	return " `" + installEditorOption + "` works only on macOS so far."
}

// installOfferAction leaves the decision to the user, because a download of that size can cost money or take long.
func installOfferAction(editor string) string {
	return "If the user agrees to a download of several GB, run the same command again with `" + installEditorOption +
		"`: it installs " + editor + " and goes on."
}

// withInstallOffer adds to an error about a missing Editor what the command can do about it itself.
func withInstallOffer(err error, offer installOffer) error {
	var notInstalled unityEditorNotInstalledError
	if errors.As(err, &notInstalled) {
		notInstalled.offer = offer
		return notInstalled
	}
	var noneInstalled noUnityEditorInstalledError
	if errors.As(err, &noneInstalled) {
		noneInstalled.offer = offer
		return noneInstalled
	}
	return err
}

// installableVersion returns the version to install when err is about a missing Editor, and "" for the newest one. The
// result is false when err is about something else, or when there can be no Editor of that version.
func installableVersion(err error) (string, bool) {
	var notInstalled unityEditorNotInstalledError
	if errors.As(err, &notInstalled) {
		return notInstalled.version, wholeUnityVersionPattern.MatchString(notInstalled.version)
	}
	var noneInstalled noUnityEditorInstalledError
	return "", errors.As(err, &noneInstalled)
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
	clicore.WriteFormat(stdout, "Installed Unity %s\n", installed)
	// Why: an interruption can come too late to stop the installation, and still has to stop what follows it.
	return installed, ctx.Err()
}
