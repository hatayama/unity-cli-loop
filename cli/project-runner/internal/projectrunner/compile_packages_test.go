package projectrunner

import (
	"bytes"
	"context"
	"encoding/json"
	"os"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const interruptedByPackageLoadResult = `{"Success":false,"ErrorCode":"COMPILE_INTERRUPTED_BY_PACKAGE_LOAD","ErrorCount":null}`

// Verifies a compile that ended with the domain reload of its package load is sent again under a new
// request ID with the caller's options, and that the caller only sees the second compile's result.
func TestFreshCompileSendsTheCompileAgainAfterUnityLoadedPackages(t *testing.T) {
	enableCliVibeLog(t)
	scenario := newCompileRecoveryScenario(t,
		[]compileRecoverySend{recoverySendDisconnected(), recoverySendAnswered()},
		[]compileRecoveryAnswer{recoveryCompiling(), recoveryDone(interruptedByPackageLoadResult)},
		[]compileRecoveryAnswer{recoveryDone(compileRecoveryDefinitiveResult)},
	)
	projectRoot := t.TempDir()
	params := map[string]any{compileForceParam: true}
	var stderr bytes.Buffer

	result := runFreshCompileRecoveringWithDeps(
		context.Background(), unreachableConnection(projectRoot), params, &stderr, scenario.deps())

	if string(result.result) != compileRecoveryDefinitiveResult {
		t.Fatalf("result = %s, want the second compile's result", result.result)
	}
	if scenario.sentIDs[0] == scenario.sentIDs[1] {
		t.Fatalf("the second compile must carry a new request ID: %q", scenario.sentIDs[0])
	}
	if !compileForceRecompileEnabled(params) {
		t.Fatal("the second compile must keep --force-recompile")
	}
	resend := compileResendLogEntry(t, projectRoot)
	if reason := vibeLogContextString(t, resend, "reason"); reason != "packages_loaded" {
		t.Fatalf("resend reason = %q, want packages_loaded", reason)
	}
}

// Verifies a compile that reattaches to a timed-out request which only loaded packages compiles
// afterwards, instead of returning an answer that says the project was not compiled yet.
func TestReattachedCompileCompilesWhenTheEarlierRequestOnlyLoadedPackages(t *testing.T) {
	const earlierRequestID = "compile_earlier_package_load"
	earlierAnswers := map[string][]compileStatusResponse{
		"stored at the probe": {
			{Ready: true, HasResult: true, Result: json.RawMessage(interruptedByPackageLoadResult)},
		},
		"still loading at the probe": {
			// Unity is neither compiling nor updating while it resolves packages.
			{Ready: false},
			{Ready: true, HasResult: true, Result: json.RawMessage(interruptedByPackageLoadResult)},
		},
	}
	for name, answers := range earlierAnswers {
		t.Run(name, func(t *testing.T) {
			projectRoot := t.TempDir()
			writeTestCompilePendingRecord(t, projectRoot, earlierRequestID)
			scenario := newCompileRecoveryScenario(t,
				[]compileRecoverySend{recoverySendAnswered()},
				[]compileRecoveryAnswer{recoveryDone(currentCompileResult)},
			)
			deps := scenario.deps()
			queries := 0
			deps.queryCompileStatus = func(ctx context.Context, connection unityipc.Connection, requestID string) (compileStatusResponse, error) {
				if requestID != earlierRequestID {
					return scenario.query(ctx, connection, requestID)
				}
				answer := answers[min(queries, len(answers)-1)]
				queries++
				return answer, nil
			}
			var stderr bytes.Buffer

			result := runCompileWithDomainReloadWaitResultWithDeps(
				context.Background(), unreachableConnection(projectRoot), map[string]any{}, &stderr, deps)

			assertCurrentCompileResult(t, result)
			assertPendingRecordCleared(t, projectRoot)
		})
	}
}

// Verifies run-tests repeats which packages its compile loaded, and nothing else of the compile's Message.
func TestExtractCompileNoteDetailsRepeatsTheLoadedPackages(t *testing.T) {
	cases := []struct {
		name    string
		compile string
		want    string
	}{
		{name: "nothing to repeat", compile: `{"Message":"No scripts changed.","Warning":null}`, want: ""},
		{name: "warning only", compile: `{"Message":null,"Warning":"Play Mode was stopped."}`, want: "Play Mode was stopped."},
		{
			name:    "packages",
			compile: `{"Message":"No scripts changed. Packages loaded before this compile: added com.example.new 1.0.0.","Warning":null}`,
			want:    "Packages loaded before this compile: added com.example.new 1.0.0.",
		},
		{
			name:    "both",
			compile: `{"Message":"Packages loaded before this compile: removed com.example.old 1.0.0.","Warning":"Play Mode was stopped."}`,
			want:    "Play Mode was stopped. Packages loaded before this compile: removed com.example.old 1.0.0.",
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			if got := extractCompileNoteDetails(json.RawMessage(testCase.compile)); got != testCase.want {
				t.Fatalf("details = %q, want %q", got, testCase.want)
			}
		})
	}
}

// Verifies the sentence and the error code the CLI looks for are the ones the Unity package writes.
func TestCompilePackageTextsMatchTheUnityPackage(t *testing.T) {
	sources := map[string]string{
		"../../../../Packages/src/Editor/FirstPartyTools/Compile/LoadedPackageChangeDescriber.cs": `"` + loadedPackagesSentencePrefix + `"`,
		"../../../../Packages/src/Editor/ToolContracts/CompileLifecycleErrorCodes.cs":             `"` + compileInterruptedByPackageLoadErrorCode + `"`,
	}
	for path, literal := range sources {
		content, err := os.ReadFile(path)
		if err != nil {
			t.Fatal(err)
		}
		if !strings.Contains(string(content), literal) {
			t.Fatalf("%s does not contain %s", path, literal)
		}
	}
}
