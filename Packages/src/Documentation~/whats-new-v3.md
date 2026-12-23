# What's New in V3

English | [日本語](whats-new-v3_ja.md)

In V3, driving Unity from an AI agent no longer needs any port management, and the connection is more stable.

CLI version management is gone, too. V2 required manually reinstalling a CLI that matched the package on every update; in V3 you install the CLI once and it updates itself from then on. It also selects the right CLI version per project automatically, so working on projects with different package versions in parallel never requires switching CLIs by hand.

When a dialog such as a save prompt blocks Unity, an agent can now read it and press a button to move on (Unity 2022.3 or later, on macOS and Windows).

For a faster development loop, the headliners are `hot-reload` and `pause-point`. `hot-reload` applies C# edits (method bodies, added members, and new types) to the running Editor instantly, without a recompile or a Domain Reload in between. `pause-point` stops PlayMode at any source line and reads the variables at that moment, without editing source or recompiling. It is also handy for taking a screenshot of a specific moment, or inspecting the Hierarchy at a specific moment. For what one screenshot cannot show, such as flicker or a one-frame glitch, `record-video` records the Game View or any Editor window and returns frames an agent can read.

MCP support has been removed; the CLI plus Skills is now the only integration path. The sections below carry the details of each change.

## Upgrading

For most users the upgrade is three steps. Raise the Unity package version, open `Window > uloop > Settings` and press **Install CLI** (or **Update CLI**) to replace the old npm CLI with the native `uloop` command, and finally press **Install Skills** (or **Update Skills**) in the same window to refresh your installed Skills to the V3 content. The installer attempts to remove the obsolete npm package with `npm uninstall -g uloop-cli` and prints the command to run manually when it cannot.

The new `uloop` command is also compatible with V2 projects. When a project still resolves to the V2 package, it fetches the matching V2 CLI automatically and delegates the command to it — so replacing the CLI first does not break the V2 projects you still have around.

You only need the migration guide if you wrote your own integrations: C# custom tools built on the V2 extension API, or your own `SKILL.md` files, Markdown docs, shell scripts, or PowerShell scripts that invoke `uloop`. In that case read [Migrating Custom Tools and Skills to V3](migration-v2-to-v3.md) before you start fixing anything by hand.

## New Tools

### `uloop press-dialog-button` — get past the dialog that blocks Unity

When a modal dialog such as a save prompt blocks Unity, `uloop status` reports `BlockedByDialog` with the dialog's title, message, and buttons, and other commands fail with `BLOCKED_BY_DIALOG` instead of waiting for it. `uloop press-dialog-button --label` presses one of the buttons, and `--close-window` closes a dialog whose buttons cannot be read. When compile errors make Unity ask "Enter Safe Mode?" at startup, `uloop launch` presses Ignore and keeps waiting for the Editor.

Reading and pressing dialogs works on macOS and Windows. On macOS, allow the app that runs uloop (your terminal or LLM tool) under System Settings > Privacy & Security > Accessibility.

```bash
# List the dialogs that block Unity, then press a button
uloop get-dialogs
uloop press-dialog-button --label "Save"
```

### `hot-reload` — apply C# edits instantly without recompiling

`hot-reload` applies edited `.cs` files directly to the running Editor (EditMode / PlayMode) without a recompile or a Domain Reload in between. No attributes or source markers are required, and access to private / internal members, static methods, async methods, and iterators all work. You can fix game logic without leaving PlayMode and see the new behavior on the spot. It focuses on development inside the Editor and does not update a built Player on a device.

Beyond method bodies, it applies added methods, fields, properties, and field-like events, and introduces new top-level classes, structs, enums, and interfaces. One reload can span several files of the same assembly: added members are visible to the other files edited in that reload, so pass the declaring file and its callers together. Unity messages you add, such as `Update` and `OnTriggerEnter`, are called while PlayMode runs. Using a new type from another assembly or from files outside the reload, reflection, and serialization still need `uloop compile`. So do an added `Awake`, `OnEnable`, `OnDisable`, or `OnDestroy`, Editor-only messages such as `OnDrawGizmos`, and messages with a return value or a `ref` or `out` parameter. Edits it cannot apply, such as constructors, operators, and struct methods, are reported as `Skipped` with the reason. A `Failed` method leaves its whole file unapplied, and a `Failed` type leaves every file of its assembly unapplied; files in other assemblies still apply.

