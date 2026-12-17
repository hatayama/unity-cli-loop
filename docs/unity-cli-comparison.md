# Measured comparison with the official Unity CLI

English | [日本語](unity-cli-comparison_ja.md)

This document backs the comparison tables of the README: it records the setup, the commands, and the raw results, so the same measurement can be repeated when either tool releases a new version. First measured on 2026-12-05 with Pipeline 1.0.1; measured again on 2026-12-16 with Pipeline 1.1.0, in an Editor with its window and in batch mode.

## Versions and setup

- macOS, Unity 6000.5.8f1, Input System 1.20.0 (Active Input Handling: Input System only), uGUI 2.5.0; the EventSystem uses `InputSystemUIInputModule`.
- Official: Unity CLI 1.3.0, `com.unity.pipeline` 1.1.0 (1.0.1 on 2026-12-05).
- uloop: Unity package 3.39.14, dispatcher 3.21.3, project runner 3.17.4 (on 2026-12-05: package 3.37.0, dispatcher 3.18.4, project runner 3.15.0).
- Measured in the Editor on macOS: Play Mode for input and code changes, Edit Mode for dialogs (not in a built Player). The Game view was 2361x826 in the Editor with its window. The batch mode runs are described in their own section.
- Test surface: when Play Mode starts, the probe script below creates a Screen Space - Overlay Canvas with a uGUI Button (logs the click count), a drag box (`IBeginDragHandler` / `IDragHandler` / `IEndDragHandler`; dragging moves the box), and a hold box (`IPointerDownHandler` / `IPointerUpHandler`; logs how many seconds it was held). Keys are logged through three readings at once: (a) reading the device directly, `Keyboard.current.spaceKey.wasPressedThisFrame` / `isPressed`; (b) polling an InputAction, `action.WasPressedThisFrame()` / `action.IsPressed()`; (c) InputAction callbacks, `started` / `performed` / `canceled`.
- On 2026-12-05, compiling, tests, output sizes, and skills were measured in a second round on the same day, with the same versions, in Edit Mode unless a row says otherwise. On 2026-12-16 input, code changes, dialogs, compiling, tests (except rerunning failed tests), and output sizes were measured again, and batch mode was added. Unity was in the background (another application in front) throughout. The tests are the probe tests at the end of this document.

## Results: official Unity CLI

Commands: `unity command runtime simulate_pointer` and `unity command runtime simulate_key`, with Pipeline 1.1.0. Unity stayed in the background, and nothing focused the Game view. Each command took 0.72 to 1.1 seconds.

| Operation | Result |
|---|---|
| Click the button (`--action click`) | Reaches the game (onClick fires once) |
| Drag (`down`, then `move` +200px, then `up`) | Drags: `BeginDrag`, one `Drag` event, then `EndDrag`; the box moves to the target position. Each command takes 1.05 to 1.1 seconds |
| Long-press for 1.5 seconds (`down`, wait 1.5 seconds in the shell, then `up`) | Reaches the game; the box was held for 2.335 seconds |
| `simulate_key --key Space` (press = press and release) | (a) `wasPressedThisFrame` is true; the key is down for 1 frame (0.002 seconds). (b) `WasPressedThisFrame()` is true. (c) `started` and `performed`, then `canceled` one frame later |
| W with `--action down`, 1 second, then `--action up` | (a), (b), and (c) all see it; the key was down for 1.781 seconds |
| After the run | The other application stayed in front; the official CLI did not bring Unity to the front |

With Pipeline 1.0.1 (2026-12-05), nothing reached the game while Unity was in the background, because of the Input System default `editorInputBehaviorInPlayMode = PointersAndKeyboardsRespectGameViewFocus`. With the Game view focused, (a) and (b) never saw a press, and sending `move` released the button, so it could not drag. The Pipeline 1.1.0 changelog lists the fixes: simulated input reaches the game when the Editor is unfocused or in batch mode (UUM-153625), gameplay scripts see simulated presses and clicks on the next frame (UUM-153624), and a later `simulate_pointer` or `simulate_key` call no longer releases a button or key an earlier call is holding (UUM-163285).

## Results: uloop

Unity was in the background with another application in front.

| Operation | Result |
|---|---|
| `screenshot --capture-mode rendering --annotate-elements --elements-only` | Returns `SimX` / `SimY` for all three elements. The button and the hold box have `Interaction: Click`; the drag box has `Interaction: Drag` |
| `simulate-mouse-ui --action Click` | Reaches the game (onClick fires once) |
| `simulate-mouse-ui --action Drag` (+200px) | Drags in one command: `BeginDrag`, 62 `Drag` events, then `EndDrag`; the box moves to the target position |
| `simulate-mouse-ui --action LongPress --duration 1.5` | The box was held for 1.503 seconds |
| `simulate-keyboard --action Press --key Space` | (a) `wasPressedThisFrame` is true; the key is down for 5 frames (0.018 seconds). (b) `WasPressedThisFrame()` is true. (c) `started` and `performed`, then `canceled` 5 frames later |
| `simulate-keyboard --action Press --key W --duration 1` | Held for 1.006 seconds. (a), (b), and (c) all see it |
| After the run | The other application stays in front; uloop did not bring Unity to the front |

