package dispatcher

import (
	"context"
	"errors"
	"fmt"
	"strconv"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
)

type launchStartupTimeoutError struct {
	projectRoot string
	cause       error
	// safeModePromptIgnored is whether launch pressed Ignore on Unity's Safe Mode prompt before the
	// wait ran out of time.
	safeModePromptIgnored bool
	// batch is whether the Editor launch waited for runs in batch mode, which launch never focuses.
	batch bool
	// lastLook is what the wait last saw of the Editor: its main thread, or its log while its server could
	// not be asked.
	lastLook launchStallReading
	// unityPid is the Editor's process ID, 0 when launch does not know it.
	unityPid int
}

// launchReadiness is what a launch wait that ended saw on the way.
type launchReadiness struct {
	// safeModePromptIgnored is whether launch pressed Ignore on Unity's Safe Mode prompt.
	safeModePromptIgnored bool
	// olderPackageProtocol is whether the package refused this dispatcher's newer IPC protocol, so
	// launch confirmed only that the Editor answers.
	olderPackageProtocol bool
	// compileErrorCount is how many C# compile errors the ready Editor reported; 0 when it compiled or could
	// not say.
	compileErrorCount int
}

func (err launchStartupTimeoutError) Error() string {
	if err.cause == nil {
		return "Unity startup did not finish before the launch timeout"
	}
	return fmt.Sprintf("Unity startup did not finish before the launch timeout: %s", err.cause.Error())
}

func (err launchStartupTimeoutError) Unwrap() error {
	return err.cause
}

// waitForLaunchReadinessWithDeps waits for the Editor launch opened or found, pressing Ignore once on
// Unity's Safe Mode prompt; restart is whether launch ran with --restart, and batch is whether the Editor it
// waits for runs in batch mode.
// Why only a dialog stop and a startup timeout report the pressed prompt: every other end is an error
// clicore builds, and reporting it there would change an error type the project runner shares.
func waitForLaunchReadinessWithDeps(
	ctx context.Context, projectRoot string, restart bool, batch bool, deps launchDeps,
) (launchReadiness, error) {
	answerer := newSafeModePromptAnswerer(projectRoot, deps)
	err := deps.waitForToolReadiness(ctx, projectRoot, launchReadinessTimeout, answerer.findDialogs, launchDialogLookSchedule(), deps.findAwaitedEditor)
	readiness := launchReadiness{safeModePromptIgnored: answerer.ignored}
	if err == nil {
		// Why after readiness: an Editor with compile errors still becomes ready, and only it knows the count.
		readiness.compileErrorCount = deps.readCompileErrorCount(ctx, projectRoot)
		return readiness, nil
	}
	// Why only while ctx is live: a refusal that arrives after cancellation must not turn a canceled
	// launch into a success.
	if ctx.Err() == nil && isNewerDispatcherProtocolMismatch(err) {
		readiness.olderPackageProtocol = true
		return readiness, nil
	}
	var blocked clicore.ToolReadinessBlockedByDialogError
	if errors.As(err, &blocked) {
		return readiness, asLaunchDialogError(err, projectRoot, deps.canPressDialogs, restart, answerer.ignored)
	}
	if ctx.Err() != nil || clicore.IsReadinessCLIUpdateRequiredError(err) {
		return readiness, err
	}
	var notRespondingErr clierrors.UnityServerNotRespondingError
	if !errors.As(err, &notRespondingErr) {
		return readiness, err
	}
	return readiness, launchStartupTimeoutError{
		projectRoot:           projectRoot,
		cause:                 err,
		safeModePromptIgnored: answerer.ignored,
		batch:                 batch,
	}
}

func (err launchStartupTimeoutError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	projectRoot := clicore.FirstNonEmpty(context.ProjectRoot, err.projectRoot)
	details := map[string]any{
		"TimeoutSeconds": int(launchReadinessTimeout.Seconds()),
	}
	if err.cause != nil {
		details["Cause"] = err.cause.Error()
	}
	// Why only when true: a launch that pressed nothing keeps the output it always had.
	if err.safeModePromptIgnored {
		details["SafeModePromptIgnored"] = true
	}
	// Why the stuck action first and no wait action then: when the wait saw the Editor stuck, waiting for
	// an import is the wrong move, and readers act on the first action.
	nextActions := err.stuckNextActions(details)
	if len(nextActions) == 0 {
		nextActions = append(nextActions, "Wait for Unity to finish importing assets, compiling scripts, or reloading the domain.")
	}
	nextActions = append(nextActions,
		"After the Editor becomes responsive, continue with the uloop command you wanted to run.",
		launchStuckAction(err.batch),
	)
	return clierrors.CLIError{
		ErrorCode:   clierrors.ErrorCodeUnityStartupTimeout,
		Phase:       clierrors.ErrorPhaseConnection,
		Message:     "Unity is running, but the Editor did not finish startup before the launch timeout.",
		Retryable:   true,
		SafeToRetry: true,
		ProjectRoot: projectRoot,
		Command:     context.Command,
		NextActions: nextActions,
		Details:     details,
	}
}

// stuckNextActions adds what the last look says about an Editor that seems stuck to details and returns
// the next action for it. Why only past the notice thresholds: a shorter stall or silence is the compile
// or import the first action already names.
func (err launchStartupTimeoutError) stuckNextActions(details map[string]any) []string {
	look := err.lastLook
	if look.mainThreadStallSeconds >= launchStallNoticeSeconds {
		details["MainThreadStalledSeconds"] = int(look.mainThreadStallSeconds)
		return []string{fmt.Sprintf(
			"Unity's main thread had not run for %ds, so a dialog or code in the project or a package holds it. %s",
			int(look.mainThreadStallSeconds), launchSampleAdvice(err.unityPid))}
	}
	if look.editorLogKnown && look.editorLog.SecondsSinceWrite >= launchLogSilenceNoticeSeconds {
		details["EditorLogSilentSeconds"] = int(look.editorLog.SecondsSinceWrite)
		details["EditorLogLastLine"] = look.editorLog.LastLine
		return []string{fmt.Sprintf(
			"The uloop server never came up and Unity had not written to its Editor log for %ds, so Unity waits "+
				"before it loads C#, for example on a package registry it cannot reach; read EditorLogLastLine. %s",
			int(look.editorLog.SecondsSinceWrite), launchSampleAdvice(err.unityPid))}
	}
	return nil
}

// launchSampleAdvice says how to see where the Editor is stuck. Why the note on C#: sample prints native
// frames only, so managed methods show as ??? and the reader should not expect package names there.
func launchSampleAdvice(pid int) string {
	processID := "<Unity process id>"
	if pid > 0 {
		processID = strconv.Itoa(pid)
	}
	return fmt.Sprintf("On macOS, sample %s 5 shows where it is stuck (native frames only; C# methods appear as ???).",
		processID)
}

// launchStuckAction is the last-resort advice for an Editor that seems stuck. Why a batch Editor gets other
// words: launch never focuses it and it starts without a Console window, so only the log is left to read.
func launchStuckAction(batch bool) string {
	if batch {
		return "If Unity appears stuck, check the Editor log."
	}
	return "If Unity appears stuck, focus the Editor and check the Console or Editor log."
}
