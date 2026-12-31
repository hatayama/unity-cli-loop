package dispatcher

import (
	"context"
	"os"
	"runtime"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
	"github.com/hatayama/unity-cli-loop/common/unityprocess/unitydialog"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorsetup"
)

type launchDeps struct {
	now                     func() time.Time
	findRunningUnityProcess func(context.Context, string) (*unityprocess.UnityProcess, error)
	// isProcessAlive reports whether a process id names a process that has not exited, whatever the scan can read
	// of it.
	isProcessAlive func(int) bool
	// findForkedEditorCopies returns the copies the project's Editor forked that never became another program.
	findForkedEditorCopies func(context.Context, string) ([]int, error)
	// findRunningUnityProcessDefinitively is the lookup for quit, which must not read "no Editor" while an
	// Editor whose command line does not name its project may be this project's.
	findRunningUnityProcessDefinitively func(context.Context, string) (*unityprocess.UnityProcess, error)
	focusUnityProcess                   func(context.Context, int) error
	killUnityProcess                    func(int) error
	requestUnityQuit                    func(context.Context, string) bool
	resolveUnityExecutablePath          func(string) (string, error)
	// installEditor installs the Editor of a version, or the newest one when it is empty, tells its last argument how far
	// it is, and returns the version. It works only where canInstallEditor is true.
	installEditor             func(context.Context, string, func(string)) (string, error)
	canInstallEditor          bool
	waitForUnityProcessExit   func(context.Context, string, int, time.Duration, time.Duration) error
	waitForUnityStartupMarker func(context.Context, string, time.Duration, time.Duration) error
	waitForFreshUnityLockfile func(context.Context, string, time.Time, time.Duration, time.Duration) error
	waitForV2ServerReady      func(context.Context, string, string, *clicore.DialogLookout, time.Duration, time.Duration) error
	// findAwaitedEditor is the lookup from which a readiness wait concludes that the Editor it waits for has exited.
	findAwaitedEditor    clicore.EditorLookup
	waitForToolReadiness func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error
	// readMainThreadStall asks the Editor how long its main thread has been still while launch waits.
	readMainThreadStall mainThreadStallReader
	// readCompileErrorCount asks the ready Editor how many C# compile errors it has; 0 when it cannot say.
	readCompileErrorCount    func(context.Context, string) int
	launchStallWatchInterval time.Duration
	// lookForDialogs reads the modal dialogs of the Editor that lookupProcess finds, through the
	// operating system.
	lookForDialogs func(context.Context, string, unitydialog.ProcessLookup) ([]unitydialog.Dialog, error)
	// answerDialog reads the modal dialogs of the Editor lookupProcess finds and, in the same look,
	// presses answer's label in the frontmost one when it is the dialog answer names.
	answerDialog func(
		ctx context.Context, projectRoot string, lookupProcess unitydialog.ProcessLookup, answer unitydialog.DialogAnswer,
	) (unitydialog.AnswerResult, error)
	// canFocusUnity is whether focusUnityProcess works on this operating system.
	canFocusUnity bool
	// canPressDialogs is whether uloop press-dialog-button works on this operating system.
	canPressDialogs         bool
	probeProjectIpcFallback func(context.Context, string) error
	removePath              func(string) error
	statPath                func(string) (os.FileInfo, error)
	isUnityLockfileHeld     func(string) (bool, error)
	sleep                   func(time.Duration)
	// lacksXDisplay reports whether an Editor started now would find no X display, so a batch launch must add
	// -nographics for the Editor to start at all.
	lacksXDisplay func() bool
}

func defaultLaunchDeps() launchDeps {
	return launchDeps{
		now:                                 time.Now,
		findRunningUnityProcess:             unityprocess.FindRunningUnityProcess,
		isProcessAlive:                      isProcessAlive,
		findForkedEditorCopies:              unityprocess.FindForkedEditorCopies,
		findRunningUnityProcessDefinitively: unityprocess.FindRunningUnityProcessDefinitively,
		focusUnityProcess:                   unityprocess.FocusUnityProcess,
		killUnityProcess:                    killUnityProcess,
		requestUnityQuit:                    requestUnityQuit,
		resolveUnityExecutablePath:          editorinstall.Find,
		installEditor:                       editorsetup.Install,
		canInstallEditor:                    editorsetup.IsSupported(),
		waitForUnityProcessExit:             waitForUnityProcessExit,
		waitForUnityStartupMarker:           waitForUnityStartupMarkerOrTimeout,
		waitForFreshUnityLockfile:           waitForFreshUnityLockfile,
		waitForV2ServerReady: func(
			ctx context.Context,
			projectRoot string,
			previousServerSessionID string,
			lookout *clicore.DialogLookout,
			poll time.Duration,
			timeout time.Duration,
		) error {
			return waitForV2ServerReady(ctx, projectRoot, previousServerSessionID, defaultV2ServerDial, lookout, poll, timeout)
		},
		lookForDialogs:           lookForLaunchDialogs,
		answerDialog:             answerLaunchDialog,
		canFocusUnity:            runtime.GOOS == "darwin" || runtime.GOOS == "windows",
		canPressDialogs:          unitydialog.NewInspector(runtime.GOOS, nil).CanPress(),
		findAwaitedEditor:        unityprocess.FindAnyRunningUnityProcessDefinitively,
		waitForToolReadiness:     clicore.WaitForToolReadinessWithTimeout,
		readMainThreadStall:      readEditorMainThreadStall,
		readCompileErrorCount:    readEditorCompileErrorCount,
		launchStallWatchInterval: launchStallWatchInterval,
		probeProjectIpcFallback:  clicore.ProbeToolReadinessSequence,
		removePath:               os.RemoveAll,
		statPath:                 os.Stat,
		isUnityLockfileHeld:      isUnityLockfileHeld,
		sleep:                    time.Sleep,
		lacksXDisplay: func() bool {
			return launchLacksXDisplay(runtime.GOOS, os.Getenv("DISPLAY"))
		},
	}
}

// lookForLaunchDialogs reads the dialogs of the Editor lookupProcess finds, on this operating system.
func lookForLaunchDialogs(
	ctx context.Context,
	projectRoot string,
	lookupProcess unitydialog.ProcessLookup,
) ([]unitydialog.Dialog, error) {
	return unitydialog.NewInspector(runtime.GOOS, lookupProcess).Inspect(ctx, projectRoot)
}

// answerLaunchDialog reads the dialogs of the Editor lookupProcess finds and gives answer to the
// frontmost one when it is the dialog answer names, on this operating system.
func answerLaunchDialog(
	ctx context.Context,
	projectRoot string,
	lookupProcess unitydialog.ProcessLookup,
	answer unitydialog.DialogAnswer,
) (unitydialog.AnswerResult, error) {
	return unitydialog.NewInspector(runtime.GOOS, lookupProcess).InspectAndAnswer(ctx, projectRoot, answer)
}
