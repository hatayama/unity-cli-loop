package dispatcher

import (
	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
)

// launchBatchOption is the flag that starts the Editor without a window.
const launchBatchOption = "--batch"

// launchBatchRequiresRestartError refuses to reuse a running GUI Editor for --batch. Why: --batch asks for an
// Editor with no window, and reusing the GUI Editor would silently hand back one that has a window.
func launchBatchRequiresRestartError() error {
	return &clierrors.ArgumentError{
		Message:  launchBatchOption + " requires --restart when a GUI Unity Editor is already running for this project.",
		Option:   launchBatchOption,
		Received: launchBatchOption,
		Command:  clicore.LaunchCommandName,
		NextActions: []string{
			"Run `uloop launch --restart --batch` to replace the GUI Editor with a batch Editor.",
		},
	}
}
