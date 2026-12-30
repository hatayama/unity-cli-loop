# Both Test Modes Run as Two Requests

Date: 2026-12-30

## Decision

`uloop run-tests --test-mode All`, and `--affected` without a mode, send Unity one request for the EditMode tests and
one for the PlayMode tests. The project runner joins the two answers. In Unity a request still runs the tests of one
mode, and `All` is refused there.

- Unity checks both requests first, and then the project compiles once. A request that Unity refuses therefore does not
  leave half of the tests done.
- The PlayMode tests run whatever the EditMode tests found, unless that run did not get to its end.
- The answer has the fields of a run in one mode, so a caller reads it the same way. `Success` and `Status` are those
  of the more serious outcome. The rest of each answer is under `Modes`.

Without `--test-mode`, only `--affected` covers both modes: it is there so that a caller need not know which tests a
change can affect. Every other run stays an EditMode run, which does not take the Editor into Play Mode unasked.

## Context

A caller that wanted all tests had to send two commands and put the results together. One that ran only the first
missed the failures of the other mode, and a test named in the wrong mode was not found.

## Rejected Alternatives

- **One request that Unity runs in both modes.** The older Test Framework versions run only the EditMode tests of such
  a request. A result that is recovered after a domain reload belongs to one run of one mode. And when the PlayMode run
  does not end, the results of the EditMode tests would be lost with it.
- **Start the tests and return at once.** Other commands could then work while the tests run, but every caller would
  have to ask for the results in a loop. A caller that has something else to do can run the command in the background.

## Consequences

- `--timeout-seconds` counts for each mode, so the command can take twice as long.
- Between the two requests the Editor is free, and a command that waits can run there. The PlayMode tests then wait for
  it, as described in [ADR 0027](0027-a-command-waits-for-the-running-one.md).
- When the second request fails, stdout has the results of the EditMode tests, and stderr has the error.

## Reversal Condition

Reopen this when every supported Test Framework version runs both modes in one request and reports them together, also
across a domain reload.
