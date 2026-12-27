package dispatcher

import (
	"context"
	"errors"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"regexp"
	"strconv"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/ui"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/project"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

const (
	launchLockfilePoll        = 100 * time.Millisecond
	launchLockfileTimeout     = 5 * time.Second
	launchProcessExitPoll     = 100 * time.Millisecond
	launchProcessExitTimeout  = 20 * time.Second
	launchReadinessTimeout    = 10 * time.Minute
	launchV2ServerReadyPoll   = 500 * time.Millisecond
	launchV2ServerDialTimeout = 1 * time.Second
	// Why 2s: the UnityLockfile can appear before System Events knows the process.
	// One retry is enough; more retries would delay a launch that already succeeded.
	launchFreshFocusRetryDelay = 2 * time.Second
	projectVersionFilePath     = "ProjectSettings/ProjectVersion.txt"
	recoveryDirectoryPath      = "Assets/_Recovery"
	launchTempDirectoryName    = unityprocess.TempDirectoryName
	unityLockfileName          = unityprocess.LockfileName
)

var editorVersionPattern = regexp.MustCompile(`(?m)^m_EditorVersion:\s*(.+)$`)

type launchOptions struct {
	projectPath    string
	restart        bool
	quit           bool
	deleteRecovery bool
	batch          bool
	editorVersion  string
	platform       string
	logFile        string
	maxDepth       int
	// noGraphics is decided by launch, not parsed: a batch launch with no X display on Linux gets -nographics.
	noGraphics bool
}

func tryHandleLaunchRequestWithDeps(
	ctx context.Context,
	args []string,
	startPath string,
	globalProjectPath string,
	stdout io.Writer,
	stderr io.Writer,
	deps launchDeps,
) (bool, int) {
	if len(args) == 0 || args[0] != clicore.LaunchCommandName {
		return false, 0
	}
	if clicore.ContainsHelpRequest(args[1:]) {
		printLaunchHelp(stdout)
		return true, 0
	}

	options, err := parseLaunchOptions(args[1:], globalProjectPath)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{Command: clicore.LaunchCommandName})
		return true, 1
	}

	exitCode := runLaunchWithDeps(ctx, options, startPath, stdout, stderr, deps)
	return true, exitCode
}

func parseLaunchOptions(args []string, globalProjectPath string) (launchOptions, error) {
	options := launchOptions{
		projectPath: globalProjectPath,
		maxDepth:    project.DefaultProjectSearchDepth,
	}

	for index := 0; index < len(args); index++ {
		nextIndex, err := applyLaunchOption(&options, args, index)
		if err != nil {
			return launchOptions{}, err
		}
		index = nextIndex
	}

	return options, nil
}

func runLaunchWithDeps(ctx context.Context, options launchOptions, startPath string, stdout io.Writer, stderr io.Writer, deps launchDeps) int {
	writeLaunchProjectSearch(stdout, options, startPath)

	projectRoot, err := resolveLaunchProjectRoot(startPath, options)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{Command: clicore.LaunchCommandName})
		return 1
	}

	foundProcess, lookupErr := launchRunningProcessLookup(options, deps)(ctx, projectRoot)
	// Why before everything else: nothing of a project that a build may be using can be deleted, the recovery folder
	// included.
	if refusal := launchForeignBatchEditorRefusal(lookupErr); refusal != nil {
		clierrors.WriteClassifiedError(stderr, refusal, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return 1
	}
	if !deleteLaunchRecoveryIfRequested(options, projectRoot, stderr) {
		return 1
	}
	v2Project, _ := detectV2DispatcherProject(projectRoot)
	// Capture before kill (-r) or start so session-id generation compare sees the prior generation.
	previousV2ServerSessionID := ""
	if v2Project.IsV2 {
		previousV2ServerSessionID = readPreviousV2ServerSessionID(projectRoot)
	}

	runningProcess, handled, code := resolveLaunchRunningProcess(ctx, options, projectRoot, foundProcess, lookupErr, stdout, stderr, deps)
	if handled {
		return code
	}

	if launchStartsEditor(options, runningProcess) {
		if err := prepareLaunchLogFile(options.logFile); err != nil {
			clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
			return 1
		}
	}

	var previousPid *int
	var previousStop launchStopMethod
	if runningProcess != nil {
		stopMethod, handled, code := handleExistingLaunchProcess(ctx, options, projectRoot, runningProcess, v2Project.IsV2, stdout, stderr, deps)
		if handled {
			return code
		}
		previousPid = &runningProcess.Pid
		previousStop = stopMethod
	}

	// From here on no Editor of this project runs, so a copy one forked is a leftover.
	if err := stopForkedEditorCopies(ctx, projectRoot, deps); err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return 1
	}

	if options.quit {
		return writeLaunchQuitResponse(stdout, stderr, projectRoot, previousPid, previousStop)
	}

	return startUnityAndWaitForReadiness(ctx, options, projectRoot, runningProcess, previousStop, v2Project.IsV2, previousV2ServerSessionID, stdout, stderr, deps)
}

