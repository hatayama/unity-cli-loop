# Tool Reference

English | [日本語](tools_ja.md)

Detailed descriptions of the tools built into Unity CLI Loop. For the big picture and the design philosophy, see the [README](../../../README.md).

## Development Loop Tools

### 1. compile - Execute Compilation
Performs AssetDatabase.Refresh() and then compiles, returning the results after Domain Reload completes. Can detect errors and warnings that built-in linters cannot find.
You can choose between incremental compilation and forced full compilation.
Use `--no-wait-for-domain-reload` only when you need the fire-and-forget path.
```text
→ Execute compile, analyze error and warning content
→ Automatically fix relevant files
→ Verify with compile again
```

### 2. get-logs - Retrieve Logs Same as Unity Console
Filter by LogType or search target string with advanced search capabilities. You can also choose whether to include stacktrace.
This allows you to retrieve logs while keeping the context small.
**MaxCount behavior**: Returns the latest logs (tail-like behavior). When MaxCount=10, returns the most recent 10 logs.
**Reading only new logs**: Every answer has `Next`, the position up to which the Console was read. Pass it as `After`, and the answer has only the logs that came later. If the Console was cleared in the meantime, the answer has all logs it holds now, and `Message` says so.
**Advanced Search Features**:
- **Regular Expression Support**: Use `UseRegex: true` for powerful pattern matching
- **Stack Trace Search**: Use `SearchInStackTrace: true` to search within stack traces
```text
→ get-logs (LogType: Error, SearchText: "NullReference", MaxCount: 10)
→ get-logs (LogType: All, SearchText: "(?i).*error.*", UseRegex: true, MaxCount: 20)
→ get-logs (LogType: All, SearchText: "MyClass", SearchInStackTrace: true, MaxCount: 50)
→ get-logs (LogType: Error, After: "128-4310-9f3a")
→ Identify cause from stacktrace, fix relevant code
```

### 3. run-tests - Execute TestRunner (EditMode, PlayMode, or both)
Executes Unity Test Runner and retrieves test results. You can set conditions with FilterType and FilterValue.
- TestMode: EditMode (default), PlayMode, or All, which runs the EditMode tests and then the PlayMode tests and returns both results in one answer
- FilterType: all (all tests), exact (individual test method name), regex (regex over full test names), assembly (assembly name), class (test class name, bare or namespace-qualified), category (category of the test, its fixture, or its assembly)
- FilterValue: Value according to filter type (class name, namespace, etc.)
- UnsavedChanges: How to handle unsaved loaded Scene and Prefab Stage changes before tests. `save` (default) writes them, `fail` stops if any remain, `discard` reloads disk state (Untitled scenes fail).
- RerunFailed: Rerun only the tests that failed or were inconclusive in the most recent completed run of the same TestMode. Cannot be combined with FilterType or FilterValue.
- ListOnly: List the tests the filter selects, and their categories, without running any. The full list is written to a JSON file. Cannot be combined with options that only affect a run.
- LogStackTraces: Leave the project's log stack trace settings in place during the run. By default run-tests turns them off, because each stack trace grows the Editor's native memory and `Editor.log`, and only an Editor restart frees that memory. By default, a failure raised only by a logged error or exception has no `File` or `Line`, and a test that reads a log's stack trace fails; rerun with this option in those cases.
Test results can be output as xml. The output path is returned so AI can read it.
This is also a strategy to avoid consuming context.
```text
→ run-tests (FilterType: exact, FilterValue: "PlayerControllerTests.TestJump")
→ run-tests (--unsaved-changes fail, stop if editor changes are unsaved)
→ run-tests (FilterType: category, FilterValue: "Smoke")
→ run-tests (--list-only, see which tests and categories exist without running them)
→ run-tests (--rerun-failed, rerun only what failed in the last completed run)
→ run-tests (--test-mode All, run the EditMode and PlayMode tests with one command)
→ Check failed tests, fix implementation to pass tests
```
> [!WARNING]
> During PlayMode test execution, Domain Reload is forcibly turned OFF unless `--respect-enter-play-mode-settings` is specified. (Settings are restored after test completion)
> Note that static variables will not be reset while Domain Reload is forced OFF. With `--respect-enter-play-mode-settings`, the project setting decides whether they are reset.
> Pass `--respect-enter-play-mode-settings` to keep the project's Enter Play Mode settings instead of forcing Domain Reload off.

