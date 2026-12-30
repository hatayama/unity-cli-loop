package projectrunner

import (
	"context"
	"encoding/json"
	"io"
	"slices"
	"strings"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	runTestsEditMode = "EditMode"
	runTestsPlayMode = "PlayMode"
	// runTestsAllModes is the --test-mode for the tests of both modes. Unity runs one mode per request, so this value
	// never reaches it.
	runTestsAllModes = "All"

	runTestsTestModeFlagName = "test-mode"
	runTestsRerunFailedParam = "RerunFailed"

	// runTestsCoversOtherModeParam tells Unity that this command also asks for the other mode, so that an answer does not
	// advise the caller to try that mode.
	runTestsCoversOtherModeParam = "CoversOtherMode"
)

// runTestsAfterEditModeWork is what run-tests did before its request for the PlayMode tests.
var runTestsAfterEditModeWork = earlierWork{
	done:       "The EditMode tests ran; no PlayMode test ran.",
	nextAction: "Run `uloop run-tests --test-mode PlayMode` when you need the results of the PlayMode tests; stdout has those of the EditMode tests.",
	repeatable: true,
}

// testsRun is one `run-tests` command.
type testsRun struct {
	connection unityipc.Connection
	// argsPerMode are the options for Unity, once for each test mode to run.
	argsPerMode [][]string
	skipCompile bool
	startPath   string
	stdout      io.Writer
	stderr      io.Writer
	// compileNote says in the answer that a compile ran first; empty without one.
	compileNote string
}

// testModeResult is what came back for the tests of one mode.
type testModeResult struct {
	mode string
	// isRerun tells whether the request was for the tests that failed the last time.
	isRerun bool
	// answer is Unity's answer; empty when the request failed, which is on stderr then.
	answer   json.RawMessage
	exitCode int
}

// argsForEachTestMode returns the options for Unity once for each test mode that the command asks for.
func argsForEachTestMode(args []string, isAffected bool) ([][]string, error) {
	rest, values, err := extractOneShotFlags(args, runTestsTestModeFlagName)
	if err != nil {
		return nil, err
	}
	mode, isNamed := values[runTestsTestModeFlagName]
	// A change can affect tests of both modes, so --affected covers both unless the caller names one.
	isBoth := strings.EqualFold(mode, runTestsAllModes) || (isAffected && !isNamed)
	if !isBoth {
		return [][]string{args}, nil
	}
	argsFor := func(mode string) []string {
		return append(slices.Clone(rest), "--"+runTestsTestModeFlagName, mode)
	}
	return [][]string{argsFor(runTestsEditMode), argsFor(runTestsPlayMode)}, nil
}

func (run *testsRun) execute(ctx context.Context) int {
	ctx, exitCode, isDone := run.prepare(ctx)
	if isDone {
		return exitCode
	}
	requests, isResolved := run.resolve()
	if !isResolved {
		return 1
	}
	return run.print(run.send(ctx, requests), nil)
}

// resolve turns the options for each mode into a request to Unity. It writes a failure to stderr.
func (run *testsRun) resolve() ([]map[string]any, bool) {
	requests := make([]map[string]any, 0, len(run.argsPerMode))
	for _, args := range run.argsPerMode {
		params, isResolved := run.requestFor(args, run.stderr)
		if !isResolved {
			return nil, false
		}
		requests = append(requests, params)
	}
	return requests, true
}

// requestFor turns the options for one mode into a request to Unity.
func (run *testsRun) requestFor(args []string, stderr io.Writer) (params map[string]any, isResolved bool) {
	params, isResolved = resolveDynamicToolParams(run.connection, clicore.RunTestsCommandName, args, run.startPath, stderr)
	if isResolved && len(run.argsPerMode) > 1 {
		params[runTestsCoversOtherModeParam] = true
	}
	return params, isResolved
}

// send has Unity run the tests of one mode after the other. When a mode did not run to its end the next one stays out,
// because Unity can still be busy with the first.
func (run *testsRun) send(ctx context.Context, requests []map[string]any) []testModeResult {
	results := []testModeResult{}
	for index, params := range requests {
		if index > 0 {
			ctx = withEarlierWork(ctx, runTestsAfterEditModeWork)
		}
		execution := runToolExecution(ctx, run.connection, clicore.RunTestsCommandName, params, run.stderr)
		result := testModeResult{
			mode:     testModeOf(params),
			isRerun:  params[runTestsRerunFailedParam] == true,
			answer:   execution.result,
			exitCode: execution.exitCode,
		}
		results = append(results, result)
		if !result.hasEnded() {
			break
		}
	}
	return results
}

// hasEnded tells whether Unity got to the end of the request; one that found no test to run did.
func (result testModeResult) hasEnded() bool {
	return len(result.answer) > 0 && result.status() != runTestsExecutionFailedStatus
}

func (result testModeResult) status() string {
	answer := struct{ Status string }{}
	if json.Unmarshal(result.answer, &answer) != nil {
		return ""
	}
	return answer.Status
}

// print writes one answer for the results, and returns the exit code of the command.
func (run *testsRun) print(results []testModeResult, affected *affectedReport) int {
	if len(run.argsPerMode) == 1 || len(results[0].answer) == 0 {
		return run.printOneMode(results[0], affected)
	}
	joined, err := joinTestModes(results)
	if err != nil {
		return run.fail(err)
	}
	if len(results) < len(run.argsPerMode) {
		joined.Message += " The " + runTestsPlayMode + " tests were left out."
	}
	joined.Affected = affected
	joined.CompileNote = run.compileNote
	answer, err := json.Marshal(joined)
	if err != nil {
		return run.fail(err)
	}
	clicore.WriteJSON(run.stdout, answer)
	return toolEnvelopeExitCode(answer)
}

// printOneMode writes Unity's answer with what this command knows about it. A failed request leaves nothing to write.
func (run *testsRun) printOneMode(result testModeResult, affected *affectedReport) int {
	if len(result.answer) == 0 {
		return result.exitCode
	}
	answer := result.answer
	var err error
	if affected != nil {
		answer, err = attachToResponse(answer, runTestsAffectedField, affected)
	}
	if err == nil && run.compileNote != "" {
		answer, err = attachToResponse(answer, runTestsCompileNoteField, run.compileNote)
	}
	if err != nil {
		return run.fail(err)
	}
	clicore.WriteJSON(run.stdout, answer)
	return result.exitCode
}

func (run *testsRun) fail(err error) int {
	clierrors.WriteClassifiedError(run.stderr, err, run.errorContext())
	return 1
}

func (run *testsRun) errorContext() clierrors.ErrorContext {
	return clierrors.ErrorContext{ProjectRoot: run.connection.ProjectRoot, Command: clicore.RunTestsCommandName}
}

// testModeOf returns the mode of a request the way Unity spells it.
func testModeOf(params map[string]any) string {
	if mode, isSet := params[runTestsTestModeParam].(string); isSet && strings.EqualFold(mode, runTestsPlayMode) {
		return runTestsPlayMode
	}
	return runTestsEditMode
}
