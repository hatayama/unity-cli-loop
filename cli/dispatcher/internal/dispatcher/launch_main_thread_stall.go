package dispatcher

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"path/filepath"
	"sync"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicontract"
	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/project"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

const (
	// launchStallWatchInterval is how often the launch wait asks the Editor how long its main thread
	// has been still.
	launchStallWatchInterval = 5 * time.Second
	// launchStallNoticeSeconds is how long the main thread must be still before the wait says so. Why
	// not the five seconds status uses: compiling and importing at startup routinely hold the main
	// thread for longer, and a notice on every launch would teach readers to ignore it.
	launchStallNoticeSeconds = 30.0
	// launchLogSilenceNoticeSeconds is how long the Editor log must stay silent, while the server cannot be
	// asked yet, before the wait says so. Why longer than the main thread notice: the log is quiet for
	// stretches of a normal start too, such as a long single import.
	launchLogSilenceNoticeSeconds = 60.0
	launchStallReadTimeout        = 2 * time.Second
	editorStatusCommandName       = "get-editor-status"
)

// mainThreadStallReader returns how many seconds the Editor's main thread has been still, and false
// when the Editor could not be asked.
type mainThreadStallReader func(ctx context.Context, projectRoot string) (float64, bool)

// editorLogReader returns what the Editor log shows now, and false when there is no log to read.
type editorLogReader func() (unityprocess.EditorLogActivity, bool)

// launchStallReading is the last thing the watch saw. editorLogKnown is true only when the Editor could
// not be asked at that look, so the log was the only sign left.
type launchStallReading struct {
	mainThreadStallSeconds float64
	editorLog              unityprocess.EditorLogActivity
	editorLogKnown         bool
}

// launchWatchedEditor is the Editor a launch wait watches.
type launchWatchedEditor struct {
	pid int
	// logFile is the -logFile the Editor was started with, empty for the default log.
	logFile string
	// startedHere is whether this launch started the Editor, so the default log is that Editor's even
	// before it names its project in it.
	startedHere bool
	// startedAt is when the Editor started. A log last written before that is an earlier session's.
	startedAt time.Time
}

// startLaunchStallWatch looks at the Editor every interval and shows notice while it seems stuck: its
// main thread still past launchStallNoticeSeconds, or, while its server cannot be asked yet, its log
// silent past launchLogSilenceNoticeSeconds. endsWait takes every look and returns true once it ended the wait, which
// ends the watch as well. The returned stop ends the watch and returns the last look.
func startLaunchStallWatch(
	ctx context.Context,
	projectRoot string,
	readStall mainThreadStallReader,
	readLog editorLogReader,
	interval time.Duration,
	notice func(string),
	endsWait func(launchStallReading) bool,
) func() launchStallReading {
	watchContext, cancel := context.WithCancel(ctx)
	var mutex sync.Mutex
	last := launchStallReading{}
	done := make(chan struct{})
	go func() {
		defer close(done)
		ticker := time.NewTicker(interval)
		defer ticker.Stop()
		for {
			select {
			case <-watchContext.Done():
				return
			case <-ticker.C:
			}
			reading, message := lookAtLaunchingEditor(watchContext, projectRoot, readStall, readLog)
			mutex.Lock()
			last = reading
			mutex.Unlock()
			if endsWait(reading) {
				return
			}
			if message != "" {
				notice(message)
			}
		}
	}()
	return func() launchStallReading {
		cancel()
		<-done
		mutex.Lock()
		defer mutex.Unlock()
		return last
	}
}

// lookAtLaunchingEditor takes one look and returns what it saw and the notice to show, if any.
func lookAtLaunchingEditor(
	ctx context.Context, projectRoot string, readStall mainThreadStallReader, readLog editorLogReader,
) (launchStallReading, string) {
	if stall, ok := readStall(ctx, projectRoot); ok {
		reading := launchStallReading{mainThreadStallSeconds: stall}
		if stall >= launchStallNoticeSeconds {
			return reading, launchStallNotice(stall)
		}
		return reading, ""
	}
	activity, ok := readLog()
	if !ok {
		return launchStallReading{}, ""
	}
	reading := launchStallReading{editorLog: activity, editorLogKnown: true}
	if activity.SecondsSinceWrite >= launchLogSilenceNoticeSeconds {
		return reading, launchLogSilenceNotice(activity)
	}
	return reading, ""
}

func launchStallNotice(stallSeconds float64) string {
	return fmt.Sprintf("Unity's main thread has not run for %ds. A dialog, a long import, or startup code in the "+
		"project or a package is holding it; uloop launch keeps waiting until its %d-minute timeout. "+
		"Run uloop status in another shell for details.",
		int(stallSeconds), int(launchReadinessTimeout.Minutes()))
}

func launchLogSilenceNotice(activity unityprocess.EditorLogActivity) string {
	return fmt.Sprintf("The uloop server is not up yet, and Unity has not written to its Editor log for %ds "+
		"(last line: %q). Unity may be waiting before it loads C#, for example on a package registry it cannot "+
		"reach; uloop launch keeps waiting until its %d-minute timeout.",
		int(activity.SecondsSinceWrite), activity.LastLine, int(launchReadinessTimeout.Minutes()))
}