### 4. hot-reload - Apply Method-Body Changes Instantly Without Recompiling
Applies the method bodies of edited `.cs` files directly to the running Editor (EditMode / PlayMode) without a recompile or a Domain Reload in between. No attributes or source markers are required, and access to private / internal members, static methods, async methods, and iterators all work. You can fix game logic without leaving PlayMode and see the new behavior on the spot.

Adding new methods and fields is also supported (added members are visible only to edited code in the same file). Adding new types, or members referenced from other files, requires `compile`. Methods that cannot be applied are reported per method as `Skipped` / `Failed`, and one failing method does not stop the rest from applying.

Requiring no prior setup is another distinguishing point. Some existing hot-reload approaches require tagging target methods with an attribute ahead of time and compiling them in, or limit which kinds of methods can be targeted. uloop's hot reload needs none of that preparation and applies to any method of an already-running PlayMode after the fact. Beyond method-body edits, it can also apply changes to local variable types and to method signatures such as return types and parameters.

### 5. pause-point - Pause at Any Line and Read Variables Without Editing Code
Pauses PlayMode at any source `file:line` without editing source or recompiling. It patches the already-compiled method directly, so it can be armed in the middle of a PlayMode session.

The hit response carries `CapturedVariables` — the method's locals, its parameters, and the `this` instance fields, captured **immediately before** the target line runs, exactly like an IDE breakpoint. Because the values are point-in-time strings rather than live references, they remain valid evidence after Unity resumes. This removes the round trip of sprinkling `Debug.Log` and recompiling.

Three capture modes are available. `single-shot` (the default) disarms after the first hit, `continuous` pauses on every hit and keeps a history, and `trace` records hits without pausing. Watch expressions (`enable-watch` / `get-watch-values`) re-evaluate automatically on each paused Step, letting you follow a value frame by frame.

> [!NOTE]
> The Editor's Code Optimization mode must be Debug (enabling is rejected with instructions when it is set to Release). Compilation or a domain reload clears the patch, so re-arm it afterwards.

```text
→ enable-pause-point (File: "Assets/Scripts/Enemy.cs", Line: 42, Await: true,
                      Trigger: "simulate-keyboard --action Press --key Space")
→ Read the locals, parameters, and fields at that moment from CapturedVariables
→ Identify and fix the cause
```

## Unity Editor Automation & Discovery Tools

### 6. clear-console - Log Cleanup
Clear logs that become noise during log searches.
```text
→ clear-console
→ Start new debug session
```

### 7. find-game-objects - Search Scene Objects
Retrieve objects and examine component parameters. Also retrieve information about currently selected GameObjects (multiple selection supported) in Unity Editor.
```text
→ find-game-objects (RequiredComponents: ["Camera"])
→ Investigate Camera component parameters

→ find-game-objects (SearchMode: "selected")
→ Get detailed information about currently selected GameObjects in Unity Editor (supports multiple selection)

→ find-game-objects (PrefabPath: "Assets/UI/Panel.prefab", RequiredComponents: ["Button"])
→ Read the components inside a prefab asset without opening it
```

### 8. get-hierarchy - Analyze Scene Structure
Retrieve information about the currently active Hierarchy in nested JSON format. Works at runtime as well.
**Inline or File Output**: A hierarchy of 16 KB or less as one-line JSON comes back in the response as `Context` and `Hierarchy`. A larger one is saved as JSON in the `{project_root}/.uloop/outputs/HierarchyResults/` directory and the response returns only the file path, keeping token use low for large scenes.
**Selection Mode**: Use `uloop get-hierarchy --use-selection` to get hierarchy starting from currently selected GameObject(s) in Unity Editor. Supports multiple selection - when parent and child are both selected, only the parent is used as root to avoid duplicate traversal.
**Prefab Assets**: Use `uloop get-hierarchy --prefab-path Assets/UI/Panel.prefab` to get the tree inside a prefab or model asset without opening it.
```text
→ Understand parent-child relationships between GameObjects, discover and fix structural issues
→ A small hierarchy comes back in the response; a large one is saved to a file and only its path is returned
→ uloop get-hierarchy --use-selection
→ Get hierarchy of currently selected GameObjects without specifying paths manually
```

