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
4. Read `SavedEdits` in the answer. A file under `NotLive` has an edit that is not live, so the result says nothing about
   that edit.

A reload on save can do what `uloop hot-reload` can do, with the same limits ([scope-and-limits.md](scope-and-limits.md)).
Files that are saved together go live together.

## `SavedEdits` in the answers

Any command can carry it while the mode is on. It is left out when there is nothing to say.

- `Applied`: saved files that went live since the last answer. `AppliedTotal` counts them when the list is cut. A file
  with nothing to apply is in neither list, such as one that only got a field. The file that uses the field can be saved
  later.
- `NotLive`: `{ File, Reason }` for every saved file with an edit that is not live. It comes with every answer until the
  whole file is live. `NotLiveTotal` counts them when the list is cut.
- `Warnings`: what else the reloads since the last answer warned about, such as a method of a file nobody saved that still
  runs an earlier body, because a name it uses is gone. A warning that stays true is said once, not with every save.
- `Message`: why saved edits are not even tried, and what to do. While Unity compiles or imports, it says that saved
  edits wait, whether there are any or not.

`hot-reload` and `compile` read the saved files themselves, so they carry no `NotLive` there: their own fields say it.

## When a file is not live

The game goes on with the previous code of what was refused. Fix the file and save it, or run `uloop compile`. The same
content is not tried a second time by itself, but it is tried again together with the next file that is saved, since that
one can be what it was missing. The other files of its assembly go live without it, unless they need it.

Some edits need a compile in any case: a changed field initializer, `const` or attribute, a new member of an enum, or a
removed Unity message or `override`, which the game goes on calling. `Reason` names them and says whether the other edits
of the file are live.

More than 50 changed files, as after switching a branch, are not tried at all: `Message` says so. Run `uloop compile`.

## When nothing goes live by itself

- Outside Play Mode. Use `uloop compile` or `uloop hot-reload` as usual. After Play Mode, Unity compiles what was saved
  as soon as its window has the focus; in the background, run `uloop compile`. What is live stays live until then.
- In the Play Mode of a test run.
- While Unity compiles or imports. A compile that Unity holds back until Play Mode ends lasts that long.
- While a command runs, or a recording, a replay, or a measurement (`record-video`, `replay-input`, `profile`) is going on.
  The save goes live after it, or before the next command you send meanwhile.
- After `--revert-all`, until the next save.
- For a new script in an older folder that had no script in it or below it. Pass that file with `--files` once; its later
  saves go live by themselves.

While the mode is on, Unity's Auto Refresh is held during Play Mode, so other changed assets, such as textures and prefabs,
are not imported before that compile either.
