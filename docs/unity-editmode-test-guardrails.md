# Unity EditMode test guardrails

Do not add or keep Unity EditMode tests that can freeze the Editor. Read this
before adding or modifying Unity EditMode tests, especially anything touching
async execution, cancellation, threads, or dynamic-code runtime paths.

## Hard rules

- `uloop` is single-flight per Editor: a `run-tests` sent while another command runs waits for it to finish and then runs, so runs never overlap. A BUSY error means the running command did not finish within the wait limit; find out why instead of retrying in a loop.
- Do not add tests that rely on infinite waits, long-lived `TaskCompletionSource`, background fire-and-forget work, or cancellation handoff across domain reload boundaries.
- Avoid tests that intentionally cancel linked `CancellationTokenSource` instances while Unity may still dispose them during reload or teardown.
- Do not add Unity EditMode tests that use `Task.Run`, raw `Thread` work, or cross-thread coordination primitives such as `ManualResetEventSlim` unless the test is explicitly reviewed as unavoidable.
- Do not block the main thread inside Unity EditMode tests with `.Wait()`, `.Result`, `Task.WaitAll`, `Thread.Sleep`, or similar synchronous waiting APIs.
- Do not add Unity EditMode tests that execute real dynamic-code compile-and-run flows through `ExecuteDynamicCodeTool`, `DynamicCodeCompiler`, or similar end-to-end runtime paths when a pure unit test or compile-only test can cover the behavior.
- Do not add Unity EditMode tests that start nested test execution flows or any other long-running editor orchestration from inside a test body.
- Unity Test Framework (checked in 1.3.9 and 1.6.0) records an `async Task` test as passed when it ends Canceled. A leaked `OperationCanceledException` therefore makes the test pass silently. When a test awaits a value or a completion, make an unexpected cancellation fail the test: catch `OperationCanceledException` and call `Assert.Fail`, or check that the task's `Status` is `RanToCompletion`. Tests that expect a cancellation keep catching it with `try` / `catch` and then check the resulting state.

## High-risk patterns to avoid by default

- Disposing runtime objects while an async execution is still in flight
- Canceling an in-flight execution and then waiting for teardown on the same thread
- Tests that require editor-thread continuations while the test body is synchronously waiting
- Scheduling work onto background threads and then waiting for Unity main-thread continuations to complete
- Cross-thread registration/cancellation tests that depend on exact frame timing or teardown order
- Dynamic-code execution tests that compile code and then await timers, continuations, or runtime callbacks inside Unity EditMode
- Using `TaskCompletionSource` as a gate for execution/dispose races unless every completion path is guaranteed without Unity callbacks
- Assuming `[Timeout]` makes a test safe even when the runner itself can deadlock first

## Preferred approach and incident response

- Prefer pure unit tests for cancellation, dispose, and race-condition coverage. Only promote them to Unity EditMode after the logic is structured so the test completes without background leftovers or main-thread blocking.
- If a new test causes `uloop run-tests` to stall, immediately remove or disable that test instead of retrying the same suite repeatedly.
- If `Editor.log` shows messages such as `Attempted to call .Dispose on an already disposed CancellationTokenSource`, treat the latest cancellation-focused test changes as suspect first.
- If Unity freezes or stops responding to `uloop`, restart the Editor with `uloop launch -r` before attempting any further compile, test, or log commands.
