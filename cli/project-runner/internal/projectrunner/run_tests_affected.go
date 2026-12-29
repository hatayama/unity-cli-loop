package projectrunner

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/tooldocs"
	"github.com/hatayama/unity-cli-loop/common/ui"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/project-runner/internal/affectedtests"
)

const (
	getScriptAssembliesCommandName = "get-script-assemblies"
	// removedScriptsParam names the scripts whose former assembly Unity is to tell.
	removedScriptsParam = "RemovedScripts"

	// runTestsAffectedClassesParam names the classes whose tests Unity is to run. Without it Unity runs every test.
	runTestsAffectedClassesParam = "AffectedClasses"

	// maxNamesSize leaves room for the other parameters below the 1 MB that Unity accepts in one request.
	maxNamesSize = 900_000
)

// runTestsOptionsThatChooseTests cannot go with --affected, which chooses them itself.
var runTestsOptionsThatChooseTests = []string{"filter-type", "filter-value", "rerun-failed"}

// affectedTestsRun is one `run-tests --affected` command.
type affectedTestsRun struct {
	connection unityipc.Connection
	// since is the revision to compare with; empty for the last commit.
	since string
	// args are the options for Unity.
	args        []string
	skipCompile bool
	startPath   string
	stdout      io.Writer
	stderr      io.Writer
}

// extractRunTestsAffectedFlags takes --affected and --since out of args and returns the rest for Unity.
func extractRunTestsAffectedFlags(args []string) (remaining []string, isAffected bool, since string, err error) {
	rest, values, err := extractOneShotFlags(args, tooldocs.RunTestsSinceFlagName)
	if err != nil {
		return nil, false, "", err
	}
	for index, arg := range rest {
		if !isPausePointFlag(arg, tooldocs.RunTestsAffectedFlagName) {
			remaining = append(remaining, arg)
			continue
		}
		flag, err := parseToolFlag(arg)
		if err != nil {
			return nil, false, "", err
		}
		if err := checkBooleanFlag(flag, rest, index); err != nil {
			return nil, false, "", err
		}
		isAffected = true
	}

	since = values[tooldocs.RunTestsSinceFlagName]
	if !isAffected && since != "" {
		return nil, false, "", oneShotArgumentError(clicore.RunTestsCommandName, "--"+tooldocs.RunTestsSinceFlagName,
			"--since needs --affected, because it only says what the changes are compared with.",
			"Add `--affected` to run the tests that the changes since then can affect, or drop `--since`.")
	}
	if isAffected {
		err = checkRunTestsOptionsFitAffected(remaining)
	}
	return remaining, isAffected, since, err
}

func checkRunTestsOptionsFitAffected(args []string) error {
	for _, name := range runTestsOptionsThatChooseTests {
		if hasFlag(args, name) {
			return oneShotArgumentError(clicore.RunTestsCommandName, "--"+name,
				fmt.Sprintf("--affected chooses the tests itself, so it cannot be combined with --%s.", name),
				fmt.Sprintf("Drop `--%s`, or drop `--affected`.", name))
		}
	}
	return nil
}

// execute finds what the changed files can affect and has Unity run those tests.
func (run affectedTestsRun) execute(ctx context.Context) int {
	changes, err := affectedtests.FindChanges(ctx, run.connection.ProjectRoot, run.since)
	if err != nil {
		return run.fail(err)
	}
	compileNote := ""
	// Why no compile without a change: no test runs then.
	if changes.FileCount() > 0 && !run.skipCompile {
		note, exitCode, isDone := compileBeforeTests(ctx, run.connection, run.args, run.startPath, run.stdout, run.stderr)
		if isDone {
			return exitCode
		}
		compileNote = note
		ctx = withEarlierWork(ctx, runTestsAfterCompileWork)
		// Once more, because the import before the compile can write files too, such as generated scripts.
		changes, err = affectedtests.FindChanges(ctx, run.connection.ProjectRoot, run.since)
		if err != nil {
			return run.fail(err)
		}
	}

	selection, isFound := run.findSelection(ctx, changes)
	if !isFound {
		return 1
	}
	return run.send(ctx, changes, selection, compileNote)
}

