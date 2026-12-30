# run-tests in both modes

`uloop run-tests --test-mode All` compiles once, runs the EditMode tests and then the PlayMode tests, and returns when both are done, with one answer.

```bash
uloop run-tests --test-mode All
uloop run-tests --test-mode All --filter-type class --filter-value PlayerTests    # whichever mode has the class
uloop run-tests --test-mode All --rerun-failed
```

- The PlayMode tests run also when EditMode tests failed. They are left out when the EditMode run did not get to its end, such as after a timeout.
- A mode in which the filter selects no test is skipped, and Unity does not enter Play Mode for one.
- `--affected` covers both modes without `--test-mode`. Every other run without `--test-mode` is an EditMode run, also `--rerun-failed`: after a run in both modes, pass `--test-mode All` again to rerun the failures of both.
- `--timeout-seconds` counts for each mode, so the command can take twice as long.
- `--list-only` lists the tests of both modes, each in a file of its own.
- When Unity refuses the request for one mode, neither runs.

## Response

```json
{
  "Success": false, "Status": "Failed", "Message": "2 of 9 tests failed: 1 EditMode, 1 PlayMode.",
  "TestCount": 9, "PassedCount": 7, "FailedCount": 2,
  "FailedTests": [
    {"TestMode": "EditMode", "FullName": "MyGame.Tests.PlayerTests.Jump", "Message": "…", "File": "Assets/Tests/PlayerTests.cs", "Line": 12},
    {"TestMode": "PlayMode", "FullName": "MyGame.PlayTests.DoorTests.Opens", "Message": "…", "File": "Assets/PlayTests/DoorTests.cs", "Line": 20}
  ],
  "Modes": {
    "EditMode": {"Status": "Failed", "TestCount": 6, "XmlPath": "…"},
    "PlayMode": {"Status": "Failed", "TestCount": 3, "XmlPath": "…"}
  }
}
```

The fields are those of `references/response-fields.md`, or of `references/test-list.md` for a list, with these differences:

- `Success`, `Status` (string): Those of the mode with the more serious outcome: a failure is not hidden by the other mode, and a mode without tests does not hide the results of the other
- `Message` (string): What happened in both modes, with the numbers for each
- `TestCount`, `PassedCount`, `FailedCount`, `SkippedCount`, `InconclusiveCount` (number): The sums of both modes
- `FailedTests`, `FailedSuites`, `InconclusiveTests` (array, optional): Those of both modes, up to 10 from each mode; every entry has its `TestMode`
- `ClearedPausePointIds` (string[], optional): Those that either mode cleared
- `Modes` (object): For `EditMode` and `PlayMode` the remaining fields of its own answer, such as `Status`, the numbers, `Message`, `XmlPath`, `SkippedTests`, or `ListPath`, without the empty ones. A mode without tests has only `Status` and `TestCount`, unless the other has none either.

When the request for the PlayMode tests fails, stdout still has the results of the EditMode tests, with `Status` `ExecutionFailed`, and the error is on stderr.