### 9. focus-window - Bring Unity Editor Window to Front (macOS & Windows)
Ensures the Unity Editor window becomes the foreground application on macOS and Windows Editor builds.
Great for keeping visual feedback in sync after other apps steal focus. (Linux is currently unsupported.)

### 10. screenshot - Take a Screenshot of EditorWindow
Take a screenshot of any EditorWindow as a PNG. Specify the window name (the text displayed in the title bar/tab) to capture.
When multiple windows of the same type are open (e.g., 3 Inspector windows), all windows are saved with numbered filenames.
Supports three matching modes: `exact` (default), `prefix`, and `contains` - all case-insensitive.

Use `CaptureMode: rendering` to capture the Game View's rendering output directly instead of the EditorWindow's appearance. This is for grabbing the in-game picture without the Editor's window chrome or scaling getting in the way. It works in PlayMode and in Edit Mode, where it draws the open scenes as they are now, unsaved edits included.
In PlayMode, add `AnnotateRaycastGrid: true` to overlay a coordinate grid on the captured image, which makes it easier for an AI looking at the image to pick coordinates to pass to `simulate-mouse-input`.

Use `uloop set-game-view-size --width 1920 --height 1080` to pin a custom Game View resolution. Do this when you want the coordinate space of `CaptureMode: rendering` to stay stable across runs (run it without arguments to read the current resolution). The pinned size is kept as a `uloop` entry in the Game View size dropdown and saved in Unity's user-wide preferences; run `uloop set-game-view-size --reset` to remove it and restore the previous selection. Under the Device Simulator the size does not apply; switch with `uloop game-view-mode --to GameView` first.
```text
→ screenshot (WindowName: "Console")
→ Save Console window state as PNG
→ Provide visual feedback to AI
```

### 11. record-video - Record the Game View During Play Mode
Use `uloop record-video` to record the Game View while Play Mode runs. `start` returns immediately so other commands can run during capture; `stop` finalizes an MP4 (WebM on Linux) under `.uloop/outputs/Videos/`:
```text
uloop record-video --action start
uloop simulate-keyboard --key W --duration 2
uloop record-video --action stop
```

### 12. profile - Find What Makes Play Mode Slow
Use `uloop profile` to measure Play Mode without writing Profiler code. It names what made the frames over the limit slow, what takes the most time per frame, and which methods allocate the most garbage. `--lines` then shows the source lines of one method, and `--compare` puts the previous measurement beside the new one, so a fix applied with `hot-reload` can be checked without leaving Play Mode:
```text
uloop profile --seconds 5
uloop profile --seconds 5 --lines Spiker.Update
uloop hot-reload
uloop profile --seconds 5 --compare
```
`--trigger "<uloop command>"` runs a command while it measures, and `--action start` / `--action stop` measure around several commands. `--allocations` adds the file and line of the garbage. The Profiler's settings are as before afterwards.

### 13. control-play-mode - Control Play Mode
Control Unity Editor's Play Mode. Supports three actions: Play (start/resume), Stop, and Pause.

Use `uloop game-view-mode --to Simulator` before playing when the game must be checked in a device frame: it replaces the current Game view tab with the Device Simulator in place (the same as the Game / Simulator dropdown) and rotates the simulated device to match the Game view's orientation as far as Player Settings allow. `--to GameView` switches back, and running it without arguments reports which view is showing. `--device "iPhone 12"` shows that device (and implies `--to Simulator`); `--list-devices` lists the names the project offers. The play state is never changed.
```text
→ control-play-mode (Action: Play)
→ Start Play Mode to verify game behavior
→ control-play-mode (Action: Pause)
→ Pause to inspect state
```

