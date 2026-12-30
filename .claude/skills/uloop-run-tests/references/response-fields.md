# run-tests response fields

The answer of `--list-only` has its own fields: `references/test-list.md`. How a run in both modes joins the fields: `references/both-modes.md`.

Returns JSON with:

- `Success` (boolean): Whether every test passed or was skipped; `false` when a test or suite failed or a test was inconclusive
- `Status` (string): Machine-readable execution status such as `Passed`, `Failed`, `Inconclusive`, `NoTestsFound`, `ExecutionFailed`, `NothingToRerun` (`--rerun-failed` found nothing to rerun; `Success` is `true`), or `NothingAffected` (`--affected` found no test to run; `Success` is `true`)
- `HasFailures` (boolean): Whether any discovered test or suite failed
- `Message` (string): Summary message. When a failure has no `File` or `Line`, or the failure list was cut off and may hide one, and the run did not use `--log-stack-traces`, it also names the rerun command that keeps the project's stack trace settings. That adds them unless the project has stack traces off for that log type. A result recovered after a Domain Reload does not carry this, because that run keeps its stack traces. When only tests of the other mode match the filter, `Message` has their number and the `--test-mode` that runs them; after `--rerun-failed` it also names failures recorded for the other mode.
- `NoTestsFound` (boolean): Whether Unity Test Runner discovered zero matching tests
- `NoTestsFoundExplanation` (string): Agent-facing explanation when `NoTestsFound` is true; empty otherwise. When `--rerun-failed` finds that every recorded test was renamed or removed, it says that instead of the test-assembly advice.
- `CompletedAt` (string): ISO timestamp when the run finished
- `TestCount` (number): Total tests executed
- `PassedCount` (number): Passed tests
- `FailedCount` (number): Failed tests
- `SkippedCount` (number): Skipped tests
- `InconclusiveCount` (number): Inconclusive tests (an `Assume` was not met)
- `XmlPath` (string or null): Path to NUnit XML result file. `null` when no XML was saved (typically on `Success: true`); set only when a test or suite failed or a test was inconclusive and the file exists on disk.
- `ClearedPausePointIds` (string[], optional): IDs of pause points that were cleared before test execution. Omitted from JSON when no pause points were active.
- `FailedTests` (array, optional): Up to 10 failed leaf tests with `FullName`, `Message`, and when the stack trace contains a path:line location, `File` and `Line`. Omitted when no tests failed. When `FailedCount` is greater than 10, `Message` ends with `first 10 of N failures listed; see XmlPath for full results.`
- `SkippedTests` (string[], optional): Up to 10 full names of skipped leaf tests. Omitted when no tests were skipped. When `SkippedCount` is greater than 10, only the first 10 names are listed.
- `InconclusiveTests` (array, optional): Up to 10 inconclusive leaf tests with `FullName` and `Message`. Omitted when no test was inconclusive. When `InconclusiveCount` is greater than 10, only the first 10 are listed; the XML at `XmlPath` has every message.
- `FailedSuites` (array, optional): Up to 10 suites that failed outside their tests (e.g. a `OneTimeSetUp` or `OneTimeTearDown` threw), with the `FailedTests` fields. The run is `Failed` even when `FailedCount` is 0. Omitted when none.
- `ProposedTestAsmdef` (object, optional): `AssetPath` and `Content` of a ready-to-write test `.asmdef` (test-assembly wiring plus references to the project's assemblies under test). Present only when an unfiltered run found no tests and no test assembly exists for the TestMode.
- `FilterType`, `FilterValue`, `UnfilteredTestCount` (optional): The filter that matched nothing, and how many tests exist without it. Present only with `NoTestsFound` and a filter that matches no test of the other mode either.
- `UnfilteredTestNames` (string[], optional): The first 20 tests that exist without that filter
- `UnfilteredCategories` (array, optional): Instead of the names for a category filter, `Name` and `TestCount` of up to 50 categories that exist, those with the most tests first
- `CompileNote` (string, optional): States that the automatic compile ran and succeeded first and names `--skip-compile` as the opt-out. When the compile response carried a Warning (for example active hot-reload changes dropped by the domain reload) or loaded edited packages, the note repeats that. Omitted when `--skip-compile` was passed; a failed compile returns the compile error response instead.
- `Affected` (object, optional): What `--affected` compared and selected, described in `references/affected-tests.md`. Omitted on other runs.
- `RerunTargetCount` (number, optional): Number of tests and fixtures a `--rerun-failed` run asked Unity to run. Omitted on other runs.
- `RerunSourceCompletedAt` (string, optional): `CompletedAt` of the recorded run whose failures `--rerun-failed` reran. Omitted on other runs.

The last two are absent when `--respect-enter-play-mode-settings` entered Play Mode with a Domain Reload: the result is then recovered after the reload (see `Warning`), and a rerun whose recorded tests are all gone reports the generic no-tests message.

## XML Result File

Saved to `{project_root}/.uloop/outputs/TestResults/<timestamp>.xml`. What it records, including failed suites: `references/xml-results.md`.
