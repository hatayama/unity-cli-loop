# Reload on Save

`uloop hot-reload --on-save on` lets saved scripts go live by themselves in Play Mode, and `--on-save off` ends that. It
is off by default. The switch stays as it is until somebody changes it again: it is kept in `UserSettings/` for this
project and outlives the Editor. The user can switch it too, with "Hot reload on save" in the uloop settings window, so
read `--status` before you rely on it.

## Working with it

1. Switch it on and enter Play Mode.
2. Edit and save `.cs` files. No `hot-reload` call is needed.
3. Send the command that checks the result, right after the save. Every `uloop` command waits until the edits saved
   before it are live, and then runs.
4. Read `SavedEdits` in the answer. A file under `NotLive` still runs its previous code, so the result says nothing about
   that edit.

A reload on save can do what `uloop hot-reload` can do, with the same limits ([scope-and-limits.md](scope-and-limits.md)).
Files that are saved together go live together.

## `SavedEdits` in the answers

Any command can carry it while the mode is on. It is left out when there is nothing to say.

- `Applied`: files that went live since the last answer. `AppliedTotal` counts them when the list is cut.
- `NotLive`: `{ File, Reason }` for every saved file whose previous code still runs. It comes with every answer until the
  file is live. `NotLiveTotal` counts them when the list is cut.
- `Warnings`: what the reloads since the last answer warned about, as in the `Warnings` of `hot-reload`.
- `Message`: why saved edits are not even tried, and what to do.

`hot-reload` and `compile` read the saved files themselves, so they carry no `NotLive` there: their own fields say it.

## When a file is not live

The game goes on with the previous code. Fix the file and save it, or run `uloop compile`. The same content is not tried a
second time by itself, but it is tried again together with the next file that is saved, since that one can be what it was
missing.

More than 50 changed files, as after switching a branch, are not tried at all: `Message` says so. Run `uloop compile`.

## When nothing goes live by itself

- Outside Play Mode. Use `uloop compile` or `uloop hot-reload` as usual. When Play Mode ends, Unity compiles what was
  saved.
- In the Play Mode of a test run.
- While a command runs, or a recording, a replay, or a measurement (`record-video`, `replay-input`, `profile`) is going on.
  The save goes live after it, or before the next command you send meanwhile.
- After `--revert-all`, until the next save.
- For a new script in an older folder that had no script in it or below it. Pass that file with `--files` once.

While the mode is on, Unity's Auto Refresh is held during Play Mode, so other changed assets, such as textures and prefabs,
are not imported until Play Mode ends either.
