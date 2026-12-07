package projectrunner

import (
	"context"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	// dialogWatchStallThresholdSeconds matches editorStatusMainThreadStallThresholdSeconds: uloop
	// status calls a main thread blocked from 5 seconds, so a wait looks for a dialog from then on.
	dialogWatchStallThresholdSeconds = 5
	// dialogWatchInterval keeps the look at Unity's windows, which starts osascript on macOS, to one
	// per 10 seconds however often the wait polls.
	dialogWatchInterval = 10 * time.Second
	// pausePointDialogWatchInterval is the longer interval of the waits that run while a pause point
	// may hold the main thread on purpose, where a look finds no dialog most of the time.
	pausePointDialogWatchInterval = 30 * time.Second
)

// dialogWatchDeps is how a wait reads the Editor for a dialog. A nil probe turns the watch off, so
// only the default dependencies of each wait look; tests that build their own leave it nil.
type dialogWatchDeps struct {
	// probeEditorStatus reads the Editor the way uloop status does: the Editor's own dialog report
	// on Unity 6000.7 and later, otherwise a look at Unity's windows when the main thread stalled.
	probeEditorStatus func(context.Context, unityipc.Connection) (statusReport, error)
	// canPressDialogs is whether uloop press-dialog-button works on this operating system.
	canPressDialogs bool
	now             func() time.Time
	// reportBlockingDialog tells Unity that a dialog holds its main thread while a request of the named
	// command waits, so Unity fails that request if it has not started. Only the pause-point wait uses
	// it, to confirm its --trigger was not run; nil turns that confirmation off.
	reportBlockingDialog func(context.Context, unityipc.Connection, string) error
}

func defaultDialogWatchDeps() dialogWatchDeps {
	return dialogWatchDeps{
		probeEditorStatus:    probeEditorStatusForDialogs,
		canPressDialogs:      defaultDialogInspector().CanPress(),
		now:                  time.Now,
		reportBlockingDialog: sendReportBlockingDialog,
	}
}

// dialogBlockWatch answers, during one wait, whether a modal dialog is holding Unity's main thread.
// It looks only once the main thread has stalled for its threshold, and at most once per interval.
type dialogBlockWatch struct {
	connection            unityipc.Connection
	deps                  dialogWatchDeps
	interval              time.Duration
	stallThresholdSeconds float64
	// newStallLiftsInterval lets a stall that began after the last look be looked behind within the
	// interval. Only for a watch fed the time since the main thread last ran, as heartbeats report it:
	// a stall shorter than the time since the last look then means the main thread ran in between.
	newStallLiftsInterval bool
	probed                bool
	lastProbeAt           time.Time
	unanswered            bool
	unansweredSince       time.Time
	// foundReport is the report of the last look that found a dialog; the zero report before one.
	foundReport statusReport
}

func newDialogBlockWatch(
	connection unityipc.Connection,
	deps dialogWatchDeps,
	interval time.Duration,
	stallThresholdSeconds float64,
) *dialogBlockWatch {
	return &dialogBlockWatch{
		connection:            connection,
		deps:                  deps,
		interval:              interval,
		stallThresholdSeconds: stallThresholdSeconds,
	}
}

// observeStall returns the open dialogs when the main thread has stalled for stallSeconds and a
// look, allowed by the interval, finds one; nil otherwise. A failed look counts as no dialog.
func (watch *dialogBlockWatch) observeStall(ctx context.Context, stallSeconds float64) []statusDialog {
	if watch.deps.probeEditorStatus == nil || stallSeconds < watch.stallThresholdSeconds {
		return nil
	}
	now := watch.deps.now()
	sinceLastProbe := now.Sub(watch.lastProbeAt)
	newStall := watch.newStallLiftsInterval && stallSeconds < sinceLastProbe.Seconds()
	if watch.probed && sinceLastProbe < watch.interval && !newStall {
		return nil
	}
	watch.probed = true
	watch.lastProbeAt = now
	report, found := findBlockingDialogReport(ctx, watch.connection, watch.deps)
	if !found {
		return nil
	}
	watch.foundReport = report
	return report.Dialogs
}

// lastFoundReport returns the whole report behind the dialogs the watch last returned from a look,
// so a wait can also read which command held Unity's command slot then without reading the Editor
// again. The zero report when no look has found a dialog.
func (watch *dialogBlockWatch) lastFoundReport() statusReport {
	return watch.foundReport
}

// observePoll is observeStall for a wait that polls Unity without learning the stall: a poll that
// goes unanswered is what a blocked main thread looks like, so the time since polls stopped being
// answered stands in for the stall.
func (watch *dialogBlockWatch) observePoll(ctx context.Context, answered bool) []statusDialog {
	if watch.deps.probeEditorStatus == nil {
		return nil
	}
	now := watch.deps.now()
	if answered {
		watch.unanswered = false
		return nil
	}
	if !watch.unanswered {
		watch.unanswered = true
		watch.unansweredSince = now
	}
	return watch.observeStall(ctx, now.Sub(watch.unansweredSince).Seconds())
}

// observeUnansweredProbe is observeStall for a poll Unity accepted but did not answer in time: the
// main thread was still for the whole probe, so the look does not wait for the threshold.
func (watch *dialogBlockWatch) observeUnansweredProbe(ctx context.Context) []statusDialog {
	return watch.observeStall(ctx, watch.stallThresholdSeconds)
}

// observeEditorStatus is observeStall for a wait that already reads the Editor status: dialogs the
// Editor reported end the wait at once, and the reported stall decides whether to look further.
func (watch *dialogBlockWatch) observeEditorStatus(
	ctx context.Context,
	status editorStatusResponse,
	answered bool,
) []statusDialog {
	if !answered {
		return watch.observePoll(ctx, false)
	}
	watch.unanswered = false
	if len(status.OpenDialogs) > 0 {
		return status.OpenDialogs
	}
	return watch.observeStall(ctx, status.SecondsSinceLastMainThreadTick)
}
