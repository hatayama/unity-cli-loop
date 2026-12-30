package projectrunner

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/tooldocs"
	"github.com/hatayama/unity-cli-loop/common/ui"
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
	*testsRun
	// since is the revision to compare with; empty for the last commit.
	since string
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
	// Why no check and no compile without a change: no test runs then.
	if changes.FileCount() > 0 {
		prepared, exitCode, isDone := run.prepare(ctx)
		if isDone {
			return exitCode
		}
		ctx = prepared
	}
	if run.compileNote != "" {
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
	return run.runSelection(ctx, changes, selection)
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

// runSelection has Unity run the tests of the selection, and prints the answer with what was selected.
func (run affectedTestsRun) runSelection(ctx context.Context, changes affectedtests.Changes, selection affectedtests.Selection) int {
	requests, isResolved := run.resolve()
	if !isResolved {
		return 1
	}
	if selection.WholeSuiteReason == "" {
		for _, params := range requests {
			params[runTestsAffectedClassesParam] = selection.Classes
		}
	}
	results := run.send(ctx, requests)
	report, err := run.describe(results, changes, selection)
	if err != nil {
		return run.fail(err)
	}
	return run.print(results, report)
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
	return run.testsRun.fail(err)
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
