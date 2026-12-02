# A Started Command Is Looked Behind From a Short Stall

Date: 2026-12-02

## Decision

Each heartbeat of a request says whether the request's tool code has started (`toolCodeStarted` in
the heartbeat's `uloop` metadata). The flag is set per request, right after the request's first
main-thread switch succeeds and before the tool's own code runs, so a dialog that the tool's first
line opens is already inside a started command.

Unity sends a started request's heartbeat early, without waiting for the 10-second interval, once
per main-thread stall. The heartbeat loop checks every half second; when the stall reaches 1 second
it wakes the Editor loop, and when the main thread still has not run a second later and has been
still for 2 seconds, it sends the heartbeat (`RequestHeartbeat`). An idle Editor's loop that was only
sleeping runs within that second, so it sends nothing.

While the CLI waits for the answer, a heartbeat that says the tool code has started and reports a
main-thread stall of 2 seconds or more makes the CLI look for a dialog. It looks at most once per
dialog-check interval (10 seconds, 30 while a pause point holds), except that a stall shorter than
the time since the last look is a new one, because the main thread ran in between, and is looked
behind at once. The look asks the Editor's status and, for a busy Editor, looks at Unity's windows
from the same 2 seconds; `uloop status` itself keeps the 5 seconds the BUSY guidance uses. The look
runs apart from the wait's reading of the answer, so an answer that arrives during a look comes back
at once, as does an answer already read when the look stops the wait; a wait that ends without an
answer, such as a dropped connection, waits for a look still running. When the look finds a dialog, the CLI stops waiting with the existing `BLOCKED_BY_DIALOG`
answer whose Message says the command `had already started`.

- A heartbeat without the flag, or with it false, keeps the 35-second threshold: the request may
  still be waiting for the main thread, and Unity answers such a request as not run at 30 seconds
  (ADR 0020), or sooner after a report (ADR 0024). Unity sends no early heartbeat for it.
- A heartbeat from a Unity package that does not send the flag reads as not started, so that package
  keeps the 35-second threshold. The field is additive; the protocol version does not change.
- The 2 seconds is one value on both sides: `RequestHeartbeat.EarlyFrameStallSeconds` in the package
  and `startedCommandDialogStallThresholdSeconds` in the CLI.

## Context

A Save Scene prompt that an `execute-dynamic-code` snippet opened, for example through
`EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo`, was reported 41 to 50 seconds after it
opened (measured on macOS), and users saw agents sit for about a minute. Where uloop can look for
dialogs (macOS and Windows, or any system with Unity 6000.7 or later), dialogs found before sending or
while a request still waits for the main thread are answered within seconds (ADR 0024); the slow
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
- Carry the flag but keep the regular heartbeat and the 5-second look: rejected. The next regular
  heartbeat bounds the answer; measured on macOS, 11 seconds.
- Shorten the heartbeat interval: rejected. It also sets the heartbeat-silence limit (six missed
  heartbeats), and every request would send more frames all the time, where the early heartbeat goes
  out only when a started request stalls.
- Send the early heartbeat without waking the Editor loop first: rejected. An idle Editor's loop
  sleeps, so its stall grows while a started command awaits something with nothing wrong, and every
  such wait would be looked behind.

## Consequences

- A dialog that opens while a started command runs is reported about 3 seconds after it opens,
  where uloop can look for dialogs (macOS and Windows, or any system with Unity 6000.7 or later),
  instead of after 40 to 50. Measured on macOS: 3.1 seconds for a Save Scene prompt opened by the
  first lines of an `execute-dynamic-code` snippet.
- A dialog that opens inside a stall that had already begun, when the command's own main-thread work
  ran for a while before opening it, is looked behind at the next interval, up to about 10 seconds
  after the first look. Measured on macOS: a prompt opened after 6 seconds of work was reported about
  8 seconds after it opened.
- A started command whose main thread is still for 2 seconds or more without a dialog is looked
  behind once for that stall and then once per interval. On macOS a look starts `osascript` and takes
  about a second; the command itself is not slowed (a 2.3-second `Thread.Sleep` snippet answered in
  2.4 seconds). A 12-second `Thread.Sleep`, a 25-second snippet with a progress bar, a 15-second
  snippet followed by an asset import, and a compile with a domain reload were not reported as
  dialogs.
- The heartbeat loop of a request now checks twice a second; a check reads the stall counter.
- A heartbeat now carries one more field; an older CLI ignores it.

## Revisit When

- A look reports a window that is not a modal dialog during ordinary work inside a started command:
  raise the 2 seconds on both sides, or narrow what the look counts as a dialog.
- Agents still wait noticeably for a dialog opened inside a stall that had already begun: look again
  within the interval while a started command stays still.
