package tooldocs

// run-tests accepts flags that exist only in the CLI: the project runner compiles before the run, and finds from git
// and the code which classes a change can affect. The Unity-side RunTestsSchema never describes them.
const (
	RunTestsAffectedFlagName      = "affected"
	RunTestsSinceFlagName         = "since"
	RunTestsSkipCompileFlagName   = "skip-compile"
	RunTestsSkipCompileOptionName = "--" + RunTestsSkipCompileFlagName
)

// RunTestsCLIOnlyOptions returns run-tests' CLI-only flags. A fresh slice is built per call so a caller that sorts or
// appends cannot mutate the shared table.
func RunTestsCLIOnlyOptions() []PausePointCLIOnlyOption {
	return []PausePointCLIOnlyOption{
		{
			FlagName: RunTestsAffectedFlagName,
			Type:     "boolean",
			Description: "Run only the tests that the changed files can affect, uncommitted and new files included. " +
				"Needs git. Not with --filter-type, --filter-value or --rerun-failed.",
		},
		{
			FlagName: RunTestsSinceFlagName,
			Type:     "string",
			Description: "With --affected: compare with the commit where the current branch left this branch, tag or " +
				"commit, instead of the last commit.",
		},
		{
			FlagName:    RunTestsSkipCompileFlagName,
			Type:        "boolean",
			Description: "Skip the automatic compile before running tests; use only while validating active hot-reload patches.",
		},
	}
}
