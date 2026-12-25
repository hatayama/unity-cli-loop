package dispatcher

import (
	"context"
	"errors"
	"strings"
	"sync"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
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

	stop := startLaunchStallWatch(context.Background(), "/project", reader.readStall, time.Millisecond, recorder.notice)
	reader.waitForReads(t, 2)
	lastStall := stop()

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

	stop := startLaunchStallWatch(context.Background(), "/project", reader.readStall, time.Millisecond, recorder.notice)
	reader.waitForReads(t, 2)
	lastStall := stop()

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

	stop := startLaunchStallWatch(context.Background(), "/project", reader.readStall, time.Millisecond, recorder.notice)
	reader.waitForReads(t, 3)
	lastStall := stop()

	if lastStall != 0.2 {
		t.Fatalf("last stall = %v, want 0.2", lastStall)
	}
}

// Verifies the startup timeout names the stall it last saw and points at a stack sample, and keeps its
// three usual next actions and no stall detail when the main thread was running.
func TestLaunchStartupTimeoutReportsTheMainThreadStall(t *testing.T) {
	stalled := launchStartupTimeoutError{projectRoot: "/project", mainThreadStallSeconds: 272.4}
	cliError := stalled.ToCLIError(clierrors.ErrorContext{Command: clicore.LaunchCommandName})
	if cliError.Details["MainThreadStalledSeconds"] != 272 {
		t.Fatalf("MainThreadStalledSeconds = %#v, want 272", cliError.Details["MainThreadStalledSeconds"])
	}
	if len(cliError.NextActions) != 4 || !strings.Contains(cliError.NextActions[3], "sample <Unity process id>") {
		t.Fatalf("NextActions = %#v, want a fourth action naming the stack sample", cliError.NextActions)
	}

	running := launchStartupTimeoutError{projectRoot: "/project", mainThreadStallSeconds: 0.2}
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
	deps.waitForToolReadiness = func(_ context.Context, projectRoot string, _ time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule) error {
		reader.waitForReads(t, 2)
		return clierrors.UnityServerNotRespondingError{ProjectRoot: projectRoot, Cause: errors.New("timed out")}
	}

	_, err := waitForLaunchReadinessWatchingStall(context.Background(), t.TempDir(), false, true, recorder.notice, deps)

	var startupErr launchStartupTimeoutError
	if !errors.As(err, &startupErr) || startupErr.mainThreadStallSeconds != 300 {
		t.Fatalf("expected a startup timeout carrying the 300s stall, got %#v", err)
	}
	if len(recorder.snapshot()) == 0 {
		t.Fatal("the wait showed no notice for the stalled main thread")
	}
}