func writeLaunchProjectSearch(stdout io.Writer, options launchOptions, startPath string) {
	if options.projectPath != "" {
		return
	}
	depthInfo := strconv.Itoa(options.maxDepth)
	if options.maxDepth == -1 {
		depthInfo = "unlimited"
	}
	clicore.WriteFormat(stdout, "Searching for Unity project under %s (max-depth: %s)...\n\n", startPath, depthInfo)
}

func deleteLaunchRecoveryIfRequested(options launchOptions, projectRoot string, stderr io.Writer) bool {
	if !options.deleteRecovery {
		return true
	}
	if err := os.RemoveAll(filepath.Join(projectRoot, recoveryDirectoryPath)); err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return false
	}
	return true
}

// resolveLaunchRunningProcess passes the process lookup's answer on, and ends the launch when the lookup failed.
func resolveLaunchRunningProcess(
	ctx context.Context,
	options launchOptions,
	projectRoot string,
	runningProcess *unityprocess.UnityProcess,
	err error,
	stdout io.Writer,
	stderr io.Writer,
	deps launchDeps,
) (*unityprocess.UnityProcess, bool, int) {
	if err == nil {
		return runningProcess, false, 0
	}
	// Sandboxes can block the process scan (e.g. /bin/ps). A responding project IPC
	// proves Unity is running, so plain launch must not fail on the scan alone.
	// Restart and quit still fail because they need a process id to kill.
	if !options.restart && !options.quit {
		if answers, readiness := probeProjectIpcAnswers(ctx, projectRoot, deps); answers {
			if options.logFile != "" {
				clierrors.WriteClassifiedError(stderr, launchLogFileNeedsProcessScanError(options.logFile, err), clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
				return nil, true, 1
			}
			return nil, true, writeDetectionFallbackLaunchReadyResponse(stdout, stderr, projectRoot, err, readiness)
		}
	}
	clierrors.WriteClassifiedError(stderr, launchStopLookupError(err), clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
	return nil, true, 1
}

// launchRunningProcessLookup picks the lookup that decides whether this project's Editor runs. Quit uses the
// definitive one, because reading "no Editor" while one may be this project's would report a quit that stopped
// nothing, and no one could notice. Plain launch and restart keep the ordinary one: when the unidentified Editor
// is this project's, Unity itself refuses to open the project a second time, while failing whenever an unrelated
// Editor's project is unknown would make them unusable beside it.
func launchRunningProcessLookup(
	options launchOptions,
	deps launchDeps,
) func(context.Context, string) (*unityprocess.UnityProcess, error) {
	if options.quit {
		return deps.findRunningUnityProcessDefinitively
	}
	return deps.findRunningUnityProcess
}

func handleExistingLaunchProcess(
	ctx context.Context,
	options launchOptions,
	projectRoot string,
	runningProcess *unityprocess.UnityProcess,
	isV2 bool,
	stdout io.Writer,
	stderr io.Writer,
	deps launchDeps,
) (launchStopMethod, bool, int) {
	if !options.restart && !options.quit {
		if options.editorVersion != "" {
			clierrors.WriteClassifiedError(stderr, launchEditorVersionRequiresRestartError(options.editorVersion), clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
			return "", true, 1
		}
		if options.logFile != "" {
			clierrors.WriteClassifiedError(stderr, launchLogFileRequiresRestartError(options.logFile), clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
			return "", true, 1
		}
		if options.batch && !runningProcess.Batch {
			clierrors.WriteClassifiedError(stderr, launchBatchRequiresRestartError(), clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
			return "", true, 1
		}
		if isV2 {
			return "", true, waitForExistingV2LaunchReadiness(ctx, projectRoot, runningProcess, options.batch, stdout, stderr, deps)
		}
		return "", true, waitForExistingLaunchReadiness(ctx, projectRoot, runningProcess, options.batch, stdout, stderr, deps)
	}
	stopMethod, err := stopUnityProcess(ctx, projectRoot, runningProcess.Pid, isV2, deps)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return "", true, 1
	}
	return stopMethod, false, 0
}

func waitForExistingLaunchReadiness(
	ctx context.Context,
	projectRoot string,
	runningProcess *unityprocess.UnityProcess,
	batchRequested bool,
	stdout io.Writer,
	stderr io.Writer,
	deps launchDeps,
) int {
	focusExistingLaunchProcess(ctx, projectRoot, runningProcess, deps)
	spinner := ui.NewLaunchSpinner(stdout, stderr)
	defer spinner.Stop()
	writeLaunchReadinessWait(stdout, spinner)
	readiness, err := waitForLaunchReadinessWatchingStall(ctx, projectRoot, false, runningProcess.Batch,
		launchWatchedEditor{pid: runningProcess.Pid, logFile: runningProcess.LogFile}, spinner.Notice, deps)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return 1
	}
	spinner.Stop()
	message := existingLaunchReadyMessage(runningProcess.Batch, batchRequested, readiness)
	return writeExistingLaunchReadyResponse(stdout, stderr, projectRoot, runningProcess.Pid, message, readiness, runningProcess.NoGraphics)
}

func startUnityAndWaitForReadiness(
	ctx context.Context,
	options launchOptions,
	projectRoot string,
	runningProcess *unityprocess.UnityProcess,
	previousStop launchStopMethod,
	isV2 bool,
	previousV2ServerSessionID string,
	stdout io.Writer,
	stderr io.Writer,
	deps launchDeps,
) int {
	cleanupResult, err := cleanStaleUnityTemp(ctx, projectRoot, deps)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return 1
	}
	if cleanupResult.lockfileRemoved {
		writeStaleUnityTempCleanupMessage(stdout, projectRoot, cleanupResult.leftoverError == nil)
	}
	if cleanupResult.leftoverError != nil {
		writeStaleUnityTempLeftoverWarning(stderr, cleanupResult.leftoverError)
	}

	unityVersion, err := resolveLaunchEditorVersion(projectRoot, options)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return 1
	}

	unityPath, err := deps.resolveUnityExecutablePath(unityVersion)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return 1
	}

	spinner := ui.NewLaunchSpinner(stdout, stderr)
	defer spinner.Stop()

	clicore.WriteLine(stdout, "Opening Unity...")
	clicore.WriteFormat(stdout, "Project Path: %s\n", projectRoot)
	clicore.WriteFormat(stdout, "Detected Unity version: %s\n", unityVersion)
	if options.logFile != "" {
		clicore.WriteFormat(stdout, "Editor Log: %s\n", options.logFile)
	}
	clicore.WriteLine(stdout, "Unity Hub launch options: none")
	options.noGraphics = launchNeedsNoGraphics(options, deps)
	writeLaunchEditorMode(stdout, options)

	launchStartedAt := deps.now()
	command := newUnityLaunchCommand(unityPath, buildUnityLaunchArgs(projectRoot, options))
	if err := command.Start(); err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return 1
	}
	currentPid := command.Process.Pid
	if err := command.Process.Release(); err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return 1
	}
	if isV2 {
		return waitForV2ProjectOpened(ctx, projectRoot, options.restart, options.noGraphics, runningProcess, previousStop, currentPid, stdout, stderr, launchStartedAt, previousV2ServerSessionID, spinner, deps)
	}
	if err := deps.waitForUnityStartupMarker(ctx, unityLockfilePath(projectRoot), launchLockfilePoll, launchLockfileTimeout); err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return 1
	}
	// Why skipped for batch: a batch Editor has no window to bring forward, so focusing it only
	// activates the app. The V2 path returns earlier and still focuses, because its server start depends on it.
	if !options.batch {
		logLaunchFreshFocusWithDeps(ctx, projectRoot, currentPid, deps)
	}
	writeLaunchReadinessWait(stdout, spinner)
	readiness, err := waitForLaunchReadinessWatchingStall(ctx, projectRoot, options.restart, options.batch,
		launchWatchedEditor{pid: currentPid, logFile: options.logFile, startedHere: true}, spinner.Notice, deps)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
		return 1
	}
	spinner.Stop()
	var previousPid *int
	if runningProcess != nil {
		previousPid = &runningProcess.Pid
	}
	return writeLaunchedReadyResponse(stdout, stderr, projectRoot, previousPid, previousStop, currentPid, readiness, options.noGraphics)
}

