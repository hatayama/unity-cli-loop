# run-tests --list-only

`uloop run-tests --list-only` answers which tests exist and runs none. It takes `--test-mode`, every `--filter-type`, `--affected` and `--since`, `--skip-compile`, and `--timeout-seconds` (how long to wait for Unity's list). Options that only affect a run are refused.

```bash
uloop run-tests --list-only --test-mode PlayMode
uloop run-tests --list-only --filter-type category --filter-value Smoke
```

## Response

- `Success` (boolean): `false` when no test was found or the request failed
- `Status` (string): `Listed`, `NoTestsFound`, `NothingAffected` (`--affected` found no test; `Success` is `true`), or `ExecutionFailed`
- `Message` (string): Summary; says so when `TestNames` or `Categories` was cut off
- `TestCount` (number): Tests the filter selects, including explicit and ignored ones. `--affected` leaves out the explicit ones, as its run does, unless `WholeSuiteReason` says that the change can affect any test.
- `Categories` (array): `Name` and `TestCount` of up to 50 categories, those with the most tests first. A test counts for each of its categories.
- `TestNames` (string[]): The first 20 full names
- `ListPath` (string): JSON file with every listed test
- `CompileNote` (string, optional): As for a run
- `Affected` (object, optional): As for a run with `--affected`: `references/affected-tests.md`

With `--test-mode All`, and with `--affected` without a mode, `TestCount` is the sum of both modes, and `Modes` has `TestCount`, `Categories`, `TestNames`, and `ListPath` for each: `references/both-modes.md`.

When a filter matches nothing, `Message` says how many tests it matches in the other mode. When it matches none there either, the answer carries the fields a run reports for it instead of `Categories`, `TestNames`, and `ListPath`: `FilterType`, `FilterValue`, `UnfilteredTestCount`, and `UnfilteredTestNames`, or `UnfilteredCategories` for a category filter.

## List file

Saved to `{project_root}/.uloop/outputs/TestLists/<timestamp>_<id>.json`; the newest 20 are kept. It has `TestMode`, `TestCount`, `Categories`, and `Tests`, with one test per line:

```json
{"FullName":"MyGame.Tests.PlayerTests.Jump","Assembly":"MyGame.Tests","Categories":["Smoke"],"Explicit":false,"Ignored":false}
```

- `FullName`: The name `--filter-type exact` takes
- `Categories`: Those of the test, its fixtures, and its assembly; `Uncategorized` when there is none
- `Explicit`: The test or a fixture around it has `[Explicit]`. An `assembly`, `class`, or `category` filter that selects it runs it, and so does an `exact` or `regex` filter that matches the test or that fixture. A run without a filter, with a filter that starts with `!`, or with a name filter that matches only a suite around the `[Explicit]` one skips it.
- `Ignored`: The test or a fixture around it has `[Ignore]`. A run always skips it.
