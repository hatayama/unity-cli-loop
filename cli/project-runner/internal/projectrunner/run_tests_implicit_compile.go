package projectrunner

import (
	"context"
	"encoding/json"
	"errors"
	"io"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/tooldocs"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	runTestsCheckOnlyParam = "CheckOnly"
	// Unity's Status for a check that refuses nothing (RunTestsExecutionStatus.ReadyToRun).
	runTestsReadyToRunStatus = "ReadyToRun"
)

const (
	runTestsCompileNoteField = "CompileNote"

	// The note also goes on a --list-only answer, so it must not say that tests ran.
	runTestsCompileNote = "Changed scripts were compiled first, and the compile succeeded. Pass --skip-compile to leave this step out."
)

// runTestsAfterCompileWork is what run-tests did before its test request.
var runTestsAfterCompileWork = earlierWork{
	done:       "The compile before the tests ran; no test ran.",
	nextAction: "Run `uloop run-tests` again when you need the test results; --skip-compile leaves out the compile that already ran.",
	repeatable: true,
}

var runTestsImplicitCompile = runTestsImplicitCompileDefault

// runTestsWithImplicitCompile asks Unity whether it would refuse the run, compiles, and then runs the
// tests. The compile comes before resolving the run-tests schema for the run, so an imported user script
// cannot leave this invocation using a stale cached parameter definition.
func runTestsWithImplicitCompile(
	ctx context.Context,
	connection unityipc.Connection,
	commandArgs []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	remainingArgs, skipCompile := extractRunTestsSkipCompileFlag(commandArgs)
	run := &testsRun{
		connection:  connection,
		skipCompile: skipCompile,
		startPath:   startPath,
		stdout:      stdout,
		stderr:      stderr,
	}
	remainingArgs, isAffected, since, err := extractRunTestsAffectedFlags(remainingArgs)
	if err != nil {
		return run.fail(err)
	}
	run.argsPerMode, err = argsForEachTestMode(remainingArgs, isAffected)
	if err != nil {
		return run.fail(err)
	}
	if isAffected {
		return affectedTestsRun{testsRun: run, since: since}.execute(ctx)
	}
	return run.execute(ctx)
}

// prepare asks Unity whether it would refuse the run, and compiles. It writes the answer itself and reports the command
// as done when no test may run. The context it returns is for the requests that follow.
func (run *testsRun) prepare(ctx context.Context) (prepared context.Context, exitCode int, isDone bool) {
	// Why no check for a single request without a compile: Unity refuses it before it changes anything.
	if run.skipCompile && len(run.argsPerMode) == 1 {
		return ctx, 0, false
	}
	if exitCode, isDone := run.check(ctx); isDone || run.skipCompile {
		return ctx, exitCode, isDone
	}
	compileResult := runTestsImplicitCompile(ctx, run.connection, run.stderr)
	if compileResult.exitCode != 0 {
		return ctx, writeCompileExecutionResult(run.stdout, compileResult), true
	}
	run.compileNote = createRunTestsCompileNote(compileResult.result)
	return withEarlierWork(ctx, runTestsAfterCompileWork), 0, false
}

// check has Unity check the request for each mode without running anything. It writes the answer and reports the command
// as done when Unity would refuse one of them, or when none has a test to rerun.
// Why before the compile: a compile can end Play Mode and reloads the domain, which drops pause points and
// hot-reload changes, and a refused request must change nothing.
func (run *testsRun) check(ctx context.Context) (exitCode int, isDone bool) {
	nothingToRerun := []testModeResult{}
	for _, args := range run.argsPerMode {
		result, isAnswered := run.checkMode(ctx, args)
		if !isAnswered {
			continue
		}
		if result.status() != runTestsNothingToRerunStatus {
			return run.printOneMode(result, nil), true
		}
		nothingToRerun = append(nothingToRerun, result)
	}
	if len(nothingToRerun) < len(run.argsPerMode) {
		return 0, false
	}
	return run.print(nothingToRerun, nil), true
}

// checkMode returns what keeps the tests of one mode from running: Unity's answer, or a failure that is on stderr
// already. Nothing is answered when they can run, or when only the compile can tell.
func (run *testsRun) checkMode(ctx context.Context, args []string) (result testModeResult, isAnswered bool) {
	// Why arguments that do not resolve go on: the cached catalog can be older than the scripts on disk, so
	// only the resolution after the compile may report them.
	params, ok := resolveDynamicToolParams(run.connection, clicore.RunTestsCommandName, args, run.startPath, io.Discard)
	if !ok {
		return testModeResult{}, false
	}
	params[runTestsCheckOnlyParam] = true

	execution, outcome, err := sendPlainTool(ctx, run.connection, clicore.RunTestsCommandName, params, run.stderr, defaultConnectionRetryDeps())
	if err != nil {
		if isRunTestsCheckLeftToCompile(err, outcome) {
			return testModeResult{}, false
		}
		clierrors.WriteToolFailure(run.stderr, err, outcome, run.errorContext())
		return testModeResult{exitCode: 1}, true
	}
	result = testModeResult{mode: testModeOf(params), answer: execution.result, exitCode: execution.exitCode}
	return result, result.status() != runTestsReadyToRunStatus
}

// isRunTestsCheckLeftToCompile reports whether a failed check says nothing about the run: a domain reload cut
// the connection, or Unity cannot run the tool as it is loaded now. The compile waits out the first and
// reports or repairs the second. Every other failure would hit the compile too, after another full wait.
func isRunTestsCheckLeftToCompile(err error, outcome unityipc.UnitySendOutcome) bool {
	if outcome.RequestDispatched && clierrors.IsTransportDisconnectError(err) {
		return true
	}
	var rpcErr *unityipc.RPCError
	return errors.As(err, &rpcErr) && !isUnityServerBusyRPCError(err)
}

func runTestsImplicitCompileDefault(
	ctx context.Context,
	connection unityipc.Connection,
	stderr io.Writer,
) compileExecutionResult {
	return runTestsImplicitCompileWithDeps(ctx, connection, stderr, defaultCompileWaitDeps())
}

func runTestsImplicitCompileWithDeps(
	ctx context.Context,
	connection unityipc.Connection,
	stderr io.Writer,
	deps compileWaitDeps,
) compileExecutionResult {
	// Why not the plain compile entry: it would hand back an earlier timed-out compile's stored
	// result, which predates the edits this command goes on to rely on.
	return runCompileOfCurrentSourcesResultWithDeps(ctx, connection, stderr, deps)
}

func extractRunTestsSkipCompileFlag(args []string) ([]string, bool) {
	remaining := make([]string, 0, len(args))
	skipCompile := false
	for _, arg := range args {
		if arg == "--"+tooldocs.RunTestsSkipCompileFlagName {
			skipCompile = true
			continue
		}
		remaining = append(remaining, arg)
	}
	return remaining, skipCompile
}

// extractCompileStringField returns the field, or "" when it is missing or not a string.
func extractCompileStringField(raw json.RawMessage, name string) string {
	fields := map[string]json.RawMessage{}
	if err := json.Unmarshal(raw, &fields); err != nil {
		return ""
	}
	valueRaw, ok := fields[name]
	if !ok {
		return ""
	}
	value := ""
	if err := json.Unmarshal(valueRaw, &value); err != nil {
		return ""
	}
	return value
}

// createRunTestsCompileNote says that the compile ran, and repeats what its answer warns about.
func createRunTestsCompileNote(compileAnswer json.RawMessage) string {
	if details := extractCompileNoteDetails(compileAnswer); details != "" {
		return runTestsCompileNote + " " + details
	}
	return runTestsCompileNote
}
