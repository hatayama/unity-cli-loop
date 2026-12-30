# Saved Edits Go Live by Comparison, and Commands Wait for Them

Date: 2026-12-30

## Decision

`uloop hot-reload --on-save on` lets saved scripts go live by themselves in Play Mode. It is off by default, and the
switch belongs to one user of one project.

- **Files are compared, not watched.** Several times a second the package compares the write times of the project's
  scripts with those it saw last, reads the ones that differ, and compares them with the last compile. What was missed
  or refused shows up again in the next comparison.
- **A command waits for the saves before it.** Before the code of a tool runs, the Editor looks at the scripts once
  more and finishes the reload that is due. A command sent right after a save therefore never answers for the old code.
  `hot-reload` and `compile` read the saved scripts themselves, so they only wait for a reload that is going on.
  `--revert-all` waits like the others, so that it takes off everything that was saved before it.
- **Every answer says what is not live.** What hot reload refuses keeps its previous code, and the game goes on. Until
  the whole script is live, each answer names it with the reason, under `SavedEdits`. The Console says it once. An edit
  that only a compile can bring in, such as a changed field initializer, counts as not live too, although nothing was
  refused. While Unity compiles, nobody can look at the scripts, and each answer says that instead.
- **A refused script does not hold up the others.** Hot reload applies the scripts of an assembly together or not at
  all. Those that were only held up are reloaded without the refused ones, as long as that leaves out another one, so
  that a script that is broken for a while does not keep every other edit of its assembly out of the game.
- **A script can use what was saved before it.** Hot reload knows a new field or constant only from reading its script,
  and applies nothing for one that nobody uses. Every later reload of the assembly therefore reads such a script again,
  so that the declaration and its first use can be saved one after the other. It goes on reading it once the
  declaration is taken back, as only that shows which other script still uses it.
- **Nothing changes by itself in the middle of something.** While a command runs, or a recording, a replay, or a
  measurement is going on, a save waits for its end. A command that is sent meanwhile still gets the saves before it.
- **Too many changes at once are left to a compile.** More changed scripts than one reload can compare come from
  switching a branch rather than from an edit.
- **Unity's Auto Refresh is held for the whole Play Mode.** It would otherwise compile the first saved script as soon
  as the Editor gets the focus, which ends the state of the game. When Play Mode ends, Unity compiles as usual.

## Context

An agent had to run `hot-reload` after every edit and to remember it. A person who edits in an IDE had to go to a
terminal. Reloading on every save takes that step away, but only if nobody can mistake a result of the old code for a
result of the edit.

## Rejected Alternatives

- **File system events.** They can arrive late or not at all, so a comparison is needed as a safety net anyway. With the
  comparison alone there is one path to test, and its cost is bounded: it rests nine times as long as it took.
- **Reload after the save only, without holding commands back.** A command sent right after a save then runs on the old
  code, and its answer does not show that.
- **Reload in Edit Mode too.** Unity compiles there when it gets the focus, and no state of a game is lost by it.
- **On by default.** Code that changes under a running game has to be asked for.

## Consequences

- A command takes longer by one look at the scripts, and by the reload when one is due.
- While the mode is on, Unity imports no asset during Play Mode, textures and prefabs included. They come in after Play
  Mode, together with the compile.
- A new script is found in a folder that holds scripts, in the folders above it, and in new folders inside those. In an
  older folder without scripts it is not found. `hot-reload --files` brings it in, and it is compared like the others
  from then on.
- A Play Mode that a test run starts is left alone, so that a test does not see code change under it.

## Reversal Condition

Reopen the comparison when a project is so large that a save is noticed too late to be useful, or when Unity can be told
to leave only scripts alone during Play Mode.