### 14. execute-dynamic-code - Dynamic C# Code Execution
Execute C# code dynamically within Unity Editor.

Async support:
- You can write await in your snippet (Task/ValueTask/UniTask and any awaitable type)
- Cancellation is propagated when you pass a CancellationToken to the tool

Undoable runs (Edit Mode):
- With `--undoable`, the open scenes go back to their state before the run when the code fails. When it succeeds, one Undo takes back everything it changed in them

When enabled, dynamic code execution runs with full Unity Editor process permissions and can use Unity APIs, .NET APIs, and project assemblies. Disable this tool with the Tool Settings toggle when AI agents should not execute arbitrary C#.
```text
→ execute-dynamic-code (Code: "GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube); return \"Cube created\";")
→ Rapid prototype verification, batch processing automation
→ Full Unity Editor API access for trusted automation
```

## PlayMode Automated Testing Tools

### 15. simulate-mouse-ui - Simulate Mouse Input on PlayMode UI
Simulate mouse click, long-press, and drag on PlayMode UI elements. Uses EventSystem and ExecuteEvents to dispatch pointer events directly — works independently of both old and new Input System. For game logic that reads Input System (e.g. `Mouse.current.leftButton.wasPressedThisFrame`), use `simulate-mouse-input` instead.

Supports 6 actions: Click, LongPress, Drag (one-shot), DragStart/DragMove/DragEnd (split drag). Click, LongPress, and drags also reach UI Toolkit controls at their annotated coordinates, without an EventSystem.

```text
→ screenshot (CaptureMode: rendering, AnnotateElements: true)
→ Get element coordinates from AnnotatedElements (SimX/SimY)
→ simulate-mouse-ui (Action: Click, X: 400, Y: 300)
→ simulate-mouse-ui (Action: LongPress, X: 400, Y: 300, Duration: 5.0)
→ simulate-mouse-ui (Action: Drag, FromX: 100, FromY: 500, X: 400, Y: 300)
→ simulate-mouse-ui (Action: DragStart, X: 100, Y: 500)
→ simulate-mouse-ui (Action: DragMove, X: 200, Y: 400, DragSpeed: 300)
→ simulate-mouse-ui (Action: DragEnd, X: 400, Y: 300)
```
https://github.com/user-attachments/assets/c7ee9103-c282-4f90-8b01-64bb17400f3e

### 16. simulate-mouse-input - Simulate Mouse Input in PlayMode via Input System
Simulate mouse input in PlayMode via Input System. Injects button clicks, mouse delta, and scroll wheel directly into `Mouse.current`. Unlike `simulate-mouse-ui`, which fires EventSystem pointer events, this tool targets game logic that reads `Mouse.current` directly. It is available only when the Input System package is installed, and Active Input Handling must be set to `Input System Package (New)` or `Both` in Player Settings.

Supports 5 actions: Click, LongPress, MoveDelta, SmoothDelta, Scroll.

Add `--dry-run` to check what a Game View coordinate hits in 3D physics (GameObject name and path, layer, distance, hit point and normal) instead of injecting mouse input. Use it to confirm a coordinate you picked from a screenshot before sending the click. Dry-run also works in EditMode and does not require the Input System package.

```text
→ simulate-mouse-input (DryRun: true, X: 400, Y: 300)
→ simulate-mouse-input (Action: Click, X: 400, Y: 300)
→ simulate-mouse-input (Action: Click, X: 400, Y: 300, Button: Right)
→ simulate-mouse-input (Action: LongPress, X: 400, Y: 300, Duration: 2.0)
→ simulate-mouse-input (Action: MoveDelta, DeltaX: 100, DeltaY: 0)
→ simulate-mouse-input (Action: Scroll, ScrollY: 120)
→ simulate-mouse-input (Action: SmoothDelta, DeltaX: 300, DeltaY: 0, Duration: 0.5)
```

