package dispatcher

import (
	"bytes"
	"context"
	"encoding/json"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
)

// Verifies a launch that became ready reads the Editor's compile error count into the readiness it returns.
func TestWaitForLaunchReadinessReadsTheCompileErrorCount(t *testing.T) {
	deps := defaultLaunchDeps()
	deps.waitForToolReadiness = func(context.Context, string, time.Duration, clicore.DialogFinder, clicore.DialogLookSchedule, clicore.EditorLookup) error {
		return nil
	}
	deps.readCompileErrorCount = func(context.Context, string) int { return 2 }

	readiness, err := waitForLaunchReadinessWithDeps(context.Background(), t.TempDir(), false, true, deps)

	if err != nil || readiness.compileErrorCount != 2 {
		t.Fatalf("readiness = %+v, err = %v", readiness, err)
	}
}

// Verifies the ready response reports compile errors with the count and the compile hint, and leaves both out
// when the project compiled.
func TestLaunchedReadyResponseReportsCompileErrors(t *testing.T) {
	for name, testCase := range map[string]struct {
		count     int
		wantField bool
	}{
		"errors": {count: 2, wantField: true},
		"clean":  {count: 0, wantField: false},
	} {
		t.Run(name, func(t *testing.T) {
			var stdout, stderr bytes.Buffer
			code := writeLaunchedReadyResponse(&stdout, &stderr, "/project", nil, "", 1234,
				launchReadiness{compileErrorCount: testCase.count}, false)

			var response map[string]any
			if code != 0 || json.Unmarshal(stdout.Bytes(), &response) != nil {
				t.Fatalf("code = %d, stdout = %s, stderr = %s", code, stdout.String(), stderr.String())
			}
			count, hasField := response["CompileErrorCount"]
			message, _ := response["Message"].(string)
			if hasField != testCase.wantField || strings.Contains(message, "uloop compile") != testCase.wantField {
				t.Fatalf("response = %v", response)
			}
			if testCase.wantField && (count != float64(2) || !strings.Contains(message, "2 compile errors")) {
				t.Fatalf("response = %v", response)
			}
		})
	}
}

// Verifies a launch that pressed Ignore on the Safe Mode prompt names the compile errors once, not twice.
func TestLaunchReadyMessageNamesCompileErrorsOnceAfterSafeMode(t *testing.T) {
	message := launchReadyMessageAfter(launchReadyMessage, launchReadiness{safeModePromptIgnored: true, compileErrorCount: 3})

	if strings.Count(message, "uloop compile") != 1 || !strings.Contains(message, "3 compile errors") {
		t.Fatalf("message = %q", message)
	}
}
