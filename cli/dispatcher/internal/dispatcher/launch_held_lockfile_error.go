package dispatcher

import (
	"fmt"
	"runtime"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
)

const errorCodeUnityProjectAlreadyOpen = "UNITY_PROJECT_ALREADY_OPEN"

// heldUnityLockfileError reports that launch found no Editor for the project while a process still
// holds the project's lockfile, so launch neither removed the lockfile nor started an Editor.
type heldUnityLockfileError struct {
	lockfilePath string
}

func (err heldUnityLockfileError) Error() string {
	return fmt.Sprintf("a running process still holds %s, but no Unity Editor was found for this project", err.lockfilePath)
}

func (err heldUnityLockfileError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	return clierrors.CLIError{
		ErrorCode: errorCodeUnityProjectAlreadyOpen,
		Phase:     clierrors.ErrorPhaseExecution,
		Message: "A running process still holds this project's UnityLockfile, but no Unity Editor was found for the project. " +
			"Launch did not start another Editor, because two Editors on one project corrupt each other's Temp and Library.",
		Retryable:   false,
		SafeToRetry: false,
		ProjectRoot: context.ProjectRoot,
		Command:     context.Command,
		NextActions: heldUnityLockfileNextActions(runtime.GOOS),
		Details: map[string]any{
			"LockfilePath": err.lockfilePath,
		},
	}
}

// heldUnityLockfileNextActions tells the user how to find the process behind the held lockfile, with the tools of the
// platform launch runs on. Why only the process ID, start time and executable: a Unity command line can contain access
// tokens and passwords, and the reader may save or share what these steps print.
func heldUnityLockfileNextActions(goos string) []string {
	const closeHolder = "If it is a Unity Editor, use or close it; if it is a build or a test run, wait until it ends. Then run the launch command again."
	if goos == "windows" {
		return []string{
			"Find the process that holds the lockfile in Resource Monitor: CPU tab, Associated Handles, search for UnityLockfile.",
			"To see when each Unity process started, run " +
				"`Get-CimInstance Win32_Process -Filter \"Name = 'Unity.exe'\" | Select-Object ProcessId, CreationDate, ExecutablePath` in PowerShell.",
			closeHolder,
		}
	}
	return []string{
		"Find the process that holds the lockfile: run `lsof` on the LockfilePath in Details.",
		"To see when that process started and what it is, run `ps -o pid,lstart,comm -p <PID>` with the PID lsof shows.",
		closeHolder,
	}
}