```bash
# Apply the method bodies of the given files to the running Editor
uloop hot-reload --files Assets/Scripts/Enemy.cs

# With no arguments, auto-select the .cs files changed since the last compile
uloop hot-reload

# List the currently applied changes, and revert all of them
uloop hot-reload --status
uloop hot-reload --revert-all
```

Treat hot reload as the exploration phase and `uloop compile` as the landing phase. A compile or a Domain Reload reverts every change applied by hot reload (the source edits themselves remain and land normally through the compile). When some edits stay unapplied, `--compile-on-skip` decides whether the same command also runs `uloop compile`: `auto` (the default) does so only in EditMode, so it never stops a PlayMode session, and `off` never does.

### `pause-point` — stop at a line and read the frame

`pause-point` patches an already-compiled method at a source `file:line` and pauses Unity when execution reaches it, so you do not edit source or recompile to investigate a bug, and it can be armed in the middle of a PlayMode session. The hit response carries `CapturedVariables` — the method's locals, its parameters, and the `this` instance fields — captured immediately before the target line runs, exactly like an IDE breakpoint. Because the values are point-in-time strings rather than live references, they remain valid evidence after Unity resumes.

Markers come in three capture modes: `single-shot` (the default) disarms after the first hit, `continuous` pauses on every hit and keeps a history of earlier frames, and `trace` records every hit without pausing at all. Watch expressions (`uloop enable-watch` / `uloop get-watch-values`) re-evaluate automatically on each paused Editor Step, which is how you follow a value as it changes frame by frame. `--snapshot-timing post-line` captures the values right after the line runs instead, and `--persist` re-arms a marker after a Domain Reload (a compile or entering PlayMode); watch expressions survive Domain Reloads as well. Scripts inside packages take pause points too (`--file Packages/<package-id>/...`). When the Editor's Code Optimization is Release, enabling a pause point switches this Editor session to Debug and says so in a warning; `uloop set-code-optimization debug --startup` makes Debug the default for later sessions.

```bash
# Arm a pause point, fire the input, and wait for the hit in one call
uloop enable-pause-point --file Assets/Scripts/Enemy.cs --line 42 --timeout-seconds 30 \
  --await --trigger "simulate-keyboard --action Press --key Space"

# Inspect the current marker state, then clear it
uloop pause-point-status --id "Assets/Scripts/Enemy.cs:42"
uloop clear-pause-point --id "Assets/Scripts/Enemy.cs:42"
```

### `record-video` — see what one screenshot cannot show

`record-video` records the Game View during PlayMode, or any Editor window such as Scene, Inspector, or Console, to `.mp4` (`.webm` on Linux). An agent cannot watch a video, so the response also points to what it can read: a sheet of up to 32 consecutive frames around the moment you marked (or around the biggest change when nothing was marked), a timeline sheet of the whole recording, and per-frame change numbers. Use it for flicker, stutter, one-frame glitches, fades, and transitions. With `--seconds`, one command starts the recording, runs the `--trigger` command, marks that moment, waits, and stops. `--audio` also records the PlayMode sound, even while the Editor is muted, and reports when it played (not for Editor windows). `--track` reads up to 8 values of scene objects, such as `Player:Rigidbody.velocity.y`, on every frame, draws them below the image, and returns them per frame, with no logging code added.

```bash
# Press a key, and record the Game View until 3 seconds after it
uloop record-video --seconds 3 --trigger "simulate-keyboard --action Press --key Space"

# Record an Editor window instead (no PlayMode needed)
uloop record-video --window-name Inspector --seconds 5
```

### `game-view-mode` — check the UI in a device frame

`game-view-mode` reports whether the Game tab shows the Game view or the Device Simulator, and switches it in place. Switching to the Simulator rotates the simulated device to match the Game view's orientation when Player Settings allow it, and `--device` picks the simulated device by name (`--list-devices` lists the names).

```bash
# Show the UI on a simulated device, then switch back
uloop game-view-mode --device "iPhone 12"
uloop game-view-mode --to GameView
```

### `uloop status` and `uloop cancel` — know whether Unity can take a command