// waitForLaunchReadinessWatchingStall is waitForLaunchReadinessWithDeps that also watches editor while it
// waits: it shows notice while editor seems stuck, a startup timeout carries the last look, and the error of an
// editor that ended names its log. The wait ends with launchUloopNotLoadedError when editor opened the project without
// uloop's code.
func waitForLaunchReadinessWatchingStall(
	ctx context.Context,
	projectRoot string,
	restart bool,
	batch bool,
	editor launchWatchedEditor,
	notice func(string),
	deps launchDeps,
) (launchReadiness, error) {
	readLog := func() (unityprocess.EditorLogActivity, bool) {
		return unityprocess.ReadEditorLogActivity(projectRoot, launchEditorLogPath(projectRoot, editor), deps.now())
	}
	waitContext, endWait := context.WithCancelCause(ctx)
	defer endWait(nil)
	uloopWatch := newUloopLoadWatch(projectRoot, editor, batch, deps.now)
	endsWait := func(look launchStallReading) bool {
		reason := uloopWatch.look(look)
		if reason != nil {
			endWait(reason)
		}
		return reason != nil
	}
	stop := startLaunchStallWatch(ctx, projectRoot, deps.readMainThreadStall, readLog, deps.launchStallWatchInterval, notice, endsWait)
	if editor.startedHere {
		deps.findAwaitedEditor = startedEditorLookup(editor.pid, deps)
	}
	readiness, err := waitForLaunchReadinessWithDeps(waitContext, projectRoot, restart, batch, deps)
	last := stop()
	var notLoaded launchUloopNotLoadedError
	// Why only for a cancelled wait: any other end came with an answer of its own just before the watch gave up.
	if errors.Is(err, context.Canceled) && errors.As(context.Cause(waitContext), &notLoaded) {
		notLoaded.safeModePromptIgnored = readiness.safeModePromptIgnored
		return readiness, notLoaded
	}
	var startupErr launchStartupTimeoutError
	if errors.As(err, &startupErr) {
		startupErr.lastLook = last
		startupErr.unityPid = editor.pid
		return readiness, startupErr
	}
	var endedErr clierrors.UnityNotRunningError
	if errors.As(err, &endedErr) {
		return readiness, withEndedEditorLog(endedErr, projectRoot, editor)
	}
	return readiness, err
}

// startedEditorLookup is the awaited-Editor lookup for the Editor launch started as pid. While pid is alive it never
// answers that no Editor runs. Why the lookup alone is not enough: on macOS the Editor starts through a shell that then
// becomes Unity, and until it has, the process carries the shell's arguments, so the lookup does not list it.
func startedEditorLookup(pid int, deps launchDeps) clicore.EditorLookup {
	findListedEditor := deps.findAwaitedEditor
	return func(ctx context.Context, projectRoot string) (*unityprocess.UnityProcess, error) {
		process, err := findListedEditor(ctx, projectRoot)
		if err != nil || process != nil || !deps.isProcessAlive(pid) {
			return process, err
		}
		return &unityprocess.UnityProcess{Pid: pid}, nil
	}
}

// launchEditorLogPath returns the log editor writes to, or an empty string when uloop cannot tell.
func launchEditorLogPath(projectRoot string, editor launchWatchedEditor) string {
	if editor.logFile != "" {
		// Why not a relative one: it counts from the directory another program started the Editor in.
		if !filepath.IsAbs(editor.logFile) {
			return ""
		}
		return editor.logFile
	}
	if editor.startedHere {
		return unityprocess.StartedEditorLogPath(projectRoot, editor.startedAt)
	}
	return unityprocess.EditorLogPathSince(projectRoot, editor.startedAt)
}

// readEditorMainThreadStall asks the Editor's get-editor-status, which it answers off the main thread,
// how long the main thread has been still.
func readEditorMainThreadStall(ctx context.Context, projectRoot string) (float64, bool) {
	connection, err := project.ResolveConnection(projectRoot, projectRoot)
	if err != nil {
		return 0, false
	}
	readContext, cancel := context.WithTimeout(ctx, launchStallReadTimeout)
	defer cancel()
	raw, err := unityipc.NewClient(connection, clicontract.ProjectRunnerVersion()).Send(
		readContext, editorStatusCommandName, map[string]any{})
	if err != nil {
		return 0, false
	}
	var response struct {
		SecondsSinceLastMainThreadTick *float64 `json:"SecondsSinceLastMainThreadTick"`
	}
	if err := json.Unmarshal(raw, &response); err != nil || response.SecondsSinceLastMainThreadTick == nil {
		return 0, false
	}
	return *response.SecondsSinceLastMainThreadTick, true
}

// readEditorCompileErrorCount asks the Editor's get-editor-status how many C# compile errors it has. An older
// package without the field, or an Editor that does not answer, reads as 0.
func readEditorCompileErrorCount(ctx context.Context, projectRoot string) int {
	connection, err := project.ResolveConnection(projectRoot, projectRoot)
	if err != nil {
		return 0
	}
	readContext, cancel := context.WithTimeout(ctx, launchStallReadTimeout)
	defer cancel()
	raw, err := unityipc.NewClient(connection, clicontract.ProjectRunnerVersion()).Send(
		readContext, editorStatusCommandName, map[string]any{})
	if err != nil {
		return 0
	}
	var response struct {
		CompileErrorCount int `json:"CompileErrorCount"`
	}
	if json.Unmarshal(raw, &response) != nil || response.CompileErrorCount < 0 {
		return 0
	}
	return response.CompileErrorCount
}