## Results: changing code in Play Mode

The probe logs once a second `plain=<version>` from a private method without an attribute (`PlainVersion`) and `tagged=<version>` from a public `[MethodReload]` method (`TaggedVersion`). Unity was in the background during Play Mode.

| Step | Official `script.methodreload reload <file>` | uloop `hot-reload` |
|---|---|---|
| Change the version string in both methods | Applied `TaggedVersion` only (the result listed `OfficialCliProbe.TaggedVersion`); `plain` kept the old version, with no error | Applied both (`PatchedTotal=2`) |
| Add a public field `ExtraCounter` and increment it in `TaggedVersion` | Failed to compile: CS1061, `'OfficialCliProbe' does not contain a definition for 'ExtraCounter'`; nothing was applied | Applied; the field counted up in the log |

Measured again on 2026-12-16 with Pipeline 1.1.0, with the same results: the official command applied only `TaggedVersion` in 2.3 s and failed with the same CS1061 for the new field; uloop applied both methods in 2.6 s and the new field in 0.4 s.

## Results: a modal dialog in Edit Mode

A dialog was opened with `EditorUtility.DisplayDialog("Probe dialog", ..., "OK", "Cancel")` through `EditorApplication.delayCall`, then each command was run while it stayed open.

| Command | Result | Time |
|---|---|---|
| `unity status` | Reported the Editor as `unreachable` (exit 12); no mention of the dialog | 5.3 s |
| `unity command console status` (does not need the main thread) | Answered | 1.1 s |
| `unity command scene list_open` (needs the main thread) | Waited for its 60-second timeout, then exit 18: a modal dialog is open, no command can answer, close it in the Editor. The dialog's title and buttons were not shown | 61.1 s |
| `unity command editor dialog` | `No command named 'editor dialog' is available.` | 0.7 s |
| `uloop status` | `BlockedByDialog`, with the title, the message, and the buttons | 1.3 s |
| `uloop get-dialogs` | The title, the message, and the buttons | 0.2 s |
| `uloop get-hierarchy` | `BLOCKED_BY_DIALOG`: "was not run" | 1.2 s |
| `uloop press-dialog-button --label Cancel` | Pressed Cancel; the dialog closed | 0.6 s |
| `uloop status` (after the press) | `Ready` | 0.1 s |

Measured again on 2026-12-16 with Pipeline 1.1.0, with the same results: `unity status` reported `unreachable` after 4.9 s, `console status` answered in 1.0 s, and `scene list_open` timed out after 60.8 s saying a modal dialog is open, with an empty dialog title. `uloop get-hierarchy` stopped with `BLOCKED_BY_DIALOG` in 1.3 s, and `uloop press-dialog-button` closed the dialog in 0.8 s. This time the dialog was opened from `EditorApplication.update`: one scheduled with `delayCall` did not open while Unity was in the background. The 1.1.0 changelog says a command that times out while a dialog is open names the dialog (UUM-162523); the part of the package that tracks dialogs is compiled only on Unity 6000.7 or later (`EditorDialogStateMirror.cs` is wrapped in `#if UNITY_6000_7_OR_NEWER`), which fits the empty title on 6000.5.

## Results: compiling

Official: `unity recompile`, which waits for the compile to finish. uloop: `uloop compile`. Before each run, the value of a constant in a probe script was changed.

| Step | Official `unity recompile` | uloop `compile` |
|---|---|---|
| A change that compiles, three times | 6.4 s, 5.1 s, and 3.0 s; the next command then took 0.8 s, 1.4 s, and 3.1 s | 6.2 s, 6.5 s, and 5.2 s, of which the domain reload took about 3 s; the next command then took 0.2 to 0.8 s |
| A change with a compile error | exit 6 in 3.2 s; `errors` with the file, line, column, code, and message of each error | exit 1 in 1.7 s; `Errors` with the message (including line and column), file, and line of each error |
| The same command again, with the error still there and nothing changed | exit 6: "Scripts still have compile errors; nothing was recompiled. Read them with the console get command." The errors were not listed | The same errors as the first run |
| Another command sent 1 second after a compile started | `unity command scene list_open` answered in 1.9 s, before the compile finished | `uloop get-hierarchy` waited for the compile and answered in 12.6 s |

`unity command script recompile` is the asynchronous form: it starts a compile and returns, and `script recompile_status` is polled for the result.