### 17. simulate-keyboard - Simulate Keyboard Input in PlayMode
Simulate keyboard key input in PlayMode via Input System. Supports single key taps, sustained holds, and multi-key combinations (e.g. Shift+W for sprinting). This tool is available only when the Input System package is installed, and Active Input Handling must be set to `Input System Package (New)` or `Both` in Player Settings. Game code must read input via Input System API (e.g. `Keyboard.current[Key.W].isPressed`), not legacy `Input.GetKey()`.

Supports 3 actions: Press (one-shot tap or timed hold), KeyDown (hold key down), KeyUp (release held key). Use Press for edge-triggered gameplay such as `Keyboard.current.spaceKey.wasPressedThisFrame`; KeyDown emits only one initial press edge and then becomes held state, so use KeyDown/KeyUp only when the test intentionally needs a held key.

```text
→ simulate-keyboard (Action: Press, Key: Space)
→ simulate-keyboard (Action: Press, Key: W, Duration: 2.0)
→ simulate-keyboard (Action: KeyDown, Key: LeftShift)
→ simulate-keyboard (Action: KeyDown, Key: W)
→ screenshot (CaptureMode: rendering)
→ simulate-keyboard (Action: KeyUp, Key: W)
→ simulate-keyboard (Action: KeyUp, Key: LeftShift)
```

### 18. replay-input - Replay Recorded Input During PlayMode
Replay recorded keyboard and mouse input during PlayMode. Loads a JSON recording and injects input frame-by-frame via Input System. Supports looping and progress monitoring. This tool is available only when the Input System package is installed, and Active Input Handling must be set to `Input System Package (New)` or `Both` in Player Settings. Create recording files first in the Unity Editor from **Window > Unity CLI Loop > Recordings** using **Start Recording** and **Stop Recording**. There is no CLI command for recording input.

```text
→ replay-input (Action: start)
→ replay-input (Action: start, InputPath: "scripts/my-play.json", Loop: true)
→ replay-input (Action: status)
→ replay-input (Action: stop)
```

Terminal-driven E2E coverage is available through one runner per shell family:

```bash
sh scripts/run-posix-e2e.sh --project-path /path/to/unity-project
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\run-windows-e2e.ps1
```

`run-posix-e2e.sh` uses the built native CLI binary by default, passes an explicit `--project-path` to every `uloop` invocation, and runs CLI recovery/readiness, simulate-mouse UI coverage, and UI Toolkit screenshot annotation and click coverage in one sequence (skip the last with `--skip-uitoolkit-annotation`). To verify `replay-input` against a JSON created in the Recordings window, run `verify-replay-via-cli.sh` separately.

## Editor Readiness Tools

### 19. status - Check Whether the Editor Can Take a Command
Use `uloop status` before sending commands when Unity may be starting, compiling, busy, or closed. It answers without side effects and reports exactly one state in its `State` field: `Busy` (a uloop command holds the command slot; other commands wait for it), `Starting`, `MainThreadBlocked` (the main thread has not run for 5 seconds or more, usually a modal dialog), `Compiling`, `ImportingAssets`, `Ready` (the only state that exits 0), `NotResponding`, `ServerUnavailable`, `NotRunning`, or `Unreachable`.

A command sent while the main thread is blocked waits for it. Once the stall reaches 30 seconds before any of the command's code has run, Unity stops the wait, releases the command slot, and the command fails with `MAIN_THREAD_BLOCKED` and the stall seconds; nothing ran, so sending it again after the block clears is safe. The dedicated error code and its guidance are rendered by project runner 3.12.3 or newer, which this package pins; an older runner shows the same message under `UNITY_RPC_ERROR`. A command whose own code blocks the main thread is not stopped; the CLI prints a stall notice on stderr every 60 seconds instead and gives up after 5 minutes with `UNITY_EDITOR_UNRESPONSIVE`, except for `execute-dynamic-code`, whose snippet may block the main thread for as long as it runs.

```text
→ status
→ State: MainThreadBlocked, SecondsSinceLastMainThreadTick: 12.3
→ Dismiss the dialog (or run focus-window to find it), then send the command once more
```
