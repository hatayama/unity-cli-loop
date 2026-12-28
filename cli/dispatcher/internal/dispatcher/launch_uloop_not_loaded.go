package dispatcher

import (
	"cmp"
	"errors"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorlog"
)

const (
	errorCodeUloopNotLoaded = "ULOOP_NOT_LOADED"

	// launchUloopMissingSettle is how long uloop's code must be missing from a loaded project before launch stops waiting.
	// Why not at once: code that runs when the project opens can ask for one more compile, which can still bring uloop.
	launchUloopMissingSettle = 10 * time.Second
	// launchUloopMissingAfterFocusSettle is the same for an Editor with a window that was running before. Launch has just
	// brought it to the front, and Unity then looks for changed files before it asks for a compile.
	launchUloopMissingAfterFocusSettle = 30 * time.Second

	// uloopServerAssemblyName is the assembly of the package that starts the uloop server.
	uloopServerAssemblyName = "UnityCLILoop.CompositionRoot.Editor"

	// launchShownCompileErrors keeps the answer short: errors of one cause come in dozens, and the log has all of them.
	launchShownCompileErrors = 5
	projectAssetsPrefix      = "Assets"
)

// uloopLoadWatch finds out during a launch wait that the Editor opened the project without uloop's code. Its server then
// cannot come up before the project changes.
type uloopLoadWatch struct {
	projectRoot string
	batch       bool
	// windowStaysBehind is whether launch cannot bring the Editor's window to the front.
	windowStaysBehind bool
	// logPath returns the log of the watched Editor, empty when it is not known. It moves when another Editor starts.
	logPath func() string
	// editorStartedAt is when the watched Editor started.
	editorStartedAt time.Time
	// settle is how long uloop must be missing before the watch gives up.
	settle time.Duration
	now    func() time.Time
	// missingSince is the first of the latest looks that all found uloop missing, zero when the last one did not.
	missingSince time.Time
}

func newUloopLoadWatch(projectRoot string, editor launchWatchedEditor, batch bool, deps launchDeps) *uloopLoadWatch {
	settle := launchUloopMissingSettle
	if !editor.startedHere && !batch {
		settle = launchUloopMissingAfterFocusSettle
	}
	return &uloopLoadWatch{
		projectRoot:       projectRoot,
		batch:             batch,
		windowStaysBehind: !deps.canFocusUnity,
		logPath:           func() string { return launchEditorLogPath(projectRoot, editor) },
		editorStartedAt:   editor.startedAt,
		settle:            settle,
		now:               deps.now,
	}
}

// look takes what the wait has just seen of the Editor. It returns launchUloopNotLoadedError once uloop has been missing
// for the settle time, and nil while it can still come up.
func (watch *uloopLoadWatch) look(reading launchStallReading) error {
	logPath := watch.logPath()
	progress, isMissing := watch.findMissingUloop(reading, logPath)
	if !isMissing {
		watch.missingSince = time.Time{}
		return nil
	}
	now := watch.now()
	if watch.missingSince.IsZero() {
		watch.missingSince = now
	}
	if now.Sub(watch.missingSince) < watch.settle {
		return nil
	}
	return launchUloopNotLoadedError{
		projectRoot:       watch.projectRoot,
		batch:             watch.batch,
		windowStaysBehind: watch.windowStaysBehind,
		compileErrors:     progress.CompileErrors,
		inSafeMode:        progress.InSafeMode,
		packageMissing:    projectLacksUloopPackage(watch.projectRoot),
		editorLogPath:     logPath,
	}
}

// findMissingUloop reports whether the Editor is done with opening the project and uloop's code is not in it.
func (watch *uloopLoadWatch) findMissingUloop(reading launchStallReading, logPath string) (editorlog.Progress, bool) {
	// Why the log must be known at this look: that is so only while the server does not answer, and a server that answers
	// shows that uloop is loaded, whatever later compiles left on disk.
	if !reading.editorLogKnown || logPath == "" || watch.isLogOfAnEarlierSession(logPath) {
		return editorlog.Progress{}, false
	}
	progress, err := editorlog.ReadProgress(logPath)
	if err != nil || !progress.ProjectLoaded || progress.Compiling {
		return editorlog.Progress{}, false
	}
	return progress, progress.InSafeMode || isUloopServerAssemblyMissing(watch.projectRoot)
}

// isLogOfAnEarlierSession reports whether the log was last written before the Editor started. The one of the session
// before stays in place until the new Editor opens its own, and it can tell of errors that are repaired by now.
func (watch *uloopLoadWatch) isLogOfAnEarlierSession(logPath string) bool {
	info, err := os.Stat(logPath)
	return err != nil || info.ModTime().Before(watch.editorStartedAt)
}

// isUloopServerAssemblyMissing looks for the compiled code of the uloop server. Unity deletes it when it, or code it
// needs, does not compile, and keeps it when only other code of the project does not.
func isUloopServerAssemblyMissing(projectRoot string) bool {
	_, err := os.Stat(filepath.Join(projectRoot, "Library", "ScriptAssemblies", uloopServerAssemblyName+".dll"))
	return errors.Is(err, os.ErrNotExist)
}

// projectLacksUloopPackage reports whether Unity's list of the packages it resolved is there and does not name uloop's.
func projectLacksUloopPackage(projectRoot string) bool {
	lockPath := filepath.Join(projectRoot, filepath.FromSlash(dispatcherPackagesLockRelativePath))
	// Why the file is checked on its own: a project can turn the list off, and its absence says nothing then.
	if _, err := os.Stat(lockPath); err != nil {
		return false
	}
	_, found, err := dispatcherPackageLockEntryForProject(projectRoot)
	return err == nil && !found
}

