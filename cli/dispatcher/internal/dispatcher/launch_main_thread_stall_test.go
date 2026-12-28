package dispatcher

import (
	"context"
	"errors"
	"path/filepath"
	"strings"
	"sync"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// sequenceStallReader answers each read with the next value of answers and repeats the last one;
// ok false answers as an Editor that could not be asked.
type sequenceStallReader struct {
	mutex   sync.Mutex
	answers []float64
	ok      bool
	reads   int
	read    chan struct{}
}

func newSequenceStallReader(ok bool, answers ...float64) *sequenceStallReader {
	return &sequenceStallReader{answers: answers, ok: ok, read: make(chan struct{}, 64)}
}

func (reader *sequenceStallReader) readStall(context.Context, string) (float64, bool) {
	reader.mutex.Lock()
	defer reader.mutex.Unlock()
	index := min(reader.reads, len(reader.answers)-1)
	reader.reads++
	select {
	case reader.read <- struct{}{}:
	default:
	}
	return reader.answers[index], reader.ok
}

// waitForReads blocks until the reader has answered count reads, so a test never races the watch.
func (reader *sequenceStallReader) waitForReads(t *testing.T, count int) {
	t.Helper()
	for range count {
		select {
		case <-reader.read:
		case <-time.After(5 * time.Second):
			t.Fatalf("the watch did not read the main thread stall %d times", count)
		}
	}
}

// noEditorLog answers as a missing Editor log.
func noEditorLog() (unityprocess.EditorLogActivity, bool) {
	return unityprocess.EditorLogActivity{}, false
}

// fixedEditorLog answers every look with activity.
func fixedEditorLog(activity unityprocess.EditorLogActivity) editorLogReader {
	return func() (unityprocess.EditorLogActivity, bool) { return activity, true }
}

// neverEndsWait is a check that lets the wait go on after every look.
func neverEndsWait(launchStallReading) bool { return false }

// noticeRecorder collects the notices the watch shows.
type noticeRecorder struct {
	mutex   sync.Mutex
	notices []string
}

func (recorder *noticeRecorder) notice(message string) {
	recorder.mutex.Lock()
	defer recorder.mutex.Unlock()
	recorder.notices = append(recorder.notices, message)
}

func (recorder *noticeRecorder) snapshot() []string {
	recorder.mutex.Lock()
	defer recorder.mutex.Unlock()
	return append([]string{}, recorder.notices...)
}

// Verifies the watch shows nothing while the main thread has been still for less than the notice
// threshold, then names the seconds once it has been still longer, and reports the last reading.
func TestLaunchStallWatchNoticesOnlyPastTheNoticeThreshold(t *testing.T) {
	reader := newSequenceStallReader(true, 4, 272)
	recorder := &noticeRecorder{}

	stop := startLaunchStallWatch(context.Background(), "/project", reader.readStall, noEditorLog, time.Millisecond, recorder.notice, neverEndsWait)
	reader.waitForReads(t, 2)
	lastStall := stop().mainThreadStallSeconds

	notices := recorder.snapshot()
	if len(notices) == 0 {
		t.Fatal("no notice was shown for a main thread still for 272s")
	}
	if !strings.HasPrefix(notices[0], "Unity's main thread has not run for 272s.") {
		t.Fatalf("first notice = %q, want it to start with the 272s reading (the 4s reading is below the threshold)", notices[0])
	}
	if lastStall != 272 {
		t.Fatalf("last stall = %v, want 272", lastStall)
	}
}

// Verifies an Editor that cannot be asked yet (its server is not up) shows no notice and leaves no
// reading behind.
func TestLaunchStallWatchStaysQuietWhenTheEditorCannotBeAsked(t *testing.T) {
	reader := newSequenceStallReader(false, 500)
	recorder := &noticeRecorder{}

	stop := startLaunchStallWatch(context.Background(), "/project", reader.readStall, noEditorLog, time.Millisecond, recorder.notice, neverEndsWait)
	reader.waitForReads(t, 2)
	lastStall := stop().mainThreadStallSeconds

	if notices := recorder.snapshot(); len(notices) != 0 {
		t.Fatalf("notices = %#v, want none", notices)
	}
	if lastStall != 0 {
		t.Fatalf("last stall = %v, want 0", lastStall)
	}
}

// Verifies the last reading is the one that counts: a main thread that ran again after a long stall
// leaves a reading below the threshold.
func TestLaunchStallWatchKeepsTheLatestReading(t *testing.T) {
	reader := newSequenceStallReader(true, 300, 0.2)
	recorder := &noticeRecorder{}

	stop := startLaunchStallWatch(context.Background(), "/project", reader.readStall, noEditorLog, time.Millisecond, recorder.notice, neverEndsWait)
	reader.waitForReads(t, 3)
	lastStall := stop().mainThreadStallSeconds

	if lastStall != 0.2 {
		t.Fatalf("last stall = %v, want 0.2", lastStall)
	}
}

// Verifies the startup timeout names the stall it last saw and points at a stack sample, and keeps its
// three usual next actions and no stall detail when the main thread was running.
func TestLaunchStartupTimeoutReportsTheMainThreadStall(t *testing.T) {
	stalled := launchStartupTimeoutError{projectRoot: "/project", lastLook: launchStallReading{mainThreadStallSeconds: 272.4}}
	cliError := stalled.ToCLIError(clierrors.ErrorContext{Command: clicore.LaunchCommandName})
	if cliError.Details["MainThreadStalledSeconds"] != 272 {
		t.Fatalf("MainThreadStalledSeconds = %#v, want 272", cliError.Details["MainThreadStalledSeconds"])
	}
	if len(cliError.NextActions) != 3 || !strings.Contains(cliError.NextActions[0], "sample <Unity process id> 5") ||
		strings.Contains(strings.Join(cliError.NextActions, "\n"), "Wait for Unity to finish importing") {
		t.Fatalf("NextActions = %#v, want a fourth action naming the stack sample", cliError.NextActions)
	}

	running := launchStartupTimeoutError{projectRoot: "/project", lastLook: launchStallReading{mainThreadStallSeconds: 0.2}}
	cliError = running.ToCLIError(clierrors.ErrorContext{Command: clicore.LaunchCommandName})
	if _, found := cliError.Details["MainThreadStalledSeconds"]; found || len(cliError.NextActions) != 3 {
		t.Fatalf("a running main thread changed the timeout: details %#v, actions %#v", cliError.Details, cliError.NextActions)
	}
}

// Verifies the launch wait watches the main thread while it waits and carries the last stall into
// the startup timeout it returns.
func TestWaitForLaunchReadinessCarriesTheStallIntoTheStartupTimeout(t *testing.T) {
	reader := newSequenceStallReader(true, 300)
	recorder := &noticeRecorder{}
	deps := defaultLaunchDeps()
	deps.readMainThreadStall = reader.readStall
	deps.launchStallWatchInterval = time.Millisecond
	deps.waitForToolReadiness = func(_ context.Context, projectRoot string, _ time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule, _ clicore.EditorLookup) error {
		reader.waitForReads(t, 2)
		return clierrors.UnityServerNotRespondingError{ProjectRoot: projectRoot, Cause: errors.New("timed out")}
	}

	_, err := waitForLaunchReadinessWatchingStall(context.Background(), t.TempDir(), false, true,
		launchWatchedEditor{pid: 4321}, recorder.notice, deps)

	var startupErr launchStartupTimeoutError
	if !errors.As(err, &startupErr) || startupErr.lastLook.mainThreadStallSeconds != 300 || startupErr.unityPid != 4321 {
		t.Fatalf("expected a startup timeout carrying the 300s stall, got %#v", err)
	}
	if len(recorder.snapshot()) == 0 {
		t.Fatal("the wait showed no notice for the stalled main thread")
	}
}

// Verifies that while the server cannot be asked, a log silent past the threshold shows a notice with its
// last line, and the last look keeps that log reading.
func TestLaunchStallWatchNoticesASilentLogWhileTheServerIsDown(t *testing.T) {
	reader := newSequenceStallReader(false, 0)
	recorder := &noticeRecorder{}
	log := unityprocess.EditorLogActivity{SecondsSinceWrite: 95, LastLine: "[Package Manager] Resolving packages"}

	stop := startLaunchStallWatch(context.Background(), "/project", reader.readStall, fixedEditorLog(log), time.Millisecond, recorder.notice, neverEndsWait)
	reader.waitForReads(t, 2)
	last := stop()

	notices := recorder.snapshot()
	if len(notices) == 0 || !strings.Contains(notices[0], "Editor log for 95s") || !strings.Contains(notices[0], "Resolving packages") {
		t.Fatalf("notices = %#v", notices)
	}
	if !last.editorLogKnown || last.editorLog.SecondsSinceWrite != 95 {
		t.Fatalf("last look = %#v", last)
	}
}

// Verifies a log that is still being written shows no notice, and a server that answers wins over the log.
func TestLaunchStallWatchIgnoresTheLogWhenItGrowsOrTheServerAnswers(t *testing.T) {
	for name, testCase := range map[string]struct {
		reader *sequenceStallReader
		log    unityprocess.EditorLogActivity
	}{
		"log still growing": {newSequenceStallReader(false, 0), unityprocess.EditorLogActivity{SecondsSinceWrite: 3}},
		"server answers":    {newSequenceStallReader(true, 1), unityprocess.EditorLogActivity{SecondsSinceWrite: 500}},
	} {
		t.Run(name, func(t *testing.T) {
			recorder := &noticeRecorder{}

			stop := startLaunchStallWatch(context.Background(), "/project", testCase.reader.readStall,
				fixedEditorLog(testCase.log), time.Millisecond, recorder.notice, neverEndsWait)
			testCase.reader.waitForReads(t, 2)
			stop()

			if notices := recorder.snapshot(); len(notices) != 0 {
				t.Fatalf("notices = %#v", notices)
			}
		})
	}
}

// Verifies the startup timeout reports a silent log with its last line and a sample action naming the real
// process ID, and says that C# methods do not show in the sample.
func TestLaunchStartupTimeoutReportsASilentLogWithTheProcessID(t *testing.T) {
	err := launchStartupTimeoutError{
		projectRoot: "/project",
		unityPid:    4321,
		lastLook: launchStallReading{
			editorLogKnown: true,
			editorLog:      unityprocess.EditorLogActivity{SecondsSinceWrite: 571, LastLine: "last words"},
		},
	}

	cliError := err.ToCLIError(clierrors.ErrorContext{Command: clicore.LaunchCommandName})

	if cliError.Details["EditorLogSilentSeconds"] != 571 || cliError.Details["EditorLogLastLine"] != "last words" {
		t.Fatalf("details = %#v", cliError.Details)
	}
	if len(cliError.NextActions) != 3 || !strings.Contains(cliError.NextActions[0], "sample 4321 5") ||
		!strings.Contains(cliError.NextActions[0], "C# methods appear as ???") {
		t.Fatalf("NextActions = %#v", cliError.NextActions)
	}
}

// Verifies a log silent for less than the threshold adds nothing to the startup timeout.
func TestLaunchStartupTimeoutIgnoresAShortLogSilence(t *testing.T) {
	err := launchStartupTimeoutError{
		projectRoot: "/project",
		lastLook:    launchStallReading{editorLogKnown: true, editorLog: unityprocess.EditorLogActivity{SecondsSinceWrite: 59}},
	}

	cliError := err.ToCLIError(clierrors.ErrorContext{Command: clicore.LaunchCommandName})

	if _, found := cliError.Details["EditorLogSilentSeconds"]; found || len(cliError.NextActions) != 3 {
		t.Fatalf("details %#v, actions %#v", cliError.Details, cliError.NextActions)
	}
}

// Verifies the log launch watches is the --log-file it passed when there is one.
func TestLaunchEditorLogPathPrefersTheLogFileLaunchPassed(t *testing.T) {
	logFile := filepath.Join(t.TempDir(), "editor.log")
	if path := launchEditorLogPath("/project", launchWatchedEditor{logFile: logFile}); path != logFile {
		t.Fatalf("path = %q", path)
	}
}
