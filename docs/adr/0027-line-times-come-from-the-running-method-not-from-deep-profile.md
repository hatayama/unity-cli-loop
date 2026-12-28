# Line Times Come From Instrumenting the Running Method, Not From Deep Profile

Date: 2026-12-28

## Decision

`uloop profile` measures frames with Unity's Profiler as the user has it set up: it never turns Deep Profile on.
When a caller wants to know which part of one method takes the time, `uloop profile --lines <Type.Method>`
instruments that method in the running game, through `LineTimingSession`, and puts it back afterwards.

## Context

The Profiler records Unity's own items and the methods Unity calls: `Update`, a coroutine, an event function. It
names the method that made a frame slow, but a method of a few hundred lines that calls twenty others is one item.
The next question of a caller who is about to change the code is always where in it the time goes.

The caller is usually in the middle of a running game, in the state that is slow. Reaching that state again can take
minutes, and it is lost with the domain.

## Rejected Alternatives

- **Deep Profile.** It is switched on for the whole domain and needs a domain reload, which ends the state of the game
  that is being looked at. It then instruments every managed method, so a method that makes many small calls looks
  far slower than it is, and frames take several times longer. It also stops at methods: a loop with three expensive
  expressions stays one number.
- **`ProfilerMarker` or `Stopwatch` lines written by the caller.** This is what `--lines` replaces. It takes an edit, a
  compile or hot reload, a second edit to take them out, and a guess about where to put them.
- **Sampling the stack from another thread.** It needs no change to the method, but it was not tried: a method that is
  slow once in a few hundred frames gets too few samples to tell its lines apart.

## Consequences

- The game goes on in the state it is in, and only the named method and the project methods it calls are instrumented.
- Taking the time at every line costs time itself, so a very short line that runs very often looks more expensive than
  it is. `Share` says where the time goes; it is not the time the method takes without the measurement.
- Such a measurement has no frames. It does not use the Profiler, does not replace the measurement `--compare` reads,
  and refuses the options that only make sense for frames.
- A measurement of frames still says in its message when the user has Deep Profile on, because those times mislead.

## Reversal Condition

Reopen this when Unity can turn Deep Profile on for single methods without a domain reload, or when its Profiler
records times per source line.
