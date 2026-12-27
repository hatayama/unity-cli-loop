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

// The note also goes on a --list-only answer, so it must not say that tests ran.
const runTestsCompileNote = "Changed scripts were compiled first, and the compile succeeded. Pass --skip-compile to leave this step out."

var runTestsImplicitCompile = runTestsImplicitCompileDefault

// runTestsWithImplicitCompile compiles before resolving the run-tests schema so an imported user
// script cannot leave this invocation using a stale cached parameter definition.
func runTestsWithImplicitCompile(
	ctx context.Context,
	connection unityipc.Connection,
	commandArgs []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	remainingArgs, skipCompile := extractRunTestsSkipCompileFlag(commandArgs)
	if skipCompile {
		return runDynamicProjectToolWithCompileNote(ctx, connection, clicore.RunTestsCommandName, remainingArgs, startPath, stdout, stderr, false, "")
	}

	compileResult := runTestsImplicitCompile(ctx, connection, stderr)
	if compileResult.exitCode != 0 {
		return writeCompileExecutionResult(stdout, compileResult)
	}

	return runDynamicProjectToolWithCompileNote(
		ctx,
		connection,
		clicore.RunTestsCommandName,
		remainingArgs,
		startPath,
		stdout,
		stderr,
		true,
		extractCompileWarning(compileResult.result))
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

func extractCompileWarning(raw json.RawMessage) string {
	fields := map[string]json.RawMessage{}
	if err := json.Unmarshal(raw, &fields); err != nil {
		return ""
	}
	warningRaw, ok := fields["Warning"]
	if !ok {
		return ""
	}
	warning := ""
	if err := json.Unmarshal(warningRaw, &warning); err != nil {
		return ""
	}
	return warning
}

func injectRunTestsCompileNote(raw []byte, compileWarning string) ([]byte, error) {
	fields := map[string]json.RawMessage{}
	if err := json.Unmarshal(raw, &fields); err != nil {
		return nil, err
	}
	if fields == nil {
		return nil, errors.New("run-tests response must be a JSON object")
	}
	noteText := runTestsCompileNote
	if compileWarning != "" {
		noteText = runTestsCompileNote + " " + compileWarning
	}
	note, err := json.Marshal(noteText)
	if err != nil {
		return nil, err
	}
	fields["CompileNote"] = note
	return json.Marshal(fields)
}

func writeRunTestsCompileNoteError(stderr io.Writer, connection unityipc.Connection, err error) {
	clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{
		ProjectRoot: connection.ProjectRoot,
		Command:     clicore.RunTestsCommandName,
	})
}