// uloopLaunchMarkerArg tells an Editor started by uloop launch apart from one started by
// Unity Hub or by hand when several Unity processes are running. Unity ignores arguments it
// does not know, so the marker only shows up in the process command line and Editor.log.
const uloopLaunchMarkerArg = unityprocess.LaunchMarkerArg

func buildUnityLaunchArgs(projectRoot string, options launchOptions) []string {
	launchArgs := []string{"-projectPath", projectRoot}
	if options.platform != "" {
		launchArgs = append(launchArgs, "-buildTarget", options.platform)
	}
	if options.logFile != "" {
		launchArgs = append(launchArgs, "-logFile", options.logFile)
	}
	// Why -batchmode alone and not -nographics: it leaves the graphics device, which screenshot and
	// recording tools need, while the Editor still runs without a window. The exception is Linux with no X
	// display, where an Editor with graphics exits at startup, so -nographics is the only way it runs.
	// Why -ignorecompilererrors for batch only: a batch Editor aborts startup when scripts do not compile,
	// so without it the caller could never reach the Editor to see and fix the errors. A GUI Editor ignores
	// the switch and shows the Safe Mode prompt instead, which launch answers on its own.
	if options.batch {
		launchArgs = append(launchArgs, "-batchmode", "-ignorecompilererrors")
	}
	if options.batch && options.noGraphics {
		launchArgs = append(launchArgs, "-nographics")
	}
	launchArgs = append(launchArgs, uloopLaunchMarkerArg)
	return launchArgs
}

