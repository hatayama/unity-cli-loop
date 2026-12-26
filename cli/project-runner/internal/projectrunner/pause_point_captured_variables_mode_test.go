package projectrunner

import (
	"context"
	"encoding/json"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// stubPausePointStatusTraceHits answers with a trace marker hit three times, whose history still
// holds the latest hit, as Unity sends it.
func stubPausePointStatusTraceHits(t *testing.T) {
	t.Helper()

	originalQuery := queryPausePointStatus
	t.Cleanup(func() {
		queryPausePointStatus = originalQuery
	})
	speedAt := func(value string) []pausePointCapturedVariable {
		return []pausePointCapturedVariable{
			{Name: "speed", Scope: "Local", TypeName: "System.Int32", Value: pausePointVariableValue(value)},
		}
	}
	queryPausePointStatus = func(
		ctx context.Context,
		connection unityipc.Connection,
		id string,
	) (pausePointStatusResponse, error) {
		return pausePointStatusResponse{
			Success:             true,
			Id:                  id,
			Status:              pausePointStatusHit,
			IsHit:               true,
			Mode:                pausePointModeTrace,
			HitCount:            3,
			HistoryDroppedCount: 1,
			LastHitSequence:     3,
			CapturedVariables:   speedAt("5"),
			CapturedVariableHistory: []pausePointCapturedHistoryFrame{
				{HitSequence: 2, CapturedVariables: speedAt("4")},
				{HitSequence: 3, CapturedVariables: speedAt("5")},
			},
		}, nil
	}
}

// Verifies --captured-variables none answers with the counts alone: the latest hit's variables, the
// history, and the note that points from the history to those variables are left out, while --expect
// is still judged on the values that were captured.
func TestRunPausePointStatusCapturedVariablesNoneLeavesOnlyTheCounts(t *testing.T) {
	stubPausePointStatusTraceHits(t)

	code, output := runPausePointStatusForExpect(
		t, []string{"--id", "jump", "--captured-variables", "none", "--expect", "speed=5"})

	if code != 0 {
		t.Fatalf("expected success, got %d: %s", code, output)
	}
	for _, want := range []string{`"CapturedVariables":[]`, `"CapturedVariableHistory":[]`} {
		if !strings.Contains(output, want) {
			t.Errorf("the answer must hold %s: %s", want, output)
		}
	}
	if strings.Contains(output, "CapturedVariableHistoryNote") {
		t.Errorf("the note must not point at variables that were left out: %s", output)
	}
	var response pausePointStatusResponse
	if err := json.Unmarshal([]byte(output), &response); err != nil {
		t.Fatalf("stdout is not valid JSON: %v\n%s", err, output)
	}
	if response.HitCount != 3 || response.HistoryDroppedCount != 1 {
		t.Errorf("the counts must stay: HitCount=%d HistoryDroppedCount=%d", response.HitCount, response.HistoryDroppedCount)
	}
	expectations := decodePausePointStatusExpectPayload(t, output).Expectations
	if len(expectations) != 1 || !expectations[0].Passed {
		t.Errorf("--expect must be judged before the variables are left out: %#v", expectations)
	}
}
