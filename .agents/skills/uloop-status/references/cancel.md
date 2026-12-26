# uloop cancel

Cancel the uloop command that holds the Editor's command slot, from another terminal or after the waiting command was given up on.

## When to Use

- Every command is rejected with `UNITY_SERVER_BUSY`, `uloop status` keeps reporting `Busy`, and the running command shows no sign of finishing.
  `MAIN_THREAD_BLOCKED`, and a `BLOCKED_BY_DIALOG` whose Message says the command `was not run` (follow its `NextActions`), mean the command never ran and released its hold on the slot (one that says the command `had already started` does not: the command keeps the slot until it finishes once the dialog is closed, so run `uloop status` after closing the dialog to see when it is free), so `uloop cancel` is not needed for it (an `execute-dynamic-code` run sharing the slot may still hold it).
- A command you started does not return, for example an `execute-dynamic-code` snippet that awaits something that never completes.

## Usage

```bash
uloop cancel
uloop cancel --project-path <path>
```

It takes no other options. It answers while Unity is busy and while a command blocks Unity's main thread, within about a second.

## Output

Returns JSON with:

- `Outcome`: what the cancel found
- `RunningToolName`, `RunningToolElapsedSeconds`: the command that held the slot; `null` for `NothingRunning`
- `Stopped`: only for `Cancelled`; whether the command ended within a second of the cancel. Left out when the Editor stopped answering, for example during a domain reload
  - `true`: the command ended. Snippet code that ignores `ct` can still go on in the background
  - `false`: the command still holds the slot. `Message` says whether something blocks Unity's main thread, and `NextActions` how to wait
- `Success`: `false` only for `NotCancellable`

| Outcome | Meaning | Exit code |
|---------|---------|-----------|
| `Cancelled` | The running command was asked to stop | 0 |
| `NothingRunning` | No command held the slot | 0 |
| `NotCancellable` | The running command cannot be cancelled and keeps running | 1 |

When Unity cannot be reached, the error goes to stderr, nothing goes to stdout, and it exits 1. A Unity package too old to support `uloop cancel` answers with a `UNITY_RPC_ERROR` naming the unknown command.

## What Cannot Be Cancelled

`NotCancellable` covers only these:

- `compile` that waits for the domain reload (the default)
- `run-tests --test-mode PlayMode --respect-enter-play-mode-settings`
- a tool started by code inside the Editor (an extension or an Editor window), not by the CLI

A default EditMode `run-tests` and `compile --no-wait-for-domain-reload` can be cancelled.

## What the Waiting Command Gets

Most commands fail with `ErrorCode` `TOOL_CANCELLED` (not retryable). `execute-dynamic-code` instead returns its usual cancelled result; the `uloop-execute-dynamic-code` skill's `references/cancellation.md` describes it and what happens to a snippet that keeps running.

`Cancelled` also resumes Play Mode when the Editor is paused, whether a pause point or a manual pause holds it — the same as when the waiting CLI is killed.

## After Cancelling

With `Stopped: true` send the next command right away. Otherwise run `uloop status` and wait for `Ready` first: `Cancelled` means the command was asked to stop, not that it already stopped, and a tool that ignores its cancellation token keeps the slot until it returns on its own.

Code that blocks Unity's main thread keeps every other command from running too: one sent meanwhile fails with `MAIN_THREAD_BLOCKED`. The Editor is `Ready` again as soon as that code returns. Code that never returns, such as an endless loop, needs a restart with `uloop launch -r`.

If `uloop status` still names a cancelled `execute-dynamic-code` although the main thread runs, send any other tool command (such as `uloop get-logs`). Status only reads the slot, but a tool command takes it back 5 seconds after it first finds it held, and the CLI retries through those 5 seconds.