Measured again on 2026-12-16 with Pipeline 1.1.0, with the same results. Three compiles took 7.4 s, 5.6 s, and 5.1 s (official) and 5.7 s, 5.7 s, and 6.3 s, with a 2.6 to 3.0 s domain reload (uloop); the next command took 1.2 to 1.8 s and 0.2 to 0.5 s. The error run took 2.1 s and 1.4 s. Run again with the error left in place, the official command listed no errors (0.8 s) and uloop returned the same error (1.5 s). A command sent 1 second into a compile answered in 0.9 s (official) and waited 5.5 s for the compile (uloop).

## Results: running tests

The probe tests are at the end of this document: EditMode `Passes`, `Fails` (expects 3, gets 2), and `TakesFiveSeconds`; PlayMode `PassesAfterFrames` and `FailsAfterFrame`.

| Step | Official `unity command test run` | uloop `run-tests` |
|---|---|---|
| EditMode, with one failing test | `--mode editor`: exit 6 in 15.0 s; a table of every test, with stack traces | exit 1 in 14.5 s; `FailedTests` with the message, file, and line |
| Change `Fails` to expect 2, save, and run again without compiling | Ran the old code: still failed with "Expected: 3 But was: 2", exit 6 in 12.0 s, with no warning | Compiled first (`CompileNote` in the result), then passed: exit 0 in 20.3 s |
| PlayMode, waiting for the results | `--mode playmode` without `--async-tests`: exit 2 in 1.2 s, "PlayMode tests cannot run synchronously over HTTP ... Re-run asynchronously (--async-tests) and poll the test status command" | `--test-mode PlayMode`: the results in one command, 9.6 s |
| PlayMode, asynchronously | `--async-tests`, then `test status` polled five times, about 15 s in total | — |
| PlayMode, with unsaved changes in the open scene | Pipeline 1.1.0: refused at once with exit 2, "Cannot run tests: there are unsaved changes (Assets/Scenes/SampleScene.unity). The Test Framework would stop on a save prompt. Run 'test run --save' to save the changes — no tests were run." With 1.0.1, Unity showed "Scene(s) Have Been Modified" (Save / Don't Save / Cancel) and the run stopped there; `test status` kept reporting running, also for more than 8 s after Cancel was pressed, and `test cancel` cancelled it | `--unsaved-changes fail`: stopped in 0.4 s with the name of the unsaved scene. `--unsaved-changes discard`: discarded the changes and ran in 8.7 s, with no prompt. The default, `save`, was not measured |
| Rerun only the tests that failed | Not available in `test run`. The top-level `unity test --rerun-failed` refused because the project was already open in the Editor (exit 6 in 1.3 s) | `--rerun-failed`: ran only the one test that failed in the previous EditMode run, in 8.7 s |

Measured again on 2026-12-16 with Pipeline 1.1.0 (the unsaved-changes row above shows the change): EditMode took 15 s and 14 s; the stale-code row again ran the old code on the official side (12 s) and compiled first with uloop (20 s); synchronous PlayMode was still refused (0.9 s); asynchronous PlayMode took four polls and 12 s, and uloop took 9 s. The rerun-failed row was not measured again.

Unity imports an edited script when it comes to the front with Auto Refresh on, or when a command compiles. `test run` does neither, so with Unity in the background it ran the code from the last compile. `unity recompile` compiled edits with Unity in the background in the compiling results above.

## Results: output size

Sizes are the bytes each command printed (stdout and stderr), counted with `wc -c`; they were not converted to tokens. Measured on 2026-12-16 with Pipeline 1.1.0 and uloop package 3.39.14.

| What was read | Official | uloop |
|---|---|---|
| The newest 20 logs, from `Debug.Log` in game code during Play Mode | `console get --tail 20 --result-only`: 9,796 bytes. Each entry came with its stack trace; no parameter leaves it out | `get-logs --max-count 20`: 1,524 bytes; 6,383 with `--include-stack-trace` |
| The newest 20 logs, from `Debug.Log` in code run by `execute-dynamic-code`, which has deep stack traces | `console get --tail 20`: 204,907 bytes (206,348 with `--result-only`) | `get-logs --max-count 20`: 1,245 bytes |
| The scene hierarchy, 8 GameObjects | `scene get_hierarchy --result-only`: 2,430 bytes | `get-hierarchy`: 1,269 bytes, with the hierarchy in the result |
| A Game view screenshot | `capture game_view --result-only`: 42,275 bytes, the PNG inline as base64 (with `--output-path`, only the path) | `screenshot`: 394 bytes; the PNG is saved to a file and the result has its path |
| A C# snippet with a typo, `UnityEngine.GameObject.Fnd("Main Camera")` | `script eval`: 147 bytes | `execute-dynamic-code`: 499 bytes |
| A mistyped command, `scene get_hierarchyy` / `get-hierarchyy` | 2,351 bytes | 474 bytes |
| A mistyped option, `console get --tial 5` / `get-logs --max-cont 5` | 725 bytes | 411 bytes |

The stack depth in the second row comes from the uloop code runner that logged, so the official figure there grew from 50,674 bytes on 2026-12-05 (package 3.37.0). On 2026-12-05 the mistyped command printed 90 bytes with one suggestion (official) and 624 bytes with five suggestions and `NextActions` (uloop); with Pipeline 1.1.0 an unknown command name answers with the commands it may mean, each with its effect and description (UUM-163269); for `editor dialog` that was every command in the `editor` group.

## Results: batch mode

Measured on 2026-12-16 on macOS with Pipeline 1.1.0 and uloop package 3.39.14, in three Editor sessions on the same project, one after another:

- A: started with `unity open --batchmode --until-ready`. Its command line had `-batchmode` and no `-ignorecompilererrors` or `-nographics`.
- B: started with `uloop launch --batch`. Its command line had `-batchmode -ignorecompilererrors`.
- C: the official commands sent to the Editor of session B. `unity status` listed it as `ready`, so the commands could be compared on one Editor. The uloop commands also answered in session A.

Batch Editors opened no scene, so SampleScene was opened first. The screen started at 640x480 in both kinds of session, and Play Mode ran with no frame-rate cap (about 5,000 frames per second), so the hold durations below are wall-clock seconds and the frame counts mean little.

| Operation | Official (sessions A and C) | uloop (session B) |
|---|---|---|
| Start, scripts compile, `Library` already imported | 15 s | 12 s |
| Start, a script with a compile error | The Editor exited before it was ready: exit 6 in 8 s, and `Editor.log` said "Aborting batchmode due to failure: Scripts have compiler errors." The errors were only in the project's `Logs/Editor.log`. With `--args "-ignorecompilererrors"` it started in 25 s; `unity recompile` then answered "Scripts still have compile errors; nothing was recompiled. Read them with the console get command.", and `console get --level error` showed the error | Started in 14 s; `compile` returned the error with its file and line in 2 s |
| Click | Reaches the game (A and C) | Reaches the game |
| Drag | `down`, four `move` steps, `up`: `BeginDrag`, four `Drag` events, `EndDrag`; the box moved to the target (C) | One command: `BeginDrag` and `EndDrag` arrived |
| Long-press for 1.5 seconds | Held for 2.234 seconds (`down`, 1.5 s wait, `up`) (C) | Held for 1.502 seconds |
| Space, press | (a), (b), and (c) all see it (C); (a) and (b) also in A | (a), (b), and (c) all see it |
| W for 1 second | Held for 1.807 seconds (`down`, 1 s wait, `up`) (C) | Held for 1.002 seconds |
| Capture the Game view in Play Mode | `capture game_view --source camera`: 1280x720, the Main Camera with the overlay UI (C; also 1280x720 in A). `capture game_view` (default `source=screen`): 1280x720; it created a `GameView` window in the batch Editor first, and `Screen` changed from 640x480 to 1000x882 (C) | `screenshot --capture-mode rendering`: 640x480 with the overlay UI, rendered off-screen without a window |
| EditMode tests, one failing | `test run --mode editor`: exit 6 in 6.6 s (C) | exit 1 in 8.7 s |
| PlayMode tests | Synchronous run refused (exit 2); `--async-tests` and two `test status` polls, 6 s (C) | One command, 4 s |

## Results: agent skills

- Official Unity CLI 1.3.0 (`unity skill show`): 37 skills. The `unity-cli` SKILL.md is 20,433 bytes, and `unity-pipeline`, which covers the Editor commands, is 18,361 bytes. Its references include `playmode-verification-loop.md` (18,993 bytes) and `common-workflows.md` (29,064 bytes).
- uloop (package 3.37.0): 21 skills, mostly one per command, each SKILL.md 8,000 bytes or less: `get-logs` 1,496 bytes, `compile` 7,991, `run-tests` 7,501, `screenshot` 7,665, and `simulate-keyboard` 7,505. A loop that compiles, runs tests, reads logs, and takes a screenshot loads four skills, 24,653 bytes in total.
- Released Codex builds truncate a SKILL.md body over 8,000 bytes when they inject it into the prompt, which is why this repository caps its skills at that size. Whether the two official skills are truncated was not checked.

## No difference found

- Compile time (see the compiling results above).
- Starting Play Mode: `editor.playmode start` returned in 1.2 s, and `isPlaying` was true right after (2026-12-05).
- EditMode test run time: 15.0 s and 14.5 s (15 s and 14 s on 2026-12-16).
- A mistyped command name: both suggested the right command (2026-12-05).

## Other observations

- Updating the Pipeline package from 0.8.0-exp.1 to 1.0.1 broke compilation of existing scripts, because 1.0 renamed `[CodeReload]` to `[MethodReload]` (namespace `Unity.Pipeline.MethodReload`), and the Editor stopped at the "Enter Safe Mode?" prompt. `unity status --until-ready --timeout 400` kept reporting `starting` and did not touch the dialog. `unity pipeline editors` showed `serverReachable=false` with an empty `safeMode` column.
- `unity command editor dialog` returned `No command named 'editor dialog' is available.` on Unity 6000.5.8f1. The official CLI release notes (1.0.0-beta.16, 2026-11-03) say "In Unity Editor versions that support it" and "needs an Editor that serves its own endpoint". The CLI 1.3.0 release notes say "Only Unity 7.0 Editors answer these commands."
- `unity open` in the official CLI 1.3.0 has `--until-ready`, which waits until the Editor can take commands.
- Pipeline 1.1.0 has no command that records video, read from the package source on 2026-12-17. Its only recording commands are for the Profiler (`diagnostics profiler_record`, `profiler_record_stop`, and `profiler_record_status`), and its source has no reference to mp4, webm, `MediaEncoder`, or the Recorder package.
- The official `test run` (`filter` is a partial match; `filter-type` is TestName, Assembly, or Category), `console get` (`tail` / `level` / `since`), `scene get_hierarchy` (a whole scene), and `editor.playmode start` / `pause` / `stop` (no single-frame step) match the existing table rows in the Pipeline 1.0 command reference. In Pipeline 1.1.0, `scene get_hierarchy` also takes `root` (a GameObject or a prefab asset), `depth`, and `include-components`.
- Command round trip, median of five runs after one warm-up run, with the Editor idle in Edit Mode and in the background: `unity command console get --tail 10` took 0.71 s and `uloop get-logs --max-count 10` took 0.10 s; `unity command scene get_hierarchy` took 0.84 s and `uloop get-hierarchy` took 0.10 s. Measured again on 2026-12-05, the official commands took 1.05 s and 1.08 s, and uloop took 0.10 s for both (0.17 s for `get-logs` in another set of five runs). The same two official commands sent through `unity shell --protocol ndjson`, where one process stays connected to the Editor, took 0.06 s and 0.16 s; the first answer came 0.31 s after the shell started. `unity --version` took 0.03 s, so starting the process accounts for little of the one-shot time.
- While the EditMode probe run was in `TakesFiveSeconds`, `unity command scene list_open` sent 2 s and 4 s after the run started waited for the run, then returned the test's temporary scene (empty name and path, 2 root objects) both times. `uloop get-hierarchy`, sent the same way, waited for the run and returned SampleScene (8 GameObjects). The two commands differ, and this was seen in two attempts.
- After the asynchronous PlayMode run, the last `unity command test status --result-only` returned "Unknown error" (exit 6), while `test status` without `--result-only` returned the results; `test results`, which the official documentation mentions, returned "No command named 'test results'". Each was seen once.

## Not tested

- A built Player (the official CLI can also send input to a Player with `--runtime`)
- IL2CPP, Windows, and Linux
- Input to UI Toolkit runtime panels
- Projects on the legacy Input Manager
- Games that receive input through the `PlayerInput` component's Send Messages or Unity Events behaviors
- The dialog commands on Unity 7.0 or later, the only Editors that answer the official `editor dialog` commands.
- Running tests with Unity in front, where Auto Refresh imports edited scripts before the official `test run` starts
- `run-tests --unsaved-changes save`, the default
- The official CLI's `unity build`. The README row for it quotes the official CLI 1.3.0 help and release notes
- Recording video with uloop in batch mode
- Hot reload and dialogs in batch mode
- Overlay UI in the official camera capture on the Built-in Render Pipeline (its help says the overlay needs URP or HDRP)
- Whether the Game window that the official `capture game_view` opens in batch mode shows on screen

## How to measure again

1. In a Unity 6.x project with the Input System package (Active Input Handling: Input System), install both tools: `unity pipeline install --force` and the uloop package. Use a scene whose EventSystem has no input module or already has `InputSystemUIInputModule`; the probe adds `InputSystemUIInputModule` only when the EventSystem has none.
2. Add the probe script below under `Assets/` and compile.
3. Before entering Play Mode, make the Game view at least 800 pixels wide so all three elements are on screen; the measurement used 2361x826 (for example `uloop set-game-view-size --width 2361 --height 826`). Enter Play Mode. The probe logs `[PROBE] layout ...` with the screen centers (origin bottom-left) of the button, drag box, and hold box.
4. Official CLI: with Pipeline 1.1.0 or later, keep Unity in the background and run `unity command runtime simulate_pointer` / `simulate_key` with those coordinates. With 1.0.x, focus the Game view first (`unity command editor focus`, then `unity command editor invoke_menu "Window/General/Game"`).
5. uloop: Bring another application (for example Finder) to the front so that Unity is in the background, then get coordinates from `uloop screenshot --capture-mode rendering --annotate-elements --elements-only` (origin top-left), then run `uloop simulate-mouse-ui` / `uloop simulate-keyboard`.
6. Read the `[PROBE]` lines with `uloop get-logs --search-text "[PROBE]"` or `unity command console get`.
7. Code changes: in Play Mode, edit the version strings in `PlainVersion` and `TaggedVersion`, then run `unity command script.methodreload reload <absolute path of the probe file>` or `uloop hot-reload`, and read the `[PROBE] reload` lines. To check a new field, add `public int ExtraCounter;`, increment it in `TaggedVersion` and include it in the log line, then run `unity command script.methodreload reload` and `uloop hot-reload` in that order. Edit the file with Unity in the background and keep it there until both commands have run: when Unity comes to the front with Auto Refresh on, it compiles the change itself, and the result no longer shows what either tool applied.
8. Dialogs: in Edit Mode, run `uloop execute-dynamic-code --code 'int n = 0; UnityEditor.EditorApplication.CallbackFunction cb = null; cb = () => { n++; if (n < 3) { return; } UnityEditor.EditorApplication.update -= cb; UnityEditor.EditorUtility.DisplayDialog("Probe dialog", "A dialog opened by the comparison probe.", "OK", "Cancel"); }; UnityEditor.EditorApplication.update += cb; return "scheduled";'`, then run the commands in the table above while the dialog is open. A dialog scheduled with `EditorApplication.delayCall` did not open while Unity was in the background.
9. Compiling: add a script that holds a constant, such as `public static class CompileProbe { public const string Version = "c1"; }`. Change the value before each run of `unity recompile` and `uloop compile`; for the error rows, make it refer to a name that does not exist.
10. Tests: add the probe tests below. With Unity in the background, run `unity command test run --mode editor` and `uloop run-tests --filter-type class --filter-value ProbeEditModeTests`. For the stale-code row, change `Fails` to expect 2 and save, then run the official command first: `uloop run-tests` compiles the edit, and both tools run the new code after that. For the unsaved-scene row, change the open scene without saving (for example move a GameObject), then run the PlayMode tests.
11. Output sizes: pipe each command in the output-size table to `wc -c`.
12. Skills: count the bytes of each SKILL.md that `unity skill show` prints, and of `Packages/src/Editor/FirstPartyTools/<Tool>/Skill/SKILL.md` and `Packages/src/Editor/CliOnlyTools~/<Tool>/Skill/SKILL.md` in this repository (skills marked `internal: true` are not installed).
13. Command round trip through `unity shell`: start `unity shell --protocol ndjson`, send one JSON object per line, such as `{"id":1,"argv":["command","console","get","--tail","10"]}`, and time each request until the line with the same `id` comes back.
14. Batch mode: close the Editor, then start it with `unity open --batchmode --until-ready <project>` (official) or `uloop launch --batch --project-path <project>` (uloop), and run the commands of the batch mode results. Batch Editors open no scene, so open the scene first (`unity command script eval` or `uloop execute-dynamic-code` with `EditorSceneManager.OpenScene`). Close each one with `unity close <project>` or `uloop launch -q --project-path <project>` before starting the other. For the compile-error rows, make the constant refer to a name that does not exist before the start, and restore it afterwards.

### Probe script

```csharp
using System.Collections;
using Unity.Pipeline.MethodReload;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Builds a uGUI test surface when Play Mode starts and logs, with a [PROBE] prefix, which
// simulated pointer and keyboard input actually reaches it.
public sealed class OfficialCliProbe : MonoBehaviour
{
    private int _clickCount;
    private float _spacePressedAt = -1f;
    private int _spacePressedFrame = -1;
    private float _wPressedAt = -1f;
    private int _wPressedFrame = -1;
    private int _wHeldFrames;
    private bool _spaceLevel;
    private bool _wLevel;
    private bool _mouseLevel;
    private bool _forwardActionLevel;
    private InputAction _jumpAction;
    private InputAction _forwardAction;
    private float _nextReloadLogAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        GameObject host = new GameObject("OfficialCliProbe");
        host.AddComponent<OfficialCliProbe>();
    }

    private IEnumerator Start()
    {
        CreateActions();
        EnsureInputModule();
        Canvas canvas = CreateCanvas();
        RectTransform button = CreateButton(canvas.transform);
        RectTransform drag = CreateBox(canvas.transform, "DragBox", new Vector2(0f, 0f), new Color(0.2f, 0.6f, 1f));
        drag.gameObject.AddComponent<OfficialCliDragProbe>();
        RectTransform hold = CreateBox(canvas.transform, "HoldBox", new Vector2(300f, 0f), new Color(1f, 0.6f, 0.2f));
        hold.gameObject.AddComponent<OfficialCliHoldProbe>();

        // Layout settles after the first frame, so read screen positions only then.
        yield return null;
        Debug.Log($"[PROBE] layout screen={Screen.width}x{Screen.height} button={ScreenCenter(button)} drag={ScreenCenter(drag)} hold={ScreenCenter(hold)}");
    }

    private void Update()
    {
        LogReloadVersions();
        // Action-level polling is the other common way games read input, next to the callbacks.
        if (_jumpAction.WasPressedThisFrame())
        {
            Debug.Log($"[PROBE] action jump WasPressedThisFrame frame={Time.frameCount}");
        }

        if (_forwardAction.WasPressedThisFrame())
        {
            Debug.Log($"[PROBE] action forward WasPressedThisFrame frame={Time.frameCount}");
        }

        LogLevel("action forward IsPressed", _forwardAction.IsPressed(), ref _forwardActionLevel);

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        LogSpace(keyboard.spaceKey);
        LogW(keyboard.wKey);
        // Edge checks such as wasPressedThisFrame miss a press that was processed outside the player
        // loop, so also log level changes the game would see by polling isPressed.
        LogLevel("space", keyboard.spaceKey.isPressed, ref _spaceLevel);
        LogLevel("w", keyboard.wKey.isPressed, ref _wLevel);
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            LogLevel($"mouseLeft pos={mouse.position.ReadValue()}", mouse.leftButton.isPressed, ref _mouseLevel);
        }
    }

    // Logs once a second which body of each method runs, so a reload shows up as a new version.
    private void LogReloadVersions()
    {
        if (Time.realtimeSinceStartup < _nextReloadLogAt)
        {
            return;
        }

        _nextReloadLogAt = Time.realtimeSinceStartup + 1f;
        Debug.Log($"[PROBE] reload plain={PlainVersion()}");
        TaggedVersion();
    }

    private string PlainVersion()
    {
        return "v1";
    }

    [MethodReload]
    public void TaggedVersion()
    {
        Debug.Log("[PROBE] reload tagged=v1");
    }

    private void CreateActions()
    {
        _jumpAction = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
        _forwardAction = new InputAction("Forward", InputActionType.Button, "<Keyboard>/w");
        SubscribeCallbacks(_jumpAction, "jump");
        SubscribeCallbacks(_forwardAction, "forward");
        _jumpAction.Enable();
        _forwardAction.Enable();
    }

    private static void SubscribeCallbacks(InputAction action, string name)
    {
        action.started += _ => LogCallback(name, "started");
        action.performed += _ => LogCallback(name, "performed");
        action.canceled += _ => LogCallback(name, "canceled");
    }

    private static void LogCallback(string name, string phase)
    {
        Debug.Log($"[PROBE] callback {name} {phase} frame={Time.frameCount} t={Time.realtimeSinceStartup:F3}");
    }

    private void OnDestroy()
    {
        _jumpAction?.Dispose();
        _forwardAction?.Dispose();
    }

    private static void LogLevel(string name, bool value, ref bool last)
    {
        if (value == last)
        {
            return;
        }

        last = value;
        Debug.Log($"[PROBE] level {name} -> {value} frame={Time.frameCount} t={Time.realtimeSinceStartup:F3}");
    }

    private void LogSpace(KeyControl key)
    {
        if (key.wasPressedThisFrame)
        {
            _spacePressedAt = Time.realtimeSinceStartup;
            _spacePressedFrame = Time.frameCount;
            Debug.Log($"[PROBE] space pressed frame={Time.frameCount} isPressed={key.isPressed} releasedSameFrame={key.wasReleasedThisFrame}");
        }

        if (key.wasReleasedThisFrame && _spacePressedFrame >= 0)
        {
            Debug.Log($"[PROBE] space released frame={Time.frameCount} heldFrames={Time.frameCount - _spacePressedFrame} heldSeconds={Time.realtimeSinceStartup - _spacePressedAt:F3}");
            _spacePressedFrame = -1;
        }
    }

    private void LogW(KeyControl key)
    {
        if (key.wasPressedThisFrame)
        {
            _wPressedAt = Time.realtimeSinceStartup;
            _wPressedFrame = Time.frameCount;
            _wHeldFrames = 0;
            Debug.Log($"[PROBE] w pressed frame={Time.frameCount}");
        }

        if (key.isPressed)
        {
            _wHeldFrames++;
        }

        if (key.wasReleasedThisFrame && _wPressedFrame >= 0)
        {
            Debug.Log($"[PROBE] w released heldFramesWithIsPressed={_wHeldFrames} heldSeconds={Time.realtimeSinceStartup - _wPressedAt:F3}");
            _wPressedFrame = -1;
        }
    }

    private static void EnsureInputModule()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            GameObject eventSystemObject = new GameObject("EventSystem");
            eventSystem = eventSystemObject.AddComponent<EventSystem>();
        }

        // The sample scene's EventSystem has no input module, and uGUI receives nothing without one.
        if (eventSystem.GetComponent<BaseInputModule>() == null)
        {
            eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
        }
    }

    private static Canvas CreateCanvas()
    {
        GameObject canvasObject = new GameObject("ProbeCanvas");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Draw above the scene's own canvas so raycasts reach the probe elements first.
        canvas.sortingOrder = 100;
        canvasObject.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    private RectTransform CreateButton(Transform parent)
    {
        RectTransform rect = CreateBox(parent, "ClickButton", new Vector2(-300f, 0f), new Color(0.3f, 0.9f, 0.4f));
        Button button = rect.gameObject.AddComponent<Button>();
        button.onClick.AddListener(OnButtonClicked);
        return rect;
    }

    private void OnButtonClicked()
    {
        _clickCount++;
        Debug.Log($"[PROBE] button clicked count={_clickCount}");
    }

    private static RectTransform CreateBox(Transform parent, string name, Vector2 anchoredPosition, Color color)
    {
        GameObject box = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = box.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(150f, 150f);
        rect.anchoredPosition = anchoredPosition;
        box.GetComponent<Image>().color = color;
        return rect;
    }

    private static string ScreenCenter(RectTransform rect)
    {
        Vector2 point = RectTransformUtility.WorldToScreenPoint(null, rect.position);
        return $"({point.x:F0},{point.y:F0})";
    }
}

// Logs the drag callbacks a box receives and moves the box with the pointer.
public sealed class OfficialCliDragProbe : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    private int _dragEvents;

    public void OnPointerDown(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] drag-box down at={eventData.position}");
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] drag-box up at={eventData.position} dragging={eventData.dragging}");
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        _dragEvents = 0;
        Debug.Log($"[PROBE] drag begin at={eventData.position}");
    }

    public void OnDrag(PointerEventData eventData)
    {
        _dragEvents++;
        transform.position += (Vector3)eventData.delta;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] drag end at={eventData.position} dragEvents={_dragEvents} boxNow={RectTransformUtility.WorldToScreenPoint(null, transform.position)}");
    }
}

// Logs how long a box was held between pointer down and up.
public sealed class OfficialCliHoldProbe : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    private float _downAt;
    private int _downFrame;

    public void OnPointerDown(PointerEventData eventData)
    {
        _downAt = Time.realtimeSinceStartup;
        _downFrame = Time.frameCount;
        Debug.Log($"[PROBE] hold down frame={Time.frameCount}");
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] hold up heldFrames={Time.frameCount - _downFrame} heldSeconds={Time.realtimeSinceStartup - _downAt:F3}");
    }
}
```

### Probe tests

`Assets/OfficialCliProbe/Tests/EditMode/ProbeEditModeTests.asmdef`:

```json
{
    "name": "ProbeEditModeTests",
    "references": ["UnityEngine.TestRunner", "UnityEditor.TestRunner"],
    "includePlatforms": ["Editor"],
    "overrideReferences": true,
    "precompiledReferences": ["nunit.framework.dll"],
    "defineConstraints": ["UNITY_INCLUDE_TESTS"],
    "autoReferenced": false
}
```

`Assets/OfficialCliProbe/Tests/EditMode/ProbeEditModeTests.cs`:

```csharp
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.TestTools;

// EditMode tests for comparing how each tool runs tests and reports results.
public sealed class ProbeEditModeTests
{
    /// <summary>Always passes.</summary>
    [Test]
    public void Passes()
    {
        Assert.That(1 + 1, Is.EqualTo(2));
    }

    /// <summary>Always fails, so the report shows a failure.</summary>
    [Test]
    public void Fails()
    {
        Assert.That(1 + 1, Is.EqualTo(3));
    }

    /// <summary>Yields Editor frames for about five seconds, so another command can be sent while it runs.</summary>
    [UnityTest]
    public IEnumerator TakesFiveSeconds()
    {
        double end = EditorApplication.timeSinceStartup + 5.0;
        while (EditorApplication.timeSinceStartup < end)
        {
            yield return null;
        }

        Assert.Pass();
    }
}
```

`Assets/OfficialCliProbe/Tests/PlayMode/ProbePlayModeTests.asmdef`:

```json
{
    "name": "ProbePlayModeTests",
    "references": ["UnityEngine.TestRunner"],
    "overrideReferences": true,
    "precompiledReferences": ["nunit.framework.dll"],
    "defineConstraints": ["UNITY_INCLUDE_TESTS"],
    "autoReferenced": false
}
```

`Assets/OfficialCliProbe/Tests/PlayMode/ProbePlayModeTests.cs`:

```csharp
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;

// PlayMode tests for comparing how each tool runs tests and reports results.
public sealed class ProbePlayModeTests
{
    /// <summary>Passes after a few frames.</summary>
    [UnityTest]
    public IEnumerator PassesAfterFrames()
    {
        yield return null;
        yield return null;
        Assert.Pass();
    }

    /// <summary>Fails after a frame, so the report shows a failure.</summary>
    [UnityTest]
    public IEnumerator FailsAfterFrame()
    {
        yield return null;
        Assert.That(1 + 1, Is.EqualTo(3));
    }
}
```
