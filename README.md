# Unity CLI Loop

English | [日本語](README_ja.md)

[![Unity](https://img.shields.io/badge/Unity-2022.3+-red.svg)](https://unity3d.com/)
[![License](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE.md)<br>
![ClaudeCode](https://img.shields.io/badge/Claude_Code-555?logo=claude)
![Codex](https://img.shields.io/badge/Codex-111?logo=data:image/svg+xml;base64,PHN2ZyByb2xlPSJpbWciIHZpZXdCb3g9IjAgMCAyNCAyNCIgeG1sbnM9Imh0dHA6Ly93d3cudzMub3JnLzIwMDAvc3ZnIj48cGF0aCBmaWxsPSJ3aGl0ZSIgZD0iTTIyLjI4MTkgOS44MjExYTUuOTg0NyA1Ljk4NDcgMCAwIDAtLjUxNTctNC45MTA4IDYuMDQ2MiA2LjA0NjIgMCAwIDAtNi41MDk4LTIuOUE2LjA2NTEgNi4wNjUxIDAgMCAwIDQuOTgwNyA0LjE4MThhNS45ODQ3IDUuOTg0NyAwIDAgMC0zLjk5NzcgMi45IDYuMDQ2MiA2LjA0NjIgMCAwIDAgLjc0MjcgNy4wOTY2IDUuOTggNS45OCAwIDAgMCAuNTExIDQuOTEwNyA2LjA1MSA2LjA1MSAwIDAgMCA2LjUxNDYgMi45MDAxQTUuOTg0NyA1Ljk4NDcgMCAwIDAgMTMuMjU5OSAyNGE2LjA1NTcgNi4wNTU3IDAgMCAwIDUuNzcxOC00LjIwNTggNS45ODk0IDUuOTg5NCAwIDAgMCAzLjk5NzctMi45MDAxIDYuMDU1NyA2LjA1NTcgMCAwIDAtLjc0NzUtNy4wNzI5em0tOS4wMjIgMTIuNjA4MWE0LjQ3NTUgNC40NzU1IDAgMCAxLTIuODc2NC0xLjA0MDhsLjE0MTktLjA4MDQgNC43NzgzLTIuNzU4MmEuNzk0OC43OTQ4IDAgMCAwIC4zOTI3LS42ODEzdi02LjczNjlsMi4wMiAxLjE2ODZhLjA3MS4wNzEgMCAwIDEgLjAzOC4wNTJ2NS41ODI2YTQuNTA0IDQuNTA0IDAgMCAxLTQuNDk0NSA0LjQ5NDR6bS05LjY2MDctNC4xMjU0YTQuNDcwOCA0LjQ3MDggMCAwIDEtLjUzNDYtMy4wMTM3bC4xNDIuMDg1MiA0Ljc4MyAyLjc1ODJhLjc3MTIuNzcxMiAwIDAgMCAuNzgwNiAwbDUuODQyOC0zLjM2ODV2Mi4zMzI0YS4wODA0LjA4MDQgMCAwIDEtLjAzMzIuMDYxNUw5Ljc0IDE5Ljk1MDJhNC40OTkyIDQuNDk5MiAwIDAgMS02LjE0MDgtMS42NDY0ek0yLjM0MDggNy44OTU2YTQuNDg1IDQuNDg1IDAgMCAxIDIuMzY1NS0xLjk3MjhWMTEuNmEuNzY2NC43NjY0IDAgMCAwIC4zODc5LjY3NjVsNS44MTQ0IDMuMzU0My0yLjAyMDEgMS4xNjg1YS4wNzU3LjA3NTcgMCAwIDEtLjA3MSAwbC00LjgzMDMtMi43ODY1QTQuNTA0IDQuNTA0IDAgMCAxIDIuMzQwOCA3Ljg3MnptMTYuNTk2MyAzLjg1NThMMTMuMTAzOCA4LjM2NCAxNS4xMTkyIDcuMmEuMDc1Ny4wNzU3IDAgMCAxIC4wNzEgMGw0LjgzMDMgMi43OTEzYTQuNDk0NCA0LjQ5NDQgMCAwIDEtLjY3NjUgOC4xMDQydi01LjY3NzJhLjc5Ljc5IDAgMCAwLS40MDctLjY2N3ptMi4wMTA3LTMuMDIzMWwtLjE0Mi0uMDg1Mi00Ljc3MzUtMi43ODE4YS43NzU5Ljc3NTkgMCAwIDAtLjc4NTQgMEw5LjQwOSA5LjIyOTdWNi44OTc0YS4wNjYyLjA2NjIgMCAwIDEgLjAyODQtLjA2MTVsNC44MzAzLTIuNzg2NmE0LjQ5OTIgNC40OTkyIDAgMCAxIDYuNjgwMiA0LjY2ek04LjMwNjUgMTIuODYzbC0yLjAyLTEuMTYzOGEuMDgwNC4wODA0IDAgMCAxLS4wMzgtLjA1NjdWNi4wNzQyYTQuNDk5MiA0LjQ5OTIgMCAwIDEgNy4zNzU3LTMuNDUzN2wtLjE0Mi4wODA1TDguNzA0IDUuNDU5YS43OTQ4Ljc5NDggMCAwIDAtLjM5MjcuNjgxM3ptMS4wOTc2LTIuMzY1NGwyLjYwMi0xLjQ5OTggMi42MDY5IDEuNDk5OHYyLjk5OTRsLTIuNTk3NCAxLjQ5OTctMi42MDY3LTEuNDk5N1oiLz48L3N2Zz4=)
![Antigravity](https://img.shields.io/badge/Antigravity-111?logo=google)

<p align="center">
    <img height="450" alt="logo-black-bg" src="Packages/src/Documentation~/images/logo.png" /><br>
    <sub>(Logo inspired by Daft Punk's <i>Human After All</i> album art)</sub>  
</p>
  

Let an AI agent compile, test, and operate your Unity project from popular LLM tools via CLI.

Designed to keep AI-driven development loops running autonomously inside your existing Unity projects.

> [!IMPORTANT]
> - **[What's New in V3](Packages/src/Documentation~/whats-new-v3.md)** — no more Node.js setup or port management, the new `hot-reload` / `pause-point` tools, automatic CLI updates with per-project version selection, and improved connection stability
> - **[Migrating Custom Tools and Skills to V3](Packages/src/Documentation~/migration-v2-to-v3.md)** — for anyone who has written C# custom tools, or skills and scripts that call the `uloop` command. Everyone else migrates just by updating the package and the CLI

# Concept
Unity CLI Loop is a Unity integration tool designed so that **AI can drive your Unity project forward with minimal human intervention**.
Tasks that humans typically handle manually — compiling, running the Test Runner, checking logs, editing scenes, capturing windows to verify UI layouts, and even operating a freshly implemented feature to confirm it actually works — can all be carried out from LLM tools.

Unity CLI Loop is built around three core ideas:

1. **A self-hosted development loop where AI autonomously compiles, tests, inspects logs, and fixes issues** — it can even pause execution at any source line without editing code and read the variables at that moment to pin down a cause. Method-body fixes can be applied instantly to the running game without waiting for a recompile. Uses `compile`, `run-tests`, `get-logs`, `clear-console`, `pause-point`, `hot-reload`.
2. **AI-driven Unity Editor operation — scene building, object manipulation, menu execution, and UI refinement from screenshots.** Uses `execute-dynamic-code`, `screenshot`.
3. **PlayMode automated testing — AI clicks buttons, drags elements, presses keys, replays recorded input, and verifies game behavior.** Uses `simulate-mouse-ui`, `simulate-mouse-input`, `simulate-keyboard`, `replay-input`, `execute-dynamic-code`, `screenshot`.

# Only in uloop

The [official Unity CLI](https://docs.unity.com/en-us/unity-cli/use-unity-cli) (`unity`) has no counterpart to these. The [next section](#official-unity-cli-and-uloop) compares the two on the tasks both cover.

| What you can do | Command |
|---|---|
| **Stop at any source line and read the variables, without editing the code**. The agent finds the cause from the values at that moment instead of guessing | `enable-pause-point` |
| **Record the Game view or any Editor window as a video**. When an agent operates the game to check a change, **a person can watch what it did**. The file is MP4 (WebM on Linux), so it **can be attached to a GitHub pull request or issue as it is**. The agent reads a sheet of frames and change numbers, so it notices even a flicker that lasts one frame | `record-video` |
| **Capture the screen with labels on the clickable UI elements, and get the coordinates to click too**. The agent clicks with them as they are, with no coordinates to estimate from the image | `screenshot --annotate-elements` |
| **Trace a slow frame down to the source line**. Once the method behind it is found, measure the time that each of its lines takes | `profile`, `profile --lines` |
| Replay input recorded in Play Mode (recorded from the Editor's Recordings window) | `replay-input` |
| Set the Game view resolution | `set-game-view-size` |
| Show the Game view in the Device Simulator and pick the device | `game-view-mode` |

## What only uloop can do in hot reload

The official Unity CLI has hot reload too, but only `hot-reload` in uloop can do the following.

- **Edit code that has no attributes**: methods and property bodies need no preparation (constructors, methods of structs, generic methods, and a few others are left out). The official Unity CLI only reloads methods that were marked with `[MethodReload]` and compiled beforehand. An edit to a method without it can come back as a success without being applied.
- **Edit code that uses private members**: inside `async`, `try` / `catch`, and LINQ too (apart from a few forms). With the official Unity CLI, code that uses private members needs a different command, and that one supports neither `async` nor `try` / `catch`.
- **Add fields, properties, classes, and enums**: the code you edit can use them right away (classes that derive from `MonoBehaviour` or `ScriptableObject`, and `[Serializable]` classes, need a compile). The official Unity CLI can only add methods.
- **Unity calls the `Update` or `OnTriggerEnter` you added**: with the official Unity CLI, it does not until the next compile.
- **Put a scene object into a field you added**: a method made for this, called through `execute-dynamic-code`, does it without a compile.
- **Call a method you added from other files too**: files of the same assembly are reloaded together.
- **Get the methods that could not be reloaded compiled**: in Edit Mode, the same command goes on to compile.
- **See how often the edited code ran**: when an edit seems to change nothing, this shows whether the code is called at all.
- **Stop at a line you just edited**: inside a method you edited, `enable-pause-point` stops there and reads the variables without a compile.

# Official Unity CLI and uloop

The [official Unity CLI](https://docs.unity.com/en-us/unity-cli/use-unity-cli) (`unity`) and `uloop` are not competitors: they cover different parts of the work, so you can use both. The official Unity CLI handles everything around the project, from installing Editors and creating projects to licenses and CI builds and tests. `uloop` is built for the loop an AI agent runs inside a running Editor (a windowless batch mode Editor too) while it writes code, and there it goes further.

The official Unity CLI can also operate a built game (development builds for Windows, macOS, and Linux). `uloop` works only in the Editor, and in exchange it takes care of the finer details there.

## Why use uloop for work inside the Editor

Besides [what only uloop has](#only-in-uloop), it also does better in work that both tools cover:

- **Works from Unity 2022.3 on**: the official Unity CLI needs Unity 6.0 or later to work inside the Editor.
- **Tests run the code you just edited, and only those it can affect**: `run-tests` compiles before the run, and `--affected` picks the EditMode and PlayMode tests that a change can affect while the Editor stays open. The official `test run` does not compile, so it can report a pass for the code as it was before your edit. To run only the tests a change can affect, the official way is `unity test --affected` with the Editor closed. It picks whole test assemblies and runs one of the two modes.
- **Operates the UI in projects on the old Input Manager**: `simulate-mouse-ui` clicks, long-presses, and drags there too. The official input commands need the Input System (key presses need it in uloop too).
- **Light, both while it waits and in what it returns**: an idle Editor without a window uses 1.8% CPU (25% with the official Unity CLI), and the newest 20 logs take 1,203 bytes (6,112).

## Tasks both tools cover

Bold marks where a tool does better than the other.

| What you want to do | Official Unity CLI | Unity CLI Loop |
|---|---|---|
| Work inside the Editor on your Unity version | Unity 6.0+ | **Unity 2022.3+** |
| Work on several projects that use different package versions on one machine | One CLI per machine. It keeps working with older Pipeline packages (`com.unity.pipeline`), but when a package is too old to run a command, it names the version you need and asks you to upgrade with `unity pipeline upgrade` (official CLI release notes) | **Each project gets the project runner version that matches its installed package, downloaded automatically**. Projects keep working without a package upgrade, and projects on different versions need no switching, even when open at the same time |
| Run tests | `test run`: picks tests by part of the name, by assembly, or by category. `--mode all` runs EditMode and PlayMode tests together, but only starts them and returns at once, so you ask `test status` until the results are there. **Other commands, such as a screenshot or C# code, work while the tests run** (a recompile does not). It does not compile first, so unless you run `unity recompile`, a test can pass on the code from before your edit | `run-tests`: compiles first, so it **always runs the code you just edited**. **`--test-mode All` runs the EditMode tests and then the PlayMode tests, and returns both results in one answer when they are done**. **While the Editor stays open, runs only the tests a change can affect, picked class by class, or only the tests that failed last time** (with the official Unity CLI, close the Editor and use `unity test` with `--affected`, which picks whole test assemblies, or with `--rerun-failed`). Also picks tests by class or by a regex on the name |
| Hot reload | Only methods marked `[MethodReload]` beforehand can be edited, and only methods can be added. **It can also push changes to a development build running on a device connected to the Editor, including IL2CPP** (with limits on the C# syntax and APIs you can use there, per the official docs). It **can also reload whenever you save a file**, and **call a method right after a reload** (`[OnMethodReloaded]`) | `hot-reload`: **no attributes needed**, and **fields and classes can be added too** (more in [what only uloop can do in hot reload](#what-only-uloop-can-do-in-hot-reload)). Some members, such as constructors, and new classes that derive from `MonoBehaviour` need a compile. It works only in the Editor |
| See and answer a modal dialog that blocks the Editor | Only Unity 7.0 and later Editors (official CLI 1.3.0 release notes). `unity command editor dialog` to see it and `unity command editor dialog answer <id> <button>` to answer it. On Unity 6000.5, while a dialog is open, a command that runs on the main thread waits 60 seconds and then only says that a dialog is open, so you cannot tell which dialog it is | **Unity 2022.3+** on macOS and Windows (from Unity 6000.7, `status` reports dialogs on every OS). `get-dialogs` lists dialogs and `press-dialog-button` presses a button. **`status` returns the dialog's title, message, and buttons in about a second**, and other commands stop with `BLOCKED_BY_DIALOG` in about a second, so you can see what is blocking the Editor |
| Press keys in Play Mode | `runtime simulate_key`: down, up, or press. No option sets how long a key stays down, so a hold is a `down` and an `up` sent separately | `simulate-keyboard`: **holds a key for a set time in one command**, and releases every held key at once. When the moment of a press did not reach the game, the result says so in `Warning` |
| Use the mouse in Play Mode | `runtime simulate_pointer`: move, down, up, or click at a point. It returns what the event reached in `Hits`, and warns when a click reaches nothing. A drag is `down`, `move`, and `up` sent one at a time. No option sets how long a press lasts | `simulate-mouse-input`: click, long-press, **scroll**, move by a delta, and **check which 3D object a point hits without clicking**. `simulate-mouse-ui`: click, **long-press for a set time**, and **drag in one command** on uGUI and UI Toolkit elements. It returns the name of the element it hit, which by default is the one a real click would hit; **with `--bypass-raycast`, it also reaches a uGUI element behind an overlay that blocks raycasts**, picked by its hierarchy path |
| Compile and read the errors | `unity recompile`: waits for the compile and returns each error with its file, line, column, and code. Run it again with nothing changed, and it only says that the errors are still there and that nothing was recompiled, so read the errors themselves with `console get` | `compile`: run it again with nothing changed, and it says so and **returns the errors again**. For some errors, it **adds what to try next** in `NextActions` |
| Open a project that has compile errors | The Editor stops at Unity's "Enter Safe Mode?" prompt. In Safe Mode the Pipeline package does not load, so the official Unity CLI cannot control the Editor | `launch` **presses Ignore on the Safe Mode prompt** and waits for the Editor to start, so `compile` can list the errors (macOS and Windows). When the errors keep uloop itself from loading, `launch` **shows them** |
| Read the Console | `console get`: set a minimum severity and how many of the newest entries to return, and follow only new entries with a cursor. But every entry carries its stack trace, with no way to leave it out (6,112 bytes for the newest 20 logs, with `--result-only`) | `get-logs`: filter by type, **search the text or stack traces with plain text or a regex**, and read only what is new since an earlier answer. **Stack traces only when asked** (**1,203 bytes** for the same 20 logs, 1,526 with stack traces). A log that repeats in a row is returned once, with its count |
| Capture the screen | `capture`: the Game view or the Scene view, from a camera you name too (when several cameras have that name, it captures one of them without saying so). Also any open Editor window, but not in a batch mode Editor. **Also a single UI Toolkit element** (Unity 6000.7+). It returns only the image and its size, so the coordinates to click have to be estimated from the image. The image comes as base64 text in the result (38,421 bytes for a 1280x720 Game view). `--output-path` returns only the path | `screenshot`: **returns it in a form that is easy for an agent to understand**. In Play Mode, `--annotate-elements` labels the clickable UI elements A, B, C, and so on, and also lists **the name, type, and click coordinates of each**. The agent **passes these to `simulate-mouse-ui` as they are, with no coordinates to estimate**. `--annotate-raycast-grid` gives the coordinates of 3D objects with a collider too (click them with `simulate-mouse-input`). The image is saved to a file and only its path is returned, which **keeps it out of the agent's context** (**489 bytes** for the same Game view). Captures Editor windows such as the Console or the Inspector **in a batch mode Editor too**, once they are open. Can **capture from a camera you choose**, by name or by path; when several cameras have the name, it lists them instead of picking one. Can also **render a prefab on its own** |
| Restart the Editor | `unity close`, then `unity open --until-ready` | `launch -r`: **one command**, and it waits until the Editor can take commands |
| Run the Editor without a window | `unity open --batchmode`: when scripts do not compile, the Editor exits before it is ready; passing `--args "-ignorecompilererrors"` keeps it running. Uses 25% CPU while idle | `launch --batch`: **starts with no extra option even when scripts do not compile**. Uses **1.8%** CPU while idle |
| Control Play Mode | `editor.playmode start` / `pause` / `stop` | `control-play-mode`: also **step one frame at a time**, and choose what happens to unsaved scene changes |
| Run C# in the Editor | `script eval`: whole scripts with `using` lines, top-level methods and types, and `await`; `--file` runs a `.cs` file and `--dry-run` only compiles; `script run` runs a project `.cs` file with JSON arguments. Code that fails halfway leaves its changes in the scene, and one Undo does not take back plain C# changes | `execute-dynamic-code`: plain statements, or statements together with the types and methods they need, plus JSON parameters and `await`. Lists and dictionaries come back as JSON, and `--code-file` runs a `.cs` file. **Can wait through a domain reload the code triggers** (`--wait-for-domain-reload`). **With `--undoable`, the open scenes go back when the code fails, and one Undo takes back everything it changed there when it succeeds** |
| Find what makes Play Mode slow | `diagnostics profiler_record` to record, then `profiler_summary`, `profiler_frame`, `profiler_sample`, and others to look into the slow frames step by step, down to the method | `profile`: **one command names the methods behind the slow frames**, `--lines` shows **the time of each source line** of one of them, and `--compare` what a fix has changed |
| Save Profiler captures and memory snapshots | `diagnostics profiler_record`, `diagnostics memory_snapshot` | Call `ProfilerDriver` (recording) and `MemoryProfiler.TakeSnapshot` (snapshots) through `execute-dynamic-code` |
| Read scenes and prefabs | `scene get_hierarchy`: a whole scene, or the tree under a GameObject or a prefab asset, with a depth limit | `get-hierarchy`: start from a GameObject, **the current selection**, or a prefab asset, limit the depth, and leave out inactive objects. `find-game-objects` searches by name, tag, component, and more, and returns the field values of the components |
| Edit scenes and assets | Dedicated commands (`gameobject`, `component`, `prefab`, `material`, `animation`, and more), so **there is no C# to write**. `job batch` runs several edits together and undoes all of them if one fails, but it has no loops or conditions | `execute-dynamic-code`: edits in C#, so **one run covers edits with loops and conditions too**. With `--undoable`, the open scenes go back to how they were when the code fails |
| Create a project | `unity projects create`: choose the Editor version and the template; it adds the Pipeline package too. **The same command can install a missing Editor and its modules, create the remote repository, and link the project to Unity Cloud** | `create-project`: choose the Editor version and the template; it adds the uloop package and a `.gitignore`, and starts Unity. **It waits until the Editor can take commands, and installs the agent skills**. On macOS and Windows, `--install-editor` installs a missing Editor too, without its modules |
| Add a package | `package add <name> --confirm true`. `--wait` waits until the package is added | Edit `Packages/manifest.json` and run `compile`: it loads the packages before it compiles, and when they cannot be loaded, it returns the reason |

## Where the official Unity CLI leads

| What you want to do | Official Unity CLI |
|---|---|
| Install and manage Unity Editors and modules | `unity install`, `unity editors`, `unity install-modules` |
| Sign in and check licenses | `unity auth`, `unity license` |
| Build and test in CI without opening the Editor | `unity build`, `unity test` (JUnit reports, sharding, retries, code coverage) |
| Operate a built game while it runs outside the Editor | `unity command --runtime`: read logs, send key and mouse input, run C# (not with IL2CPP), and more. Works with development builds for Windows, macOS, and Linux |

Commands without the `unity` prefix are Editor-side commands of the `com.unity.pipeline` package, run with `unity command`.

A typical setup uses both: `unity install` and `unity open` to get the right Editor, `uloop` for the agent's loop of editing, compiling, testing, and checking the game in that Editor, and `unity build` / `unity test` in CI.

Compared against the official Unity CLI 1.4.0 and `com.unity.pipeline` 1.2.0, using uloop with Unity package 3.47.0 and dispatcher 3.28.0 (measured December 29, 2026), on macOS with Unity 6000.5.8f1 and Input System 1.20.2, in a batch mode Editor. Sizes are the bytes each command printed. CPU is the share of one core over 30 seconds, measured side by side in two projects that each had only one of the two packages. Both tools change quickly; `unity --help` and `unity command` list what your version has.

# Demos

Each clip is a real Claude Code session driving a small voxel game through `uloop`. Stretches where only the terminal changes are sped up; the game plays at real speed.

## Launch Unity: `launch`

`uloop launch` opens the project in the Unity version it specifies and returns once the Editor can take commands. `uloop launch --batch` starts it in batch mode with no window, and most commands work as usual.

https://github.com/user-attachments/assets/9e1edafe-07e6-4439-862f-4bbe6ff86f0f

## Add a feature and test it: `compile`, `run-tests`

Claude adds a glowing torch block, builds the project with `compile`, and runs the EditMode tests with `run-tests`. It fixes the test that fails, then checks the torch at night in Play Mode.

https://github.com/user-attachments/assets/98bba49f-1846-4b8e-9702-733207e8318f

## Change code during Play Mode: `hot-reload`

Claude adds a double jump and applies it with `hot-reload` without leaving Play Mode, then presses Space with `simulate-keyboard` to measure the jump heights.

https://github.com/user-attachments/assets/fdba761a-b65a-4297-92f1-5cb274f4c4cf

## Stop on a line and read that frame: `pause-point`

The first time water flows into a gap, `pause-point` stops the game on the line that decides a cell's new water level and returns that frame's local variables, fields, and call path. A watch expression then tracks the water level along the channel while the water advances one tick at a time.

https://github.com/user-attachments/assets/99ef7b4a-b32f-4e75-9aa8-9e976f7b0078

## Run C# inside the game: `execute-dynamic-code`

`execute-dynamic-code` runs C# in the running game. Claude stacks ten glass blocks in front of the player, then renders a wide shot of the tower from a temporary camera.

https://github.com/user-attachments/assets/804d81bc-e019-4423-bfcd-089cd0e207c2

## Capture what the game shows: `screenshot`

Claude finds the lake with `execute-dynamic-code`, moves the camera high above it, and captures the view with `screenshot`, then hides the HUD and takes the shot again.

https://github.com/user-attachments/assets/da9302a6-7785-4b21-affa-e6f814094c48

## Read the scene: `get-hierarchy`, `find-game-objects`

`get-hierarchy` returns the running scene's tree (saving it to a file when it is large), and `find-game-objects` reads the Player's components.

https://github.com/user-attachments/assets/ccb960a9-fa8a-40d8-b72c-7e24e11d32c8

## Press keys: `simulate-keyboard`

`simulate-keyboard` holds W through the Input System. The player walks off the bank into the lake, and a screenshot confirms the underwater view.

https://github.com/user-attachments/assets/7b7abb7c-6d87-464e-b7d7-223109c27d30

## Move and click the mouse: `simulate-mouse-input`

`simulate-mouse-input` moves the mouse gradually, the way a hand would, to break three blocks and fill the hole with water.

https://github.com/user-attachments/assets/0ecf0876-8230-4b4d-b51a-fe72cf9ca4c7

# Quickstart

This guide installs three things — the CLI, the Unity package, and the skills — so that your LLM tool can drive Unity. You can install everything from the terminal or from the Unity UI; either path is complete on its own.

## Before you begin

Make sure you have:

- A Unity project on Unity 2022.3 or later
- An LLM tool that can load skills, such as Claude Code or Codex

> [!NOTE]
> **Upgrading from V2**: if the project has custom tools written against the V2 API, compile errors appear right after the V3 package is installed. This is expected. Do not fix them by hand: choose `Ignore` in Unity's Safe Mode prompt on startup, then press **Migrate** in the migration window that opens automatically (`Window > Unity CLI Loop > Custom Tool Migration`). See [Migrating Custom Tools and Skills to V3](Packages/src/Documentation~/migration-v2-to-v3.md) for the full procedure.

> [!NOTE]
> **macOS permissions**: when Unity does not answer, `uloop status` looks at Unity's windows for a dialog that blocks it, and `uloop get-dialogs` / `uloop press-dialog-button` read and press that dialog; `uloop launch` can also answer Unity's Safe Mode prompt this way. Allow the app that runs uloop (your terminal or LLM tool) under System Settings > Privacy & Security > Accessibility; macOS does not ask for it. Without it uloop still works, but it cannot look in Unity's windows for dialogs or press them; Unity 6000.7 or later still reports its own dialogs to `uloop status`.

## Install from the terminal

### Step 1: Install the CLI

**macOS, Linux (x86_64), Windows Git Bash:**

On Linux, focus-window is not supported.

```sh
curl -fsSL https://raw.githubusercontent.com/hatayama/unity-cli-loop/main/scripts/install.sh | sh
```

**Windows PowerShell:**

```powershell
irm https://raw.githubusercontent.com/hatayama/unity-cli-loop/main/scripts/install.ps1 | iex
```

**Homebrew (macOS):**

```bash
brew install hatayama/tap/uloop
```

Check that the install worked:

```bash
uloop -v
```

The install succeeded when the first line shows the CLI version (for example `3.0.1`).

<details>
<summary>Automatic CLI updates</summary>

While you use it, the CLI checks for a newer release at most once a day and installs it; the new version takes effect from the next command.

- Stay on one version: `uloop update --to-version <version>` installs that release and holds it there. Run `uloop update` to resume automatic updates.
- Turn automatic updates off: set `ULOOP_DISABLE_SELF_UPDATE=1` in the environment.
- Homebrew installs never update themselves; use `brew upgrade uloop` (and `brew pin uloop` to hold a version).

</details>

For a new project, one more command does the rest. It creates the project, installs the package and the skills, and starts Unity:

```bash
uloop create-project my-game
```

The project is a 3D one, made with the newest Unity you have installed. Pass `--template 2d` for 2D, or `--editor-version <version>` for another Unity version. On macOS and Windows, add `--install-editor` to install Unity too when it is missing. The skills go into `.claude` and `.agents`.

For a project you already have, go on with step 2.

### Step 2: Install the Unity package

Run this in the root of your Unity project:

```bash
uloop package install
```

This adds the OpenUPM scoped registry and the `io.github.hatayama.uloopmcp` dependency to `Packages/manifest.json`. Add `--version <x.y.z>` to pin a specific version.

Then launch Unity. If Unity is already running, this focuses that window instead:

```bash
uloop launch
```

Once Unity is up, the package is installed into the project. The next step reads the skills from the installed package.

### Step 3: Install the skills

Run the command for your LLM tool in the root of your Unity project:

```bash
# Claude Code
uloop skills install --claude

# Codex and other tools that read .agents/skills
uloop skills install --agents

# Install at the root of the Git repository that contains the Unity project
uloop skills install --claude --root git

# Install globally instead of into the project
uloop skills install --claude --global

# Sync into any directory (e.g. an external skill-package store)
uloop skills install --output-dir path/to/skills
```

## Install from the Unity UI

### Step 1: Install the Unity package

In `Window > Package Manager`, press "+", choose **Add package from git URL**, and enter:

```text
https://github.com/hatayama/unity-cli-loop.git?path=/Packages/src
```

<details>
<summary>Installing from the OpenUPM scoped registry</summary>

1. In `Project Settings > Package Manager`, add this entry to Scoped Registries:
```text
Name: OpenUPM
URL: https://package.openupm.com
Scope(s): io.github.hatayama.uloopmcp
```
2. In `Window > Package Manager`, select OpenUPM under My Registries and install Unity CLI Loop.

</details>

### Step 2: Install the CLI

Open `Window > Unity CLI Loop > Settings` and press **Install CLI**:

<img width="350" alt="Settings window before the CLI is installed, showing the Install CLI button" src="Packages/src/Documentation~/images/settings-cli-not-installed.png" />

You are done when the CLI version is shown and the button changes to **Uninstall CLI**:

<img width="350" alt="Settings window after CLI detection succeeds, showing a green indicator and the CLI version" src="Packages/src/Documentation~/images/settings-cli-installed.png" />

### Step 3: Install the skills

In the same Settings window, select your target — for example **Claude Code**, or **Common (.agents)** for Codex and other tools that read `.agents/skills` — and press **Install Skills**:

<img width="350" alt="The Skills section of the Settings window, with a target selected and the Install Skills button ready" src="Packages/src/Documentation~/images/settings-skills-install.png" />

<details>
<summary>Working alongside V2 projects</summary>

Projects on the V2 package and V3 projects can coexist on the same machine. Keep the V3 CLI installed: in a V2 project, the `uloop` command automatically uses the V2 CLI (downloaded on first use; Node.js 22 or later is required).

Do not press **Update CLI** or **Downgrade CLI** in a V2 project's Settings window, and do not reinstall the V2 CLI with `npm install -g uloop-cli`. The old npm `uloop` would hide the V3 CLI. If that has already happened, run `npm uninstall -g uloop-cli`, then run the CLI installer from Step 1 of "Install from the terminal" again or press **Install CLI** in the Settings window.

</details>

That's it! After installing Skills, LLM tools can automatically handle instructions like these:

| Your Instruction | Skill Used by LLM Tools |
|---|---|
| "Launch Unity for this project" | `/uloop-launch` |
| "Fix the compile errors" | `/uloop-compile` |
| "Apply this fix right now without compiling" | `/uloop-hot-reload` |
| "Run the tests and tell me why they failed" | `/uloop-run-tests` + `/uloop-get-logs` |
| "Check the scene hierarchy" | `/uloop-get-hierarchy` |
| "Play the game and bring Unity to the front" | `/uloop-control-play-mode` + `/uloop-focus-window` |
| "Bulk-update prefab parameters" | `/uloop-execute-dynamic-code` |
| "Take a screenshot of Game View and adjust the UI layout" | `/uloop-screenshot` + `/uloop-execute-dynamic-code` |
| "Replay the recorded input" | `/uloop-replay-input` |
| "Pause at this line and investigate the bug" | `/uloop-pause-point` |


<details>
<summary>All 21 Bundled Skills</summary>

- `/uloop-launch` - Launch Unity with correct version
- `/uloop-status` - Check whether Unity can take a command now, and cancel the running command when it does not finish and others wait for it
- `/uloop-compile` - Execute compilation
- `/uloop-get-logs` - Get console logs
- `/uloop-run-tests` - Run tests
- `/uloop-hot-reload` - Apply method-body changes to running code instantly, without recompiling
- `/uloop-clear-console` - Clear console
- `/uloop-focus-window` - Bring Unity Editor to front
- `/uloop-get-hierarchy` - Get scene hierarchy
- `/uloop-find-game-objects` - Find GameObjects
- `/uloop-screenshot` - Capture EditorWindow
- `/uloop-pause-point` - Pause execution at any line and capture variables
- `/uloop-set-game-view-size` - Read and set the Game View custom resolution
- `/uloop-game-view-mode` - Show or switch the Game view tab between Game view and Device Simulator, matching its orientation, or pick the simulated device
- `/uloop-record-video` - Record the Game View or an Editor window and get back frame sheets and change numbers an agent can read; one command can record around an action
- `/uloop-profile` - Find the methods and source lines that make Play Mode stutter or allocate garbage, and compare before and after a fix
- `/uloop-simulate-mouse-ui` - Simulate mouse click, long-press, and drag on PlayMode UI elements
- `/uloop-simulate-mouse-input` - Simulate mouse input in PlayMode via Input System
- `/uloop-simulate-keyboard` - Simulate keyboard input in PlayMode via Input System
- `/uloop-replay-input` - Replay input recorded in the Recordings window during PlayMode
- `/uloop-control-play-mode` - Control Play Mode
- `/uloop-execute-dynamic-code` - Execute dynamic C# code

</details>

<details>
<summary>Direct CLI Usage (Advanced)</summary>

You can also call the CLI directly without using Skills:

```bash
# List available tools
uloop list

# Create a new Unity project and open it
uloop create-project my-game

# Launch Unity project with correct version
uloop launch

# On macOS and Windows, install the project's Unity version first when it is missing, then launch
uloop launch --install-editor

# Launch with build target (Android, iOS, StandaloneOSX, etc.)
uloop launch -p Android

# Quit running Unity and restart
uloop launch -r

# Launch with no window (batch mode)
uloop launch --batch

# Execute compilation
uloop compile

# Compile without waiting for Domain Reload
uloop compile --no-wait-for-domain-reload

# Apply the method bodies of changed .cs files to running code without recompiling
uloop hot-reload

# Get logs
uloop get-logs --max-count 10

# Run tests
uloop run-tests --filter-type all

# Run the EditMode and PlayMode tests with one command
uloop run-tests --test-mode All

# Run only the tests your edits can affect
uloop run-tests --affected

# Execute dynamic code
uloop execute-dynamic-code --code 'using UnityEngine; Debug.Log("Hello from CLI!");'
```

</details>

## Configuration for Claude Code

Claude Code runs shell commands inside a sandbox, and the sandbox blocks network access by default. The IPC connection to Unity is also affected, so `uloop` fails with `UNITY_NOT_REACHABLE` (`connect: operation not permitted`) at the moment it tries to connect — even when Unity itself is running fine.

Add `uloop *` to `sandbox.excludedCommands` in `~/.claude/settings.json` to exclude `uloop` commands from the sandbox:

```json
{
  "sandbox": {
    "excludedCommands": ["uloop *"]
  }
}
```

The pattern is matched against **the command string as typed**, so invocations starting with `uloop` are excluded. See [docs/claude-code-sandbox.md](docs/claude-code-sandbox.md) for details and measured results.

# How It Works

A `uloop` command reaches the Unity Editor through the following chain:

- **The global `uloop` dispatcher** — the single entry point on PATH. It interprets the command and delegates it to the runner for the target project
- **`uloop-project-runner`** — the per-project runner. The version to use is determined by each project's `.uloop/project-runner-pin.json` (the pin) and downloaded automatically into a per-version user cache, which is how multiple projects on different versions coexist on one machine → [project runner pin details](docs/project-runner-pin.md)
- **The IPC server inside the Unity Editor** — accepts connections from the runner, executes Unity APIs, and returns the results

The connection uses **no TCP ports**. It goes over a Unix domain socket on macOS/Linux and a named pipe on Windows, so there is no port to configure and no port collision with other Editor instances.

# Design Philosophy

Unity CLI Loop does not chase tool count. With dynamic C# code execution (`execute-dynamic-code`), almost any Unity Editor operation can be accomplished through a single tool.

Too many tools make it harder for AI to choose the right one. And even when tools are packaged as Skills, each tool's description still consumes the context window. We believe keeping tools to the essential minimum is good design.

Dedicated tools exist only for operations that dynamic code execution cannot handle by nature — such as frame-spanning input simulation and screenshot capture — and for operations called so frequently in the development loop, like `compile` and `get-logs`, that generating C# code each time would waste tokens.

When you find yourself wanting a new dedicated tool, a Skill usually suffices. Write the routine operation down as SKILL.md instructions, a shell script, or a C# snippet passed to `execute-dynamic-code`, and the AI just invokes it. The skill body is loaded only at startup and nothing has to be regenerated per run, so the additional token cost is close to zero. See the [Custom Tool Development Guide](Packages/src/Documentation~/custom-tools.md#custom-skills-for-your-tools) for how to build one.

# Key Features

For detailed descriptions and usage examples of every tool, see the **[Tool Reference](Packages/src/Documentation~/tools.md)**.

## Development Loop Tools
- `compile` - Run compilation and return errors and warnings
- `get-logs` - Retrieve the same logs as the Console, filtered by type or search string
- `run-tests` - Run Unity Test Runner (EditMode, PlayMode, or both): all tests, a filtered part, or only what a change can affect
- `hot-reload` - Apply method-body changes to running code instantly, without recompiling
- `pause-point` - Pause PlayMode at any line without editing code and read the variables at that moment

## Unity Editor Automation & Discovery Tools
- `clear-console` - Clear the Console logs
- `find-game-objects` - Search scene objects and inspect components
- `get-hierarchy` - Retrieve the scene structure as JSON
- `focus-window` - Bring the Unity Editor window to the front
- `screenshot` - Save screenshots of EditorWindows, the Game View, or a camera you choose
- `set-game-view-size` - Read and set the Game View custom resolution
- `game-view-mode` - Show or switch the Game view tab between Game view and Device Simulator, matching its orientation, or pick the simulated device
- `record-video` - Record the Game View or an Editor window to MP4 (WebM on Linux) and return frame sheets and per-frame change numbers; with ffmpeg, cut frames out afterward
- `profile` - Measure Play Mode and name what makes frames slow, takes the most time and allocates the most garbage; `--lines` shows the source lines of one method, `--compare` the difference to the measurement before
- `control-play-mode` - Play, stop, and pause Play Mode
- `execute-dynamic-code` - Execute dynamic C# code

## PlayMode Automated Testing Tools
- `simulate-mouse-ui` - Simulate mouse operations on UI elements (via EventSystem)
- `simulate-mouse-input` - Simulate mouse input via Input System
- `simulate-keyboard` - Simulate keyboard input via Input System
- `replay-input` - Replay input recorded in the Recordings window during PlayMode

## Unity CLI Loop Extension Development

Add project-specific custom tools in a type-safe way without touching the core package. One static method in an `Editor` folder is enough:

```csharp
using System.ComponentModel;
using io.github.hatayama.UnityCliLoop.ToolContracts;

public static class MyCommands
{
    [UnityCliLoopTool, Description("Place enemies in a row.")]
    public static string PlaceEnemies([Description("How many enemies")] int count = 5)
    {
        return count + " enemies placed";
    }
}
```

```bash
uloop place-enemies --count 10
# {"Result":"10 enemies placed","Success":true}
```

`uloop list` and `uloop place-enemies --help` show the new command with its options. Write the tool as a class instead when its response should have fields of its own.

Ship a `Skill/SKILL.md` alongside your tool and AI agents discover it automatically.

For the rules of both forms and how to write Skills, see the **[Custom Tool Development Guide](Packages/src/Documentation~/custom-tools.md)**.

## Other

### Unity CLI Loop Files

`UserSettings/UnityCliLoopSettings.json` stores per-user editor settings and should always remain local-only.

The `.uloop/` directory at the project root stores CLI cache, tool registry, and runtime outputs. Most of its contents are local-only, but some files can optionally be git-tracked for team sharing.

| File | Purpose | Git-track? |
|------|---------|------------|
| `project-runner-pin.json` | Project runner version contract used by the global dispatcher | Optional |
| `settings.tools.json` | Per-tool enable/disable preferences | Optional |
| `settings.skills.json` | Skill install location (Unity project root or Git repository root) | Optional |
| `tools.json` | Auto-generated CLI tool registry | No |
| `outputs/` | Runtime outputs (test results, screenshots, hierarchy dumps) | No |

> [!TIP]
> **Recommended `.gitignore` pattern**
>
> ```gitignore
> **/.uloop/*
> !**/.uloop/settings.tools.json
> !**/.uloop/settings.skills.json
> ```
>
> This ignores auto-generated files and runtime outputs while allowing team-shared configuration to be tracked.
> Remove a `!` line if you don't need to share that setting (tool enable/disable preferences or the skill install location).
>
> `project-runner-pin.json` does not need to be tracked: the Editor rewrites it every time it opens the project, and `uloop` falls back to the pin inside the installed package. Track it (add `!**/.uloop/project-runner-pin.json`) only if you run `uloop` commands that use the pinned runner in a fresh clone that has never been opened in Unity, such as on CI.

## License
MIT License
