---
name: uloop-launch
description: "Launch or restart Unity Editor. Use only when Unity is not running, stays frozen after retries, or a compile result recommends a restart — not as a health check after a failed command; it brings the Unity window to the foreground as a side effect."
---

# uloop launch

Launch Unity Editor with the correct version for a project.

`uloop launch` is not fire-and-forget. When Unity needs to start or restart, the command waits
until Unity is actually ready for CLI operations before it exits.

## Usage

```bash
uloop launch [project-path] [options]
```

## Parameters

| Parameter | Type | Description |
|-----------|------|-------------|
| `project-path` | string | Optional. Use only when the target Unity project is not in the current directory. |
| `-r, --restart` | flag | Quit running Unity and restart |
| `-q, --quit` | flag | Quit an existing Unity process for the project without launching |
| `--batch` | flag | Start the Editor in batch mode: no window, so launch does not focus it at startup. The one exception is a V2 Editor, which is focused once because its server start needs it. Commands still work through the same IPC. A running batch Editor is reused; a running GUI Editor is not reused, so add `--restart` to replace it with a batch one |
| `--editor-version <version>` | string | Use this Unity Editor version instead of ProjectVersion.txt |
| `-p, --platform <P>` | string | Build target (e.g., StandaloneOSX, Android, iOS) |
| `--log-file <path>` | string | Write this Editor's log to `<path>` instead of the log every Editor shares. A relative path starts from the current directory |
| `--max-depth <N>` | number | Search depth when project-path is omitted (default: 3, -1 for unlimited) |

## Output

May print status/progress lines before the final JSON payload, such as project path, detected Unity version, or readiness wait messages.

The final JSON payload includes:

- `Success`: whether the command completed
- `Ready`: whether Unity CLI Loop is ready for commands
- `ServerReady`: whether the Unity CLI Loop server accepted requests
- `ProjectIpcReady`: whether the project IPC path accepted tool requests
- `AlreadyRunning`: whether an existing Unity process was reused
- `Launched`: whether this command launched a Unity process
- `Restarted`: whether this command stopped an existing process and launched a new one
- `Quit`: whether this command stopped Unity without launching a new process
- `PreviousProcessId`: process ID stopped by restart or quit, when available
- `StopMethod`: how restart or quit stopped it, omitted when none — `Quit` (exited on request) or `ForceKill`
- `CurrentProcessId`: current Unity process ID, when available
- `SafeModePromptIgnored`: `true` when launch pressed Ignore on Unity's "Enter Safe Mode?" prompt; omitted otherwise
- `CompileErrorCount`: C# compile errors as of the last compile (`uloop compile` lists them); omitted when none
- `OlderPackageProtocol`: `true` when the dispatcher speaks a newer IPC protocol than the project's package, so launch confirmed only that the Editor answers; omitted otherwise
- `ProjectRoot`: resolved project root
- `Message`: readiness summary

## When not to use

A single failed or cancelled command (e.g. right after a domain reload), or one that waits for
another command, is not a reason to launch — retry it or let it wait instead. Running launch while the Editor is up brings the Unity
window to the foreground, which disrupts the user. Reach for launch only when Unity is not
running, still does not respond after retries, or a `uloop compile` result's `Warning` recommends
`uloop launch -r` because domain reloads have slowed down. That restart discards unsaved scene
changes, so ask the user before running it.

## Notes

- If Unity is already running, focuses the existing window and verifies tool readiness
- `--restart` and `--quit` ask Unity to quit first: it saves its window layout and discards unsaved scene changes without a save dialog. Unity is force-killed instead, losing the layout, when it cannot take the request (frozen, or a package that predates it) or does not exit within 30 seconds
- If process scan is blocked (e.g. sandboxed `ps`), plain launch falls back to IPC probing; `--restart`, `--quit`, and `--log-file` still fail because they need the process scan
- Every Editor this command starts carries `-launchedByUloop` in its command line, which tells it apart in a process list from one started by Unity Hub or by hand. Unity ignores the argument, and drops it together with `--log-file` when it relaunches itself (a setting that asks for an Editor restart), so a missing mark does not prove the Editor never came from this command. `-ignorecompilererrors` appears beside the mark on a batch Editor, and without it on an Editor started by an older dispatcher
- `--editor-version` only affects new Unity processes; use it with `--restart` to replace an already-running Editor
- `UNITY_EDITOR_NOT_INSTALLED` means neither Unity Hub's default folder nor any place Unity Hub knows has the version. Launch stopped and started no Editor. Install it as `NextActions` say. An Editor kept elsewhere is found once it is added to Unity Hub. Do not pass another installed version to `--editor-version` to get around it: Unity converts the project to that version, in batch mode without asking
- `--batch` starts Unity with `-batchmode`. The Editor has no window: launch does not bring it forward, `uloop focus-window` fails on it, and Game View captures render offscreen at 640x480. A running batch Editor that launch started is reused: plain `uloop launch` then says in `Message` that it runs in batch mode, and `uloop launch --restart` replaces it with a GUI Editor. What works without a window or a display, and how to get larger images: [references/batch-editor.md](references/batch-editor.md)
- A batch Unity that another tool started (the official Unity CLI, a build, a test run) is never reused, restarted, or quit: every form of launch fails with `UNITY_PROJECT_ALREADY_OPEN`, names its process ID, and deletes nothing. The other uloop commands work on it if its server answers (`uloop status`). Close it with the tool that started it, for example `unity close <project path>`
- Without `--log-file`, every Editor on the machine uses the same log: each start renames it to `Editor-prev.log`, even while its Editor runs, and deletes the older one. From Unity 6000.5 on, an Editor goes on in the project's own `Logs/Editor.log`. When several Editors run at once, pass `--log-file` on every launch
- `--log-file` only affects new Unity processes; use it with `--restart` to replace an already-running Editor. A start overwrites that file and keeps no previous copy, so read it first after a crash. The step other commands print after an abnormal exit, which names this Editor's log, only looks at the default log: it does not know this path, and can name an older log of the same project
- Returns once Unity is up and the CLI connects. Stalled startup, or an Editor that ends before it is ready: [references/startup-wait.md](references/startup-wait.md)
- `ULOOP_NOT_LOADED` means Unity runs without uloop: compile errors (`Details.CompileErrors`), Safe Mode, or no uloop package in the project. Do what `NextActions` say; waiting does not help
- If a modal dialog holds Unity while launch waits (such as a package prompt), launch stops within a few seconds with `BLOCKED_BY_DIALOG` instead of waiting out its timeout; the Editor keeps running. Read `Details.Dialogs`, answer it as `NextActions` say, then run `uloop launch` again. macOS and Windows only
- When Unity offers Safe Mode because the project has compile errors, launch presses Ignore on that prompt itself (macOS and Windows), keeps waiting, and returns `SafeModePromptIgnored: true`; if launch still fails, the error's `Details` carries it instead. The errors remain (`CompileErrorCount`). Any other dialog still stops launch as above
