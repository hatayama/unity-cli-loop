package projectrunner

import (
	"context"
	"io"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// Verifies --captured-variables none answers with the counts alone on every command: neither the
// variables and their history nor the limits that describe them are in the answer, and no history file
// is written for a caller that does not want one.
func TestCapturedVariablesNoneLeavesOnlyTheCounts(t *testing.T) {
	stubPausePointMatchingLogs(t, nil)
	for name, run := range hitAnswerCommands(pausePointCapturedVariablesModeNone) {
		t.Run(name, func(t *testing.T) {
			projectRoot := t.TempDir()
			stubPausePointHitDuringWait(t, name != "pause-point-status")

			answer, fields := runPausePointCommandForAnswer(t, func(stdout io.Writer, stderr io.Writer) int {
				return run(unityipc.Connection{ProjectRoot: projectRoot}, stdout, stderr)
			})

			if answer.HitCount != 7 || answer.Status != pausePointStatusHit {
				t.Errorf("the answer must keep the status and the count: %#v", answer)
			}
			assertNoAnswerField(t, fields,
				"CapturedVariables", "CapturedVariableHistory", "CapturedVariableHistoryPath",
				"HistoryDroppedCount", "MaxHistory", "MaxPreviewElements", "MaxCallerFrames",
				"CapturedVariablesTruncated", "TruncatedVariableNames", "TruncatedVariableCount",
				"NotCapturableVariables")
			assertNoPausePointHistoryDirectory(t, projectRoot)
		})
	}
}

// Verifies a counts-only answer leaves out the fields that say nothing, but still says zero for a
// count, that the marker is off, and what is unusual about it, in Unity's order.
func TestCapturedVariablesNoneLeavesOutEmptyFields(t *testing.T) {
	stubPausePointHits(t)
	noHit := queryPausePointStatus
	queryPausePointStatus = func(
		ctx context.Context,
		connection unityipc.Connection,
		id string,
	) (pausePointStatusResponse, error) {
		answer, err := noHit(ctx, connection, id)
		answer.IsEnabled = false
		answer.MaxHistory = 20
		answer.MaxPreviewElements = 10
		answer.MaxCallerFrames = 2
		answer.CapturedVariablesTruncated = true
		answer.TruncatedVariableNames = []string{"board"}
		answer.TruncatedVariableCount = 1
		answer.NotCapturableVariables = []string{"span: ref struct"}
		answer.SuppressedByHotReload = true
		return answer, err
	}
	var stdout, stderr strings.Builder

	code := runPausePointStatusCommand(
		context.Background(),
		unityipc.Connection{ProjectRoot: t.TempDir()},
		[]string{"--id", historyTestMarkerID, "--captured-variables", "none"},
		&stdout,
		&stderr)

	if code != 0 {
		t.Fatalf("expected success, got %d: %s%s", code, stdout.String(), stderr.String())
	}
	want := `{"Success":true,"Id":"Assets/Scripts/Enemy.cs:42","Status":"Enabled","IsEnabled":false,"HitCount":0,` +
		`"MethodEntryCount":0,"HitWhenSkippedCount":0,"Mode":"trace",` +
		`"EditorState":{"IsPlaying":true,"IsPaused":false,"CapturedAt":""},"SuppressedByHotReload":true}`
	if got := strings.TrimSpace(stdout.String()); got != want {
		t.Errorf("counts-only answer:\n got %s\nwant %s", got, want)
	}
}

// Verifies --expect is judged on the captured values although a counts-only answer leaves them out, and
// that a failed verdict is not mistaken for an empty field.
func TestCapturedVariablesNoneStillJudgesExpectations(t *testing.T) {
	stubPausePointHits(t, 5, 6)
	for expectation, want := range map[string]string{"speed=6": "true", "speed=5": "false"} {
		_, fields := runPausePointStatusIn(
			t, t.TempDir(), "--captured-variables", "none", "--expect", expectation)

		if string(fields["AllExpectationsPassed"]) != want {
			t.Errorf("verdict on %s: got %q, want %s", expectation, fields["AllExpectationsPassed"], want)
		}
	}
}

// Verifies a counts-only answer still says that a trigger ran without failing: the field is absent
// only when nothing is known about a trigger.
func TestCapturedVariablesNoneKeepsTheTriggerVerdict(t *testing.T) {
	succeeded := false
	answer, err := encodePausePointAnswer(
		pausePointStatusResponse{TriggerFailed: &succeeded}, pausePointCapturedVariablesModeNone)

	if err != nil || !strings.Contains(string(answer), `"TriggerFailed":false`) {
		t.Errorf("the trigger's verdict must stay (%v): %s", err, answer)
	}
}
