---
name: uloop-run-tests
toolName: run-tests
description: "Run Unity Test Runner and report detailed results: all tests, a filter, or only those that the changed files can affect (--affected); or list the tests and categories that exist (--list-only). Use for EditMode/PlayMode tests or failure diagnosis; for runtime behavior the tests do not exercise, use pause-point (trace) or record-video."
---

# uloop run-tests

Execute Unity Test Runner. When a test or suite fails or a test ends inconclusive, NUnit XML results with messages and stack traces are saved; read the file at `XmlPath` for detailed diagnosis.

After an edit, `uloop run-tests --affected` runs the test classes that the change can reach instead of the whole suite. It compares the files with the last commit, or with where the branch left `--since`, and reads from the code what uses the changed types. `Affected` in the answer counts the selected tests and names changed scripts that no test reaches. What it selects and can miss: `references/affected-tests.md`.

`uloop run-tests` compiles pending script changes before running tests. Pass `--skip-compile` only while validating active hot-reload patches, because the compile clears them; otherwise let it surface errors and run against current scripts.

That compile follows the `uloop compile` rules: when it has not started after 10 seconds, uloop brings the Editor to the front once; after 60 seconds it returns `COMPILE_NOT_STARTED` instead of running tests (click inside the Unity window, then rerun).

Even with `--skip-compile` a run can discard the patches: script edits imported during it are compiled when the test runner releases its assembly lock, and that domain reload wipes them, although the tests ran patched, and can end the request. The `Warning` in the answer appears whenever patches were live at the start and does not say whether they survived: check `uloop hot-reload --status`, then re-apply `uloop hot-reload` or bake the edits in with `uloop compile`.

Before executing tests, `uloop run-tests` handles unsaved loaded Scene and Prefab Stage changes according to `--unsaved-changes` (default `save`): `save` writes them first, `fail` stops if any remain, and `discard` reloads disk state so tests run against saved files. Untitled scenes cannot be discarded and fail. If the chosen mode cannot proceed, it returns `Success: false`, keeps `TestCount` at `0`, lists the items in `Message`, and does not start the Unity Test Runner.

Stop Play Mode first: tests of either mode are refused in Play Mode, and PlayMode tests also while the Editor is paused outside it. `uloop control-play-mode --action Stop` ends both states. These refusals and filter errors come before the compile.

Active pause points and their code patches are removed before the tests run; `ClearedPausePointIds` lists them.

`NoTestsFound` means zero tests matched — not a test failure. Check `NoTestsFoundExplanation` and `Message` for asmdef hints. When an unfiltered run finds no tests and the project has no test assembly for the TestMode, `ProposedTestAsmdef` carries a ready-to-write `.asmdef`: save `Content` at `AssetPath`, move the test scripts under that folder, then compile and rerun.

`Status: Inconclusive` means no test failed but at least one could not meet an `Assume`; `Success` is `false`, as Unity's batchmode test run also fails for it. `InconclusiveTests` names them with the assumption's message. A test that cannot run in this environment should call `Assert.Ignore` so it reports as skipped.

## Usage

```bash
uloop run-tests [options]
```

## Parameters

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `--test-mode` | string | `EditMode` | Test mode: `EditMode`, `PlayMode` |
| `--filter-type` | string | `all` | Filter type: `all`, `exact`, `regex`, `assembly`, `class`, `category`. Every type except `all` needs `--filter-value` |
| `--filter-value` | string | - | Filter value (test name, pattern, assembly, class, or category name). An error without `--filter-type`, as is a regex .NET cannot parse |
| `--affected` | flag | - | Run only the tests that the files changed since the last commit can affect, uncommitted and new files included. Needs git. Cannot be combined with `--filter-type`, `--filter-value`, or `--rerun-failed` |
| `--since` | string | - | With `--affected`: compare with the commit where the current branch left this branch, tag, or commit, instead of the last commit |
| `--list-only` | flag | - | List the tests the filter selects, and their categories, without running any. Cannot be combined with options that only affect a run |
| `--unsaved-changes` | string | `save` | `save` writes unsaved Scene/Prefab Stage changes; `fail` stops if any remain; `discard` reloads disk state (Untitled scenes fail) |
| `--skip-compile` | flag | - | Skip the CLI-side compile before running tests; use only while validating active hot-reload patches |
| `--timeout-seconds` | integer | `600` | Maximum seconds to wait for RunFinished before canceling the await (max `1500`). Increase for long suites; on timeout the Test Runner may still be running until stop handling lands |
| `--respect-enter-play-mode-settings` | flag | - | PlayMode only: keep the project's Enter Play Mode settings instead of forcing Domain Reload off. A Domain Reload during the run is survived; the result is recovered after the reload. Use for projects whose libraries require a Domain Reload on Play entry. |
| `--rerun-failed` | flag | - | Rerun only the tests that failed or were inconclusive in the most recent completed run of the same --test-mode (whole fixtures for a failed OneTimeSetUp/OneTimeTearDown). Cannot be combined with --filter-type or --filter-value |
| `--log-stack-traces` | flag | - | Leave the project's log stack trace settings in place during the run. By default `run-tests` turns them off to save Editor memory. Assertion and thrown-exception failures keep their location either way. |

By default PlayMode still forces Domain Reload off. With `--respect-enter-play-mode-settings`, a Domain Reload may run and the command takes longer; pause-point and hot-reload notes are omitted from a result recovered after reload. Canceling the CLI (Ctrl-C) does not stop the Unity-side run on this path.

exact matches the full test name (Namespace.Class.Method). class runs every test of one class by bare or namespace-qualified name; the name is matched literally and whole, so `PlayerTests` does not run `EnemyPlayerTests`. regex matches a .NET regex against full test names, e.g. --filter-type regex --filter-value '^MyGame\.Tests\.'. category runs the tests whose own, fixture, or assembly `[Category]` is exactly that name (case-sensitive); `Uncategorized` selects tests without one.

Use `--list-only` to look up test, assembly, or category names, or to check what a filter selects. It compiles like a run but changes no scene and no `--rerun-failed` record. The answer has `TestCount`, `Categories` with counts, the first 20 `TestNames`, and `ListPath`, a JSON file to search with one test per line: see `references/test-list.md`.

Unity log stack traces are off during a run, so a failure raised only by a logged error or exception has no `File` or `Line`, and a test that reads a log's stack trace fails; pass `--log-stack-traces` then. Details: `references/log-stack-traces.md`.

`--rerun-failed` reads the record that every completed run writes for its test mode, filtered or not; one that timed out or was cancelled leaves none. With nothing recorded as failed it returns `Status: NothingToRerun` without running; to tell a flaky test from a real failure, run `--rerun-failed` again after a failure.

## Output

Returns JSON. `Success`, `Status`, `Message`, `FailedTests` (up to 10), and `XmlPath` (set when a test or suite failed or was inconclusive) are usually enough; every field is described in `references/response-fields.md`, and the XML file in `references/xml-results.md`.