// launchUloopNotLoadedError reports that Unity runs and has opened the project, but without uloop's code, so launch
// stopped waiting for a server that cannot come up.
type launchUloopNotLoadedError struct {
	projectRoot string
	// batch is whether the Editor runs without a window.
	batch bool
	// compileErrors are the errors of Unity's last script compile, empty when it had none.
	compileErrors []string
	// inSafeMode is whether Unity is in Safe Mode.
	inSafeMode bool
	// packageMissing is whether the project does not contain the uloop package at all.
	packageMissing bool
	// windowStaysBehind is whether uloop cannot bring a window to the front on this operating system.
	windowStaysBehind bool
	editorLogPath     string
	// safeModePromptIgnored is whether launch pressed Ignore on Unity's Safe Mode prompt before.
	safeModePromptIgnored bool
}

func (err launchUloopNotLoadedError) Error() string {
	switch {
	case err.packageMissing && err.inSafeMode:
		return "The project does not contain the uloop package, and Unity is in Safe Mode because of compile errors."
	case err.packageMissing:
		return "Unity opened the project, but it does not contain the uloop package, so no uloop command can work in it."
	case err.inSafeMode:
		return "Unity is in Safe Mode because of compile errors, and it does not load uloop there."
	case len(err.compileErrors) > 0:
		return "Unity opened the project without uloop, because of compile errors."
	default:
		return "Unity opened the project without uloop, and its log names no compile error."
	}
}

func (err launchUloopNotLoadedError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	return clierrors.CLIError{
		ErrorCode:   errorCodeUloopNotLoaded,
		Phase:       clierrors.ErrorPhaseConnection,
		Message:     err.Error(),
		Retryable:   false,
		SafeToRetry: true,
		ProjectRoot: cmp.Or(context.ProjectRoot, err.projectRoot),
		Command:     context.Command,
		NextActions: err.nextActions(),
		Details:     err.details(),
	}
}

// nextActions names the repair and how the running Editor gets to know it. Unity looks for changed files when its window
// comes to the front, and there is no server yet that could ask it to.
func (err launchUloopNotLoadedError) nextActions() []string {
	actions := err.repairActions()
	if err.batch {
		return append(actions,
			"Then run `uloop launch --restart --batch`: an Editor without a window does not notice the change by itself.")
	}
	if err.windowStaysBehind {
		return append(actions, "Then run `uloop launch --restart`, which discards unsaved scene changes: Unity looks for "+
			"changed files when its window comes to the front, and uloop cannot bring it there on this operating system.")
	}
	return append(actions,
		"Then run `uloop launch`: it brings Unity to the front, which makes Unity look for changed files.",
		err.restartAction())
}

// restartAction is the way out for an Editor that did not look for changed files, as one whose window was in front all
// the time.
func (err launchUloopNotLoadedError) restartAction() string {
	if err.inSafeMode {
		return "If that launch still shows errors you fixed, or to open the project with its errors, run `uloop launch --restart`: " +
			"uloop then works unless code it needs has an error."
	}
	return "If that launch still shows what you repaired, Unity did not look: run `uloop launch --restart`, which discards " +
		"unsaved scene changes."
}

// repairActions names what has to change in the project. Why the errors of a project without the package count only in
// Safe Mode: outside of it Unity loads the package next to code that does not compile, unless uloop needs that code.
func (err launchUloopNotLoadedError) repairActions() []string {
	install := "Run `uloop package install` to add the package to the project."
	switch {
	case err.packageMissing && err.inSafeMode:
		return []string{install, err.errorRepairAction()}
	case err.packageMissing:
		return []string{install}
	default:
		return []string{err.errorRepairAction()}
	}
}

func (err launchUloopNotLoadedError) errorRepairAction() string {
	if len(err.compileErrors) > 0 {
		return "Fix the errors in Details.CompileErrors. For a file under Library/PackageCache, choose another version of " +
			"that package in Packages/manifest.json; Unity throws edits there away."
	}
	return "Read Details.EditorLog for why Unity did not load uloop's code."
}

func (err launchUloopNotLoadedError) details() map[string]any {
	details := map[string]any{"EditorLog": err.editorLogPath}
	if len(err.compileErrors) > 0 {
		details["CompileErrorCount"] = len(err.compileErrors)
		details["CompileErrors"] = err.firstCompileErrors()
	}
	// Why only when true: every launch that pressed nothing leaves it out.
	if err.safeModePromptIgnored {
		details["SafeModePromptIgnored"] = true
	}
	return details
}

// firstCompileErrors returns the errors to show. Why those in code in Assets come last: uloop needs only packages, so
// such an error is hardly what keeps it from loading, and many of them would hide the one that does.
func (err launchUloopNotLoadedError) firstCompileErrors() []string {
	ordered := slices.Clone(err.compileErrors)
	slices.SortStableFunc(ordered, func(left string, right string) int {
		return cmp.Compare(assetsErrorRank(left), assetsErrorRank(right))
	})
	return ordered[:min(len(ordered), launchShownCompileErrors)]
}

func assetsErrorRank(compileError string) int {
	// Why both separators: the compiler writes the path the way the platform does.
	if strings.HasPrefix(compileError, projectAssetsPrefix+"/") || strings.HasPrefix(compileError, projectAssetsPrefix+`\`) {
		return 1
	}
	return 0
}
