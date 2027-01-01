package clicore

import (
	"context"
	"errors"
	"fmt"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicontract"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/product"
	"github.com/hatayama/unity-cli-loop/common/project"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

const (
	ToolReadinessTimeout      = 180 * time.Second
	ToolReadinessPoll         = 1 * time.Second
	ToolReadinessProbeTimeout = 5 * time.Second
	toolReadinessProbeCount   = 3

	DomainReloadWaitParam = "WaitForDomainReload"
)

const executeDynamicCodeReadinessProbe = `return "` + product.DisplayName + ` dynamic code prewarm";`

// EditorLookup finds the running Editor of the project at a root, nil when none runs.
type EditorLookup = func(ctx context.Context, projectRoot string) (*unityprocess.UnityProcess, error)

type toolReadinessDeps struct {
	findRunningUnityProcess    EditorLookup
	probeToolReadinessSequence func(context.Context, string) error
	// now is the clock the Unity exit watch and the dialog lookout space their looks with; nil uses
	// time.Now.
	now func() time.Time
	// findDialogs is the caller's look for a dialog that holds the Editor; nil never looks.
	findDialogs DialogFinder
	// lookSchedule is when the wait calls findDialogs.
	lookSchedule DialogLookSchedule
	// poll is the time between two probe sequences; zero uses ToolReadinessPoll.
	poll time.Duration
}

// WaitForToolReadiness waits up to ToolReadinessTimeout for the Editor to answer tool requests. With
// findDialogs, it stops early with ToolReadinessBlockedByDialogError when a dialog holds the Editor,
// looking on DefaultDialogLookSchedule. It also stops early, with DynamicCodeUnavailableError, when the
// Editor answers but keeps failing to run C#.
func WaitForToolReadiness(ctx context.Context, projectRoot string, findDialogs DialogFinder) error {
	return WaitForToolReadinessWithTimeout(ctx, projectRoot, ToolReadinessTimeout, findDialogs, DefaultDialogLookSchedule(),
		unityprocess.FindAnyRunningUnityProcessDefinitively)
}

// WaitForToolReadinessWithTimeout is WaitForToolReadiness with its own timeout and dialog look schedule. The wait ends
// early when findEditor keeps answering that no Editor runs, so findEditor must answer nil only when that is certain.
func WaitForToolReadinessWithTimeout(
	ctx context.Context,
	projectRoot string,
	timeout time.Duration,
	findDialogs DialogFinder,
	lookSchedule DialogLookSchedule,
	findEditor EditorLookup,
) error {
	deps := defaultToolReadinessDeps()
	deps.findRunningUnityProcess = findEditor
	deps.probeToolReadinessSequence = newCatalogCachingReadinessProbe(projectRoot)
	deps.findDialogs = findDialogs
	deps.lookSchedule = lookSchedule
	return waitForToolReadinessWithDeps(ctx, projectRoot, timeout, deps)
}

func defaultToolReadinessDeps() toolReadinessDeps {
	return toolReadinessDeps{
		findRunningUnityProcess:    unityprocess.FindAnyRunningUnityProcessDefinitively,
		probeToolReadinessSequence: ProbeToolReadinessSequence,
	}
}

func waitForToolReadinessWithDeps(ctx context.Context, projectRoot string, timeout time.Duration, deps toolReadinessDeps) error {
	// Why: launch and compile can both recreate Unity's project IPC server; a real
	// tool request proves the user-visible command will not be the cold transport probe.
	timeoutContext, cancel := context.WithTimeout(ctx, timeout)
	defer cancel()

	var lastErr error
	exitWatch := NewUnityExitWatch(projectRoot, resolveProjectEndpointAddress(projectRoot), deps.findRunningUnityProcess, deps.now)
	lookout := NewDialogLookout(deps.findDialogs, deps.lookSchedule, deps.now)
	failureWatch := newDynamicCodeFailureWatch(deps.now)
	poll := deps.poll
	if poll == 0 {
		poll = ToolReadinessPoll
	}
	ticker := time.NewTicker(poll)
	defer ticker.Stop()
	for {
		if err := deps.probeToolReadinessSequence(timeoutContext, projectRoot); err == nil {
			return nil
		} else {
			if IsReadinessCLIUpdateRequiredError(err) {
				return err
			}
			// Why abort: polling cannot outlast a connect the kernel refused permanently, and
			// waiting out the timeout replaces that syscall error with server-not-responding
			// guidance the caller cannot act on.
			if clierrors.IsPermanentConnectError(err) {
				return err
			}
			// Why abort: an Editor that exited cannot become ready, and launch would otherwise wait
			// its whole ten minutes for it.
			if exitErr := exitWatch.Observe(timeoutContext, err); exitErr != nil {
				return exitErr
			}
			// Why before the look: the look takes time in which Unity was not asked.
			lastingErr := failureWatch.Observe(projectRoot, err)
			// Why after the checks above: each of them ends the wait with a more exact answer.
			if dialogErr := lookout.Look(timeoutContext, err); dialogErr != nil {
				return dialogErr
			}
			// Why abort: what keeps failing the same way is not the start, and only the caller can remove the cause. Why
			// not for a caller that gave up: it gets its own cancellation below.
			if lastingErr != nil && ctx.Err() == nil {
				return lastingErr
			}
			lastErr = err
		}

		select {
		case <-timeoutContext.Done():
			return toolReadinessDoneErrorWithDeps(ctx, projectRoot, lastErr, deps)
		case <-ticker.C:
		}
	}
}

func toolReadinessDoneError(ctx context.Context, projectRoot string, cause error) error {
	return toolReadinessDoneErrorWithDeps(ctx, projectRoot, cause, defaultToolReadinessDeps())
}

func toolReadinessDoneErrorWithDeps(ctx context.Context, projectRoot string, cause error, deps toolReadinessDeps) error {
	if err := ctx.Err(); err != nil {
		return err
	}
	processLookupContext, cancel := context.WithTimeout(context.Background(), unityprocess.ProcessListCommandTimeout)
	defer cancel()
	runningProcess, err := deps.findRunningUnityProcess(processLookupContext, projectRoot)
	if err == nil && runningProcess != nil {
		return NewUnityServerNotRespondingError(projectRoot, resolveProjectEndpointAddress(projectRoot), cause, *runningProcess)
	}
	if cause != nil {
		return fmt.Errorf("timed out waiting for Unity tool readiness: %w", cause)
	}
	return fmt.Errorf("timed out waiting for Unity tool readiness")
}

func IsReadinessCLIUpdateRequiredError(err error) bool {
	var rpcErr *unityipc.RPCError
	if !errors.As(err, &rpcErr) || len(rpcErr.Data) == 0 {
		return false
	}

	return clierrors.RPCDataType(rpcErr.Data) == "cli_update_required"
}

func ProbeToolReadinessSequence(ctx context.Context, projectRoot string) error {
	// The tool catalog is read from disk; it can change between poll ticks (Unity writes
	// it during server startup) but not within one probe sequence, so read it once here
	// instead of once per probe.
	return probeToolReadinessSequenceWith(ctx, projectRoot, isExecuteDynamicCodeAvailable(projectRoot))
}

// probeToolReadinessSequenceWith is ProbeToolReadinessSequence with the catalog answer already read.
func probeToolReadinessSequenceWith(ctx context.Context, projectRoot string, executeDynamicCodeAvailable bool) error {
	err := runReadinessProbes(func() error { return probeToolReadiness(ctx, projectRoot, executeDynamicCodeAvailable) })
	if err != nil || executeDynamicCodeAvailable {
		return err
	}
	return probeEditorHasSettled(ctx, projectRoot)
}

// runReadinessProbes returns the first failure of toolReadinessProbeCount probes.
func runReadinessProbes(probe func() error) error {
	for probeIndex := 0; probeIndex < toolReadinessProbeCount; probeIndex++ {
		err := probe()
		var answer dynamicCodeFailedAnswer
		if errors.As(err, &answer) {
			answer.ranBefore = probeIndex > 0
			return answer
		}
		if err != nil {
			return err
		}
	}
	return nil
}

func probeToolReadiness(ctx context.Context, projectRoot string, executeDynamicCodeAvailable bool) error {
	probeContext, cancel := context.WithTimeout(ctx, ToolReadinessProbeTimeout)
	defer cancel()

	connection, err := project.ResolveConnection(projectRoot, projectRoot)
	if err != nil {
		return err
	}

	if !executeDynamicCodeAvailable {
		_, err := unityipc.NewClient(connection, clicontract.ProjectRunnerVersion()).Send(probeContext, "get-version", map[string]any{})
		return err
	}

	response, err := unityipc.NewClient(connection, clicontract.ProjectRunnerVersion()).Send(probeContext, "execute-dynamic-code", executeDynamicCodeReadinessProbeParams())
	if err != nil {
		return err
	}

	return readDynamicCodeAnswer(response)
}

func executeDynamicCodeReadinessProbeParams() map[string]any {
	return map[string]any{
		"Code":                      executeDynamicCodeReadinessProbe,
		"CompileOnly":               false,
		DomainReloadWaitParam:       false,
		"YieldToForegroundRequests": false,
	}
}

func isExecuteDynamicCodeAvailable(projectRoot string) bool {
	return !isExecuteDynamicCodeTurnedOff(projectRoot) && isExecuteDynamicCodeListed(projectRoot)
}

// isExecuteDynamicCodeTurnedOff reads the settings. Why the catalog is not enough: Unity writes it when it loads its
// scripts, so it still lists a tool that was turned off since, which the Editor refuses.
func isExecuteDynamicCodeTurnedOff(projectRoot string) bool {
	return IsToolDisabledByToolSettings(ExecuteDynamicCodeCommandName, LoadDisabledTools(projectRoot))
}

func isExecuteDynamicCodeListed(projectRoot string) bool {
	cache, err := LoadTools(projectRoot)
	if err != nil {
		return true
	}
	_, ok := FindTool(cache, "execute-dynamic-code")
	return ok
}
