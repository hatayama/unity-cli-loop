# A Started Command Is Looked Behind From a Short Stall

Date: 2026-12-02

## Decision

Each heartbeat of a request says whether the request's tool code has started (`toolCodeStarted` in
the heartbeat's `uloop` metadata). The flag is set per request, right after the request's first
main-thread switch succeeds and before the tool's own code runs, so a dialog that the tool's first
line opens is already inside a started command.

While the CLI waits for the answer, a heartbeat that says the tool code has started and reports a
main-thread stall of 5 seconds or more makes the CLI look for a dialog, at most once per
dialog-check interval (10 seconds, 30 while a pause point holds). When the look finds one, the CLI
stops waiting with the existing `BLOCKED_BY_DIALOG` answer whose Message says the command
`had already started`.

- A heartbeat without the flag, or with it false, keeps the 35-second threshold: the request may
  still be waiting for the main thread, and Unity answers such a request as not run at 30 seconds
  (ADR 0020), or sooner after a report (ADR 0024).
- A heartbeat from a Unity package that does not send the flag reads as not started, so that package
  keeps the 35-second threshold. The field is additive; the protocol version does not change.
- The 5 seconds is the stall from which `uloop status` already looks behind a busy Editor
  (`dialogWatchStallThresholdSeconds`).

## Context

A Save Scene prompt that an `execute-dynamic-code` snippet opened, for example through
`EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo`, was reported 41 to 50 seconds after it
opened (measured on macOS), and users saw agents sit for about a minute. Dialogs found before sending
or while a request still waits for the main thread are answered within seconds (ADR 0024); the slow
case was a request whose tool code had started, because the heartbeat watch waited for a 35-second
stall to be sure the request had started, then for the next heartbeat. Unity already knew which
requests had started; the heartbeat did not carry it.

## Considered Options

- Infer "started" on the CLI side from the early report of ADR 0024, reading the absence of
  Unity's `main_thread_blocked` answer as a start: rejected. Unity also stays silent for a request it
  never fails early (a default `compile`, a PlayMode `run-tests` that keeps the Enter Play Mode
  settings) and when the main thread ran between the look and the report, so the silence does not
  mean the request started.
- Read the slot-level `RunningToolPhase` from the look: rejected. `execute-dynamic-code` runs share the
  command slot, so `Executing` there can be another run while this one still waits.
- Lower the 35-second threshold for every request: rejected. A request that has not started would be
  answered as `had already started`, and the agent would not run again a command that never ran.
- Shorten the heartbeat interval to detect sooner: deferred. The 10-second interval bounds this
  answer, but it also sets the heartbeat-silence limit (six missed heartbeats), and changing it is a
  separate decision.

## Consequences

- A dialog that opens while a started command runs is reported about 10 to 20 seconds after it opens,
  where uloop can look for dialogs (macOS and Windows, or any system with Unity 6000.7 or later),
  instead of after 40 to 50. Measured on macOS: 11 seconds for a Save Scene prompt opened by an
  `execute-dynamic-code` snippet.
- A started command whose main thread is busy for 5 seconds or more without a dialog is looked behind
  once per interval instead of from 35 seconds. On macOS a look starts `osascript` and takes about a
  second; the command itself is not slowed. A 25-second snippet with a progress bar, a 25-second
  `Thread.Sleep`, and a 15-second snippet followed by an asset import were not reported as dialogs.
- A heartbeat now carries one more field; an older CLI ignores it.

## Revisit When

- A look reports a window that is not a modal dialog during ordinary long work inside a started
  command: raise the threshold for started commands, or narrow what the look counts as a dialog.
- Agents still wait noticeably for a dialog in a started command: shorten the heartbeat interval
  (`UnityCliLoopServerConfig.HEARTBEAT_INTERVAL_SECONDS`) together with the heartbeat-silence limit.