func newUnityLaunchCommand(unityPath string, launchArgs []string) *exec.Cmd {
	command := newPlatformUnityLaunchCommand(unityPath, launchArgs)
	command.Env = append(os.Environ(), "MSYS_NO_PATHCONV=1")
	configureDetachedUnityLaunchCommand(command)
	return command
}

// A stale lockfile only proves no Unity process is currently running for this project;
// it cannot distinguish a crash from a normal shutdown that left cleanup incomplete, so
// the message must not assert a crash happened.
func writeStaleUnityTempCleanupMessage(stdout io.Writer, projectRoot string, tempDirectoryFullyDeleted bool) {
	clicore.WriteFormat(stdout, "Stale UnityLockfile found (no active Unity process): %s\n", unityLockfilePath(projectRoot))
	clicore.WriteLine(stdout, "Cleaning Temp directory and continuing launch.")
	if tempDirectoryFullyDeleted {
		clicore.WriteLine(stdout, "Deleted Temp directory.")
	}
	clicore.WriteLine(stdout, "Deleted UnityLockfile.")
	clicore.WriteLine(stdout, "")
}

func waitForUnityProcessExit(ctx context.Context, projectRoot string, pid int, pollInterval time.Duration, timeout time.Duration) error {
	return waitForUnityProcessExitWithDeps(ctx, projectRoot, pid, pollInterval, timeout, defaultLaunchDeps())
}

func waitForUnityProcessExitWithDeps(ctx context.Context, projectRoot string, pid int, pollInterval time.Duration, timeout time.Duration, deps launchDeps) error {
	timeoutContext, cancel := context.WithTimeout(ctx, timeout)
	defer cancel()
	timeoutError := func() error {
		if ctx.Err() != nil {
			return ctx.Err()
		}
		return launchProcessExitTimeoutError{
			projectRoot: projectRoot,
			pid:         pid,
			timeout:     timeout,
		}
	}

	ticker := time.NewTicker(pollInterval)
	defer ticker.Stop()

	for {
		runningProcess, err := deps.findRunningUnityProcess(timeoutContext, projectRoot)
		// Why no failure: the batch Editor of another tool is not the one that was stopped. Starting an Editor beside it
		// is prevented by the lockfile it holds.
		if errors.As(err, &unityprocess.ForeignBatchEditorError{}) {
			runningProcess, err = nil, nil
		}
		if err != nil {
			if timeoutContext.Err() != nil {
				return timeoutError()
			}
			return err
		}
		// Why the pid check too: on macOS the scan skips a process whose arguments it cannot read, which an
		// exiting Editor turns into before it is gone, and a launch right after would then meet the old Editor.
		if (runningProcess == nil || runningProcess.Pid != pid) && !deps.isProcessAlive(pid) {
			return nil
		}

		select {
		case <-timeoutContext.Done():
			return timeoutError()
		case <-ticker.C:
		}
	}
}

func waitForUnityStartupMarkerOrTimeout(ctx context.Context, lockfilePath string, pollInterval time.Duration, timeout time.Duration) error {
	timeoutContext, cancel := context.WithTimeout(ctx, timeout)
	defer cancel()

	ticker := time.NewTicker(pollInterval)
	defer ticker.Stop()

	for {
		if _, err := os.Stat(lockfilePath); err == nil {
			return nil
		} else if !os.IsNotExist(err) {
			return err
		}

		select {
		case <-timeoutContext.Done():
			if ctx.Err() != nil {
				return ctx.Err()
			}
			return nil
		case <-ticker.C:
		}
	}
}

func unityLockfilePath(projectRoot string) string {
	return unityprocess.LockfilePath(projectRoot)
}

func resolveLaunchProjectRoot(startPath string, options launchOptions) (string, error) {
	if options.projectPath != "" {
		return project.ResolveExplicitProjectRoot(options.projectPath)
	}
	return project.FindUnityProjectRootWithin(startPath, options.maxDepth)
}