// findSelection has Unity describe the project and finds what the changes can affect. It writes a failure to stderr.
func (run affectedTestsRun) findSelection(ctx context.Context, changes affectedtests.Changes) (affectedtests.Selection, bool) {
	if changes.FileCount() == 0 {
		return affectedtests.Selection{Classes: []string{}}, true
	}
	project, isAnswered := run.askForProject(ctx, changes.RemovedScripts())
	if !isAnswered {
		return affectedtests.Selection{}, false
	}
	selection, err := changes.Select(project)
	if err != nil {
		run.fail(err)
		return affectedtests.Selection{}, false
	}
	if len(takeNamesThatFit(selection.Classes)) < len(selection.Classes) {
		selection.WholeSuiteReason = fmt.Sprintf(
			"The change can affect %d classes, more than one request to Unity can name.", len(selection.Classes))
	}
	return selection, true
}

func (run affectedTestsRun) askForProject(ctx context.Context, removedScripts []string) (affectedtests.Project, bool) {
	spinner := clicore.NewToolSpinner(run.stderr, clicore.RunTestsCommandName)
	outcome, err := sendWithTransientConnectionRetry(
		ctx,
		run.connection,
		getScriptAssembliesCommandName,
		// The selection takes every test for a script that Unity was not asked about.
		map[string]any{removedScriptsParam: takeNamesThatFit(removedScripts)},
		ui.NewSpinnerProgressFunc(spinner, "Finding the affected tests..."),
	)
	spinner.Stop()
	if err != nil {
		clierrors.WriteToolFailure(run.stderr, err, outcome, run.errorContext())
		return affectedtests.Project{}, false
	}
	project := affectedtests.Project{}
	if err := json.Unmarshal(outcome.Result, &project); err != nil {
		run.fail(fmt.Errorf("the list of script assemblies is not readable: %w", err))
		return affectedtests.Project{}, false
	}
	return project, true
}

// send has Unity run the tests of the selection, and prints its answer with what was selected.
func (run affectedTestsRun) send(
	ctx context.Context,
	changes affectedtests.Changes,
	selection affectedtests.Selection,
	compileNote string,
) int {
	params, isResolved := resolveDynamicToolParams(run.connection, clicore.RunTestsCommandName, run.args, run.startPath, run.stderr)
	if !isResolved {
		return 1
	}
	if selection.WholeSuiteReason == "" {
		params[runTestsAffectedClassesParam] = selection.Classes
	}
	result := runToolExecution(ctx, run.connection, clicore.RunTestsCommandName, params, run.stderr)
	if len(result.result) == 0 {
		return result.exitCode
	}
	answer, err := run.describe(result.result, changes, selection, testModeOf(params))
	if err == nil && compileNote != "" {
		answer, err = attachToResponse(answer, runTestsCompileNoteField, compileNote)
	}
	if err != nil {
		return run.fail(err)
	}
	clicore.WriteJSON(run.stdout, answer)
	return result.exitCode
}

func (run affectedTestsRun) fail(err error) int {
	var comparison *affectedtests.ComparisonError
	if errors.As(err, &comparison) {
		option := tooldocs.RunTestsAffectedFlagName
		if run.since != "" {
			option = tooldocs.RunTestsSinceFlagName
		}
		err = oneShotArgumentError(clicore.RunTestsCommandName, "--"+option, comparison.Message, comparison.NextAction)
	}
	clierrors.WriteClassifiedError(run.stderr, err, run.errorContext())
	return 1
}

func (run affectedTestsRun) errorContext() clierrors.ErrorContext {
	return clierrors.ErrorContext{ProjectRoot: run.connection.ProjectRoot, Command: clicore.RunTestsCommandName}
}

// takeNamesThatFit returns the names, from the first one on, that one request to Unity can carry.
func takeNamesThatFit(names []string) []string {
	size := 0
	for index, name := range names {
		size += len(name) + len(`"",`)
		if size > maxNamesSize {
			return names[:index]
		}
	}
	return names
}
