# A Command Waits for the Running One

Date: 2026-12-27

## Decision

A command that needs the Editor's single execution slot and finds it held waits until the running
command has finished, then runs, and answers as if it had been sent then. This holds for every
command, a second `execute-dynamic-code` included. The CLI does the waiting; the Editor keeps no
queue and still refuses at once.

- **One mechanism.** Every tool request goes through one send function, and the wait lives there.
  `hot-reload` uses the same wait and only adds its note and `Timing.EditorReadyWaitMs` to the answer.
- **How it waits.** The CLI asks the Editor's status once a second, which takes no slot and no main
  thread, and sends the request again once the slot is free and Unity neither compiles nor imports.
  When another waiting command got in first, it goes on waiting. There is no order among waiting
  commands.
- **What it says.** One line on stderr, as soon as the wait begins, names the running command and how
  to stop it. For a compile that Unity holds until Play Mode ends, it says that the compile starts only
  then and names the command that stops Play Mode. stdout stays the command's own answer. A command started by `--trigger` writes the line
  to the real stderr, because its captured stderr has to stay a readable error.
- **When it ends without running.** After 10 minutes the command answers `UNITY_SERVER_BUSY`, which
  names the command that still runs and how long this one waited. When the Editor exits, a modal
  dialog holds it, or the caller interrupts, the wait ends with the error each of these has anyway.
  A command that already did something in Unity before the request that waits, such as the compile of
  `run-tests` or the start of a one-shot recording, says so instead of saying that it did not run.
- **A state that waiting cannot end** is given up on after 10 seconds: Play Mode paused under the
  running command, and a compile Unity holds until Play Mode ends. Only another command ends these,
  and the caller cannot send it while it waits for this one.
- **Nothing runs twice.** Only the refusal of the request itself is waited on, because Unity refuses
  before any tool code runs. A busy answer that names another requested tool comes from a tool that
  had started and called that other tool, so it is handed back.
- **A trigger that still waits when the pause-point wait settles** is called off: it is never sent,
  and the answer says so. Once Unity took a request of the trigger, such as the start of a recording, it
  is neither called off nor reported as never run.

In the Editor, a second `execute-dynamic-code` used to enter the slot beside the first and was refused
further in. Now it is refused at the slot like any other tool. The exception is a running snippet sent
with `--yield-to-foreground-requests`: a snippet that does not yield itself still enters beside it,
because that is what cancels it.

The Editor also resets the bundled tools before it creates a server, not once the server is ready. A
command that waited through a domain reload is sent as soon as the new server answers, and the later
reset took the runtime away from it.

## Context

A command sent while another one ran was tried again for 10 seconds and then failed. A second snippet
failed at once, with an ordinary failed result that looked like the snippet's own. Callers that send
commands side by side had to recognize two kinds of refusal and write their own waiting loop, which
either gave up too early or kept asking. `hot-reload` already waited for the running command, so one
command behaved differently from all others.

A cancelled `execute-dynamic-code` that ignores its token loses its slot 5 seconds after a tool request
first finds it held; a status request does not start that time. So the wait also sends the request
again every 5 seconds while `execute-dynamic-code` holds the slot.

## Considered Options

- **A queue inside Unity**: rejected. A domain reload destroys the queue with every request in it, and
  the running command is often the compile that causes the reload. A caller that goes away would leave
  its request behind to run later. The client that waits needs neither: it survives the reload, and
  it stops waiting by exiting.
- **Refusing at once and leaving the wait to the caller**: rejected. Every caller would have to write
  the same loop, and the CLI knows better than the caller when the slot is free.
- **Sending the request again at a fixed interval, without asking the status**: rejected. It cannot
  tell a running command from a paused or exited Editor, and every attempt costs Unity a request.
- **Waiting the full 10 minutes in a paused Play Mode**: rejected. The command that resumes Play Mode
  would wait as well.
- **An option that turns the wait off**: left out. A caller that does not want to wait asks
  `uloop status` first.

## Consequences

- Up to a second can pass between the end of the running command and the start of the waiting one.
- A caller with a time limit of its own has to allow for the wait. Its interrupt ends the wait, and
  nothing runs afterwards.
- `--timeout-seconds` of a command does not include the wait before the command runs. For `compile`,
  a wait longer than that limit uses up the time in which a request lost in a domain reload is sent
  again, so such a request is reported instead of being repeated.
- A running command that never finishes holds the others for up to 10 minutes. `uloop cancel` ends
  most of them, and the line on stderr says so.
- `status`, `cancel`, the dialog commands, and the pause-point status do not take the slot and answer
  as before.

## Revisit When

- Waiting commands have to run in the order they were sent.
- Callers report the second between two commands as a real cost.
- A command that has to answer while another runs takes the slot today.
