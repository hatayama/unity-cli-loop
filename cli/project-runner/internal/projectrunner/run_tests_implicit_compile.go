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
	remainingArgs, isAffected, since, err := extractRunTestsAffectedFlags(remainingArgs)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{
			ProjectRoot: connection.ProjectRoot,
			Command:     clicore.RunTestsCommandName,
		})
		return 1
	}
	if isAffected {
		return affectedTestsRun{
			connection:  connection,
			since:       since,
			args:        remainingArgs,
			skipCompile: skipCompile,
			startPath:   startPath,
			stdout:      stdout,
			stderr:      stderr,
		}.execute(ctx)
	}
	if skipCompile {
		return runDynamicProjectToolWithCompileNote(ctx, connection, clicore.RunTestsCommandName, remainingArgs, startPath, stdout, stderr, "")
	}

	compileNote, exitCode, isDone := compileBeforeTests(ctx, connection, remainingArgs, startPath, stdout, stderr)
	if isDone {
		return exitCode
	}
	return runDynamicProjectToolWithCompileNote(
		withEarlierWork(ctx, runTestsAfterCompileWork),
		connection,
		clicore.RunTestsCommandName,
		remainingArgs,
		startPath,
		stdout,
		stderr,
		compileNote)
}

// compileBeforeTests asks Unity whether it would refuse the run, and compiles. It returns the note that the answer of
// the run carries about the compile, or writes the answer itself and reports the command as done when no test may run.
func compileBeforeTests(
	ctx context.Context,
	connection unityipc.Connection,
	commandArgs []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) (compileNote string, exitCode int, isDone bool) {
	if exitCode, stopped := stopRunTestsRefusedBeforeCompile(ctx, connection, commandArgs, startPath, stdout, stderr); stopped {
		return "", exitCode, true
	}
	compileResult := runTestsImplicitCompile(ctx, connection, stderr)
	if compileResult.exitCode != 0 {
		return "", writeCompileExecutionResult(stdout, compileResult), true
	}
	return createRunTestsCompileNote(compileResult.result), 0, false
}

// stopRunTestsRefusedBeforeCompile has Unity check the request without running anything, and writes the
// answer when the run would be refused.
// Why before the compile: a compile can end Play Mode and reloads the domain, which drops pause points and
// hot-reload changes, and a refused request must change nothing.
func stopRunTestsRefusedBeforeCompile(
	ctx context.Context,
	connection unityipc.Connection,
	commandArgs []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) (int, bool) {
	// Why arguments that do not resolve go on: the cached catalog can be older than the scripts on disk, so
	// only the resolution after the compile may report them.
	params, ok := resolveDynamicToolParams(connection, clicore.RunTestsCommandName, commandArgs, startPath, io.Discard)
	if !ok {
		return 0, false
	}
	params[runTestsCheckOnlyParam] = true

	result, outcome, err := sendPlainTool(ctx, connection, clicore.RunTestsCommandName, params, stderr, defaultConnectionRetryDeps())
	if err != nil {
		if isRunTestsCheckLeftToCompile(err, outcome) {
			return 0, false
		}
		clierrors.WriteToolFailure(stderr, err, outcome, clierrors.ErrorContext{
			ProjectRoot: connection.ProjectRoot,
			Command:     clicore.RunTestsCommandName,
		})
		return 1, true
	}
	if isRunTestsReadyToRun(result.result) {
		return 0, false
	}
	clicore.WriteJSON(stdout, result.result)
	return result.exitCode, true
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

func isRunTestsReadyToRun(result json.RawMessage) bool {
	answer := struct {
		Status string `json:"Status"`
	}{}
	return json.Unmarshal(result, &answer) == nil && answer.Status == runTestsReadyToRunStatus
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

func injectRunTestsCompileNote(raw []byte, note string) ([]byte, error) {
	fields := map[string]json.RawMessage{}
	if err := json.Unmarshal(raw, &fields); err != nil {
		return nil, err
	}
	if fields == nil {
		return nil, errors.New("run-tests response must be a JSON object")
	}
	if err := setField(fields, runTestsCompileNoteField, note); err != nil {
		return nil, err
	}
	return json.Marshal(fields)
}

func writeRunTestsCompileNoteError(stderr io.Writer, connection unityipc.Connection, err error) {
	clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{
		ProjectRoot: connection.ProjectRoot,
		Command:     clicore.RunTestsCommandName,
	})
}