`uloop status` reports, without side effects, whether the project's Editor can take a command now, or whether it is starting, compiling, importing assets, busy with another command, blocked by a modal dialog, or not running. When a running command does not finish, `uloop cancel` asks the tool the Editor is running to stop, and the command that was waiting on it fails with `TOOL_CANCELLED` (`execute-dynamic-code` returns its usual cancelled result instead). A few commands, such as a `compile` that waits for the Domain Reload (the default), cannot be cancelled and report `NotCancellable`.

> `set-game-view-size` also arrives in V3: it reads and sets the Game View custom rendering resolution (`uloop set-game-view-size --width 1920 --height 1080`), which is useful for keeping the coordinate space of `screenshot --capture-mode rendering` stable across runs.
>
> `simulate-mouse-input` gained `--dry-run`: check what a Game View coordinate hits in 3D physics without injecting mouse input (`uloop simulate-mouse-input --dry-run --x 640 --y 360`). Use it to confirm where a click will land before sending it.

## Improvements to Existing Tools

- **`compile`** — outside PlayMode, it skips the Domain Reload when nothing has changed since the last successful compile. It also reports how long the Domain Reload took, and recommends restarting Unity once reloads have become slow.
- **`run-tests`** — `--filter-type class` runs the tests of one class, and `--rerun-failed` reruns only the tests that failed or were inconclusive in the last run. `--unsaved-changes` chooses what happens to unsaved Scene and Prefab Stage changes before the run: save them (the default), fail the run, or discard them. For PlayMode tests, `--respect-enter-play-mode-settings` keeps the project's Enter Play Mode settings instead of forcing Domain Reload off.
- **`get-logs` and `find-game-objects`** — `get-logs --log-type Error` also lists the errors that Unity itself writes. `find-game-objects` returns `ActiveSelf` and `ActiveInHierarchy` in place of `IsActive`, so you can tell an object that is switched off from one that an inactive parent hides, and `HasMore` says when `--max-count` cut the results.
- **`screenshot` and `simulate-mouse-ui`** — `--annotate-elements` labels UI Toolkit controls as well as uGUI elements, and `simulate-mouse-ui` clicks and drags UI Toolkit controls at the labeled coordinates. `screenshot --prefab-path` renders a prefab or model asset alone in an isolated preview scene, without opening it and without touching the open scenes. When a uGUI click does nothing, `simulate-mouse-ui` says why: `NotInteractableReason` gives the reason the control ignored the press (for example, `CanvasGroup.interactable` is false on a parent), and `BlockedTargetPath` names the target that the element under the pointer covers.
- **`launch`** — `uloop launch -r` (restart) and `-q` (quit) ask Unity to quit by itself first, so it keeps its window layout. Unsaved scene changes are discarded without a save dialog. Unity is force-killed only when it cannot take the request or does not exit within 30 seconds. When several Editors run at once, `--log-file` gives each one its own log.
- **Windowless Editor (`launch --batch`)** — `uloop launch --batch` starts Unity in batch mode with no window, so it never takes your screen. Most commands work as usual. With no window, `screenshot` (rendering mode) and `record-video` draw the Game cameras in PlayMode at 640x480; for another size, `uloop set-game-view-size --width W --height H` changes it without opening a window. `focus-window` is not supported in batch mode, and capturing or recording an Editor window needs that window open. The Editor starts even when scripts do not compile, so `compile` can list the errors. On Windows it gets a virtual keyboard and mouse at startup for the input tools. On Linux it starts without an X display too; rendering captures, `record-video`, and `game-view-mode --to` then do not work, and the other tools do. Set `DISPLAY` (Xvfb works) to capture.
- **Unity stays behind your other windows** — agents are no longer told to bring Unity to the front when nothing needs it. After uloop brings Unity forward to wake it, the app you were using comes back to the front (macOS and Windows). `record-video` brings Unity forward only when frames would be missed, and gives the front back afterward. PlayMode started by uloop keeps its speed behind other windows with Unity's default settings, and captures and recordings show the current game even when another tab covers the Game tab.
- **Ctrl+C** — a uloop command stopped with Ctrl+C cleans up before it exits, so an interrupted recording stops.
- **Smaller output** — agents spend fewer tokens reading results. JSON is printed on one line unless it goes to a terminal, and repeated explanations and empty fields are left out. `get-hierarchy` returns a hierarchy of up to 16 KB in the response itself instead of writing it to a file.

## CLI and Distribution Changes

