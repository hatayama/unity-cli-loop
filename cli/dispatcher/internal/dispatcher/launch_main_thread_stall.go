package dispatcher

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"sync"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicontract"
	"github.com/hatayama/unity-cli-loop/common/project"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	// launchStallWatchInterval is how often the launch wait asks the Editor how long its main thread
	// has been still.
	launchStallWatchInterval = 5 * time.Second
	// launchStallNoticeSeconds is how long the main thread must be still before the wait says so. Why
	// not the five seconds status uses: compiling and importing at startup routinely hold the main
	// thread for longer, and a notice on every launch would teach readers to ignore it.
	launchStallNoticeSeconds = 30.0
	launchStallReadTimeout   = 2 * time.Second
	editorStatusCommandName  = "get-editor-status"
)

// mainThreadStallReader returns how many seconds the Editor's main thread has been still, and false
// when the Editor could not be asked.
type mainThreadStallReader func(ctx context.Context, projectRoot string) (float64, bool)

// startLaunchStallWatch asks the Editor every interval how long its main thread has been still and
// shows notice once that is past launchStallNoticeSeconds. The returned stop ends the watch and
// returns the last reading, 0 when the Editor never answered.
func startLaunchStallWatch(
	ctx context.Context, projectRoot string, read mainThreadStallReader, interval time.Duration, notice func(string),
) func() float64 {
	watchContext, cancel := context.WithCancel(ctx)
	var mutex sync.Mutex
	lastStall := 0.0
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
			stall, ok := read(watchContext, projectRoot)
			if !ok {
				continue
			}
			mutex.Lock()
			lastStall = stall
			mutex.Unlock()
			if stall >= launchStallNoticeSeconds {
				notice(launchStallNotice(stall))
			}
		}
	}()
	return func() float64 {
		cancel()
		<-done
		mutex.Lock()
		defer mutex.Unlock()
		return lastStall
	}
}

func launchStallNotice(stallSeconds float64) string {
	return fmt.Sprintf("Unity's main thread has not run for %ds. A dialog, a long import, or startup code in the "+
		"project or a package is holding it; uloop launch keeps waiting until its %d-minute timeout. "+
		"Run uloop status in another shell for details.",
		int(stallSeconds), int(launchReadinessTimeout.Minutes()))
}

// waitForLaunchReadinessWatchingStall is waitForLaunchReadinessWithDeps that also watches the Editor's
// main thread while it waits: it shows notice while that thread is still, and a startup timeout
// carries the last reading.
func waitForLaunchReadinessWatchingStall(
	ctx context.Context, projectRoot string, restart bool, batch bool, notice func(string), deps launchDeps,
) (launchReadiness, error) {
	stop := startLaunchStallWatch(ctx, projectRoot, deps.readMainThreadStall, deps.launchStallWatchInterval, notice)
	readiness, err := waitForLaunchReadinessWithDeps(ctx, projectRoot, restart, batch, deps)
	lastStall := stop()
	var startupErr launchStartupTimeoutError
	if errors.As(err, &startupErr) {
		startupErr.mainThreadStallSeconds = lastStall
		return readiness, startupErr
	}
	return readiness, err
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
