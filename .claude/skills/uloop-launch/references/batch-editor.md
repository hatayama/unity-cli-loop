# Batch Editors

`uloop launch --batch` starts Unity with `-batchmode` and keeps graphics enabled. It also passes `-ignorecompilererrors`, so a batch Editor with compile errors still starts (see `CompileErrorCount`).

## No window

Launch does not bring a batch Editor forward at startup, except a V2 Editor, which is focused once because its server start needs it.

Game View captures work without a window: `screenshot` (Edit or Play Mode) and `record-video` draw the Game cameras offscreen at 640x480. For a larger image, run `uloop set-game-view-size --width <w> --height <h>`: it opens no window in a batch Editor, and captures and input then use that size. Captures and recordings of another window (`--window-name`) need that window open.

On Windows a batch Editor has no keyboard or mouse of its own, so it gets a virtual keyboard and mouse at startup; the input tools and the game use them as they would in a GUI Editor.

## No display on Linux

On Linux with no X display (`DISPLAY` unset), `--batch` adds `-nographics` and returns `NoGraphics: true`: rendering screenshots, `record-video`, and `game-view-mode --to` fail, other tools work. To render, set `DISPLAY` and run `uloop launch --restart --batch`.

## A batch Unity that another tool started

A `-batchmode` process without `-launchedByUloop` in its command line belongs to another tool: the official Unity CLI (`unity open --batchmode`), a CI script, a build, or a test run.

- `uloop launch`, with or without `--batch`, `--restart`, or `--quit`, fails with `UNITY_PROJECT_ALREADY_OPEN` and exit code 1. The process may be a build or a test run, so uloop does not stop it, and it deletes nothing of the project. `Details.ProcessId` is its process ID.
- When its command line gives a relative project path or none, uloop takes it as this project's while a process holds `Temp/UnityLockfile`, and ignores it otherwise. With several such processes, the named process ID can be that of another one: check it before you stop anything.
- The other commands work on it as on any batch Editor, script reloads included, if its uloop server answers. `uloop status` tells.
- A build or a test run may never start the server. `uloop status` then reports `ServerUnavailable`, and other commands fail with `UNITY_NOT_REACHABLE` after about a minute. Both name the process ID. Wait until the process ends.
- To close it, use the tool that started it: `unity close <project path>` for the official Unity CLI. Then run `uloop launch`.