- **npm package to native binary** — the CLI is distributed as platform-native binaries rather than through npm. Node.js 22+ is no longer a requirement for running V3 projects. The V2 `uloop-cli` npm package is obsolete; remove it with `npm uninstall -g uloop-cli` if the installer could not.
- **Linux support** — installing, self-updating, and downloading the project runner work on Linux (x86_64). `focus-window` is not supported there.
- **Automatic updates** — while you use it, the CLI checks for a newer release at most once a day and installs it; the new version takes effect from the next command. `uloop update --to-version <version>` holds one version, and `uloop update` resumes automatic updates. Set `ULOOP_DISABLE_SELF_UPDATE=1` to turn them off.
- **Homebrew and winget** — besides the install scripts, the CLI installs with `brew install hatayama/tap/uloop` on macOS and `winget install --id hatayama.uloop` on Windows. An install managed by either updates through that package manager (`brew upgrade uloop` / `winget upgrade --id hatayama.uloop`) instead of updating itself.
- **Skills at the Git repository root** — `uloop skills install --claude --root git` installs the skills at the root of the Git repository that contains the Unity project, for repositories where the Unity project sits in a subfolder. Commands run from that root find the Unity project in the subfolder.
- **No more port management** — the CLI reaches Unity over a Unix domain socket (macOS/Linux) or a named pipe (Windows). There is no port to configure, and no port to collide with another Editor instance.
- **Two-layer architecture, with the runner tracking the Unity package automatically** — a single global `uloop` command (the dispatcher) lives on your `PATH` and delegates to a per-project `uloop-project-runner`. The runner version comes from `.uloop/project-runner-pin.json` in each project and is downloaded into a per-version user cache automatically. Because the runner follows Unity package updates on its own, there is no per-project CLI version to manage, and projects on different versions coexist on one machine.
- **Installer authenticity verification** — release assets carry sigstore attestations, and the installer verifies the downloaded archive against the digests pinned in the repository before running anything.
- **Signed Unity package** — the package distributed through OpenUPM is signed, so the Package Manager in Unity 6.3 and later does not warn about a missing signature.
- **Bounded runtime output** — each subfolder under `.uloop/outputs/` is capped at 20 files, with the oldest removed first, so screenshots, test results, and hierarchy dumps no longer accumulate without limit.
- **Automatic delegation to V2 projects** — when the V3 dispatcher detects that a project still resolves to the V2 package, it installs the matching V2 `uloop-cli` release into a per-version cache and forwards the command. Keeping the V3 dispatcher installed is the supported way to work across V2 and V3 projects at the same time. Note that Node.js 22+ is needed **only if you keep using V2 projects**, because delegation goes through npm; once everything is on V3, Node.js is not needed at all.

## Removed in V3

- **MCP connection** — removed. Use the CLI together with the bundled Skills; every capability that was exposed over MCP is reachable through `uloop` commands.
- **`get-version`, `get-project-info`** — removed as user commands. They were internal diagnostics and were never installed as agent skills, but V2 scripts could still invoke them. Use `uloop --version` for the CLI version, or `execute-dynamic-code` for Unity and project metadata.
- **`record-input`** — removed. Record input in the Unity Editor from **Window > uloop > Recordings**, then play the resulting JSON back with `replay-input`.

## Breaking Changes

- **Boolean options no longer take a value.** V2 accepted `--flag true` and `--flag=false`; V3 uses valueless flags. Options that default to true gained a negative form instead — for example `uloop compile --wait-for-domain-reload false` becomes `uloop compile --no-wait-for-domain-reload`, while `--wait-for-domain-reload true` is simply dropped. Run `uloop <command> --help` to see each flag's default (`default: enabled` / `default: disabled`).
- **Removed commands.** The commands listed above are gone; scripts and skills that call them need to be rewritten against their replacements.
- **The custom tool API moved to a new namespace and type names.** Custom tools now derive from `UnityCliLoopTool<TSchema, TResponse>` under `io.github.hatayama.UnityCliLoop.ToolContracts`. If your project contains C# custom tools written against the V2 API, upgrading to V3 *will* produce compile errors — this is expected, and the built-in migration wizard rewrites the affected files for you, so do not start fixing them by hand. See [Migrating Custom Tools and Skills to V3](migration-v2-to-v3.md).
