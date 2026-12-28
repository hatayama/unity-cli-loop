---
name: uloop-compile
toolName: compile
description: "Compile the Unity project and report errors/warnings. Use after C# edits; to try edits in the running Editor without a domain reload, use hot-reload."
---

# uloop compile

Execute Unity project compilation.

## When to use

- After C# edits, to check for compile errors and make the change live in the Editor (Play
  Mode, tests, a tool call): to land edits you finished trying with hot reload, or to apply
  structural changes hot reload cannot.
- To try an edit in the running Editor, especially during Play Mode, run `uloop hot-reload`
  instead: a compile drops every hot-reload patch and discards the Play session.

## Usage

```bash
uloop compile [--force-recompile] [--no-wait-for-domain-reload] [--stop-on-external-scene-changes] [--timeout-seconds <seconds>]
```

## Parameters

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `--force-recompile` | flag | - | Full recompile plus domain reload. Almost never needed: a plain compile already detects externally edited files, and a full recompile can freeze large projects for a long time. |
| `--no-wait-for-domain-reload` | flag | - | Return before Domain Reload completion |
| `--stop-on-external-scene-changes` | flag | - | Stop before compilation if open Scene files changed externally instead of auto-reloading them |
| `--timeout-seconds` | integer | 600 | Maximum seconds the CLI waits for the compile to finish before returning COMPILE_WAIT_TIMEOUT (default 600). Values above 1200 exceed the Unity-side result retention window (20 minutes) and weaken post-timeout recovery. |

## When to use --force-recompile

`--force-recompile` is almost never needed. Detecting changed files is Unity's job: even when
files were edited outside the Editor, a plain `uloop compile` refreshes assets and runs every
recompilation the changes require. "The files were changed externally, so recompile everything
just in case" is not a valid reason.

Why to avoid it:

- On large projects a full recompile plus domain reload can freeze Unity for a long time.
- It puts the Editor into the unstable just-after-reload state for no benefit.

The one legitimate use case: you need the warnings of every assembly. A plain compile reports
only the assemblies that failed or whose output changed, so `WarningCount: 0` does not mean the
project has no warnings; a forced one reports them all, in the same response fields.
Otherwise always run plain `uloop compile`.

## Edited packages

Compile loads packages edited in `Packages/` first and names them in `Message`; packages Unity cannot load fail it with `COMPILE_PACKAGES_NOT_LOADED`. Play Mode and `--no-wait-for-domain-reload`: [references/edited-packages.md](references/edited-packages.md).

## Output

Returns JSON:

- `Success`: boolean
- `ErrorCount`, `WarningCount`: number, or null when the result is unknown
- `Warning` (string, optional): set when the compile was requested during Play Mode (the Play session is discarded), while pause points were armed in either Play Mode or Edit Mode (the domain reload drops every pause point patch; those enabled with `--persist` are counted separately and re-armed from their saved enable request after the reload), or while hot-reload changes were active (a successful compile drops every patch; the edited sources are compiled in). After a `COMPILE_WAIT_TIMEOUT`, a re-run that returns the timed-out compile's result also sets it, to say that result does not include script changes saved after that compile started.
- `Message`: string. Unity is not asked to compile and the domain is not reloaded only when all of these hold: no script, Assembly Definition, or define changed since the last compile, that compile succeeded, the Editor is not in Play Mode, no pause point is armed, no hot-reload change is active, and `--force-recompile` is not set. Then `Success` is true and `Message` says the reload was skipped; otherwise compile compiles and reloads as usual.
- `ErrorCode`: string or null. `COMPILE_ALREADY_IN_PROGRESS` / `COMPILE_EDITOR_UPDATING` when Unity was still compiling or updating after the CLI waited for it and sent the compile again (it does so twice before giving up; run `uloop compile` again), `COMPILE_RESULT_UNKNOWN` when a domain reload lost the result or Unity stopped compiling before it finished (follow `NextActions`), `COMPILE_NOT_STARTED` when Unity accepted the request but had not started compiling after 60 seconds (see Troubleshooting), `COMPILE_BLOCKED_BY_PLAY_MODE` in Play Mode when Script Changes While Playing is Recompile After Finished Playing: run `uloop control-play-mode --action Stop`, and a compile Unity held until then runs.
- `Details`: object or null. Set with `COMPILE_NOT_STARTED`: the Editor state behind the stall (`CanReloadAssemblies`, `EditorWindowActive`, `HotControl`, Editor flags) plus `CliFocusAttempted`, `CliFocusSucceeded`, and `HeldMouseButtons` (the mouse buttons the OS reports held; Windows only, `null` elsewhere). Quote it when reporting the stall.
- `DomainReloadSeconds`: number or null. How long the domain reload after this compile took; null when none was measured. Reloads slow down as one Editor keeps reloading; after 10 in a row at twice the fastest, `Warning` and `NextActions` recommend `uloop launch -r`, which discards unsaved scene changes: ask the user first.
- `NextActions`: string array or null. Corrective steps derived from the errors, e.g. the assembly that declares an unresolved namespace (CS0234), or, for CS0246 in a script under an asmdef, a reminder to check that asmdef's references (the type may instead be a typo — decide from the error).

When Unity stops compiling before the finish callback (`COMPILE_RESULT_UNKNOWN`), `Message` keeps the get-logs pointer and appends `Recent Console errors:` with the last few Console errors (typically the asmdef or compiler error that aborted the compile), so fix from that list before reaching for `uloop get-logs`.

## Troubleshooting

uloop declines Unity's API Updater consent dialog during a CLI compile and says so in `Warning`. Any other API Updater dialog: ask the user to answer it, never dismiss it. Details: [references/api-updater-consent.md](references/api-updater-consent.md).

A compile that outlives your shell's output window keeps running inside Unity: the call may return with empty or truncated output while the compile is still in progress, and the next uloop command is rejected with "Unity is busy running 'compile'" until it finishes. That rejection is normal single-flight behavior, not a failure — wait and rerun the command; do not restart Unity or rerun compile to recover.

Unity can accept a compile request and then withhold it while its window is in the background, most often because it believes a mouse button is still held (a mouse-up swallowed by an input-sharing or remote-desktop tool). When Unity reports the request accepted but not started for 10 seconds, uloop brings the Unity Editor to the front once, says so on stderr, and restores the previous window when the command finishes; that is what lets the compile start. If it still has not started after 60 seconds, the result is `COMPILE_NOT_STARTED` with `Details`: click inside the Unity window and rerun the command. Both counts advance only while the Editor's main thread is responsive, so a frozen Editor takes longer to reach them and never produces this error. The same applies to the implicit compile of `uloop run-tests`, which returns this error instead of running tests: rerun `uloop run-tests`, not `uloop compile`, so the tests still run.

After `COMPILE_WAIT_TIMEOUT`, the compile keeps running inside Unity. Re-running `uloop compile` reattaches to it and returns its result without compiling again, with a `Warning` saying so. That result covers the scripts as they were when the timed-out compile started: if scripts changed since then, run `uloop compile` once more after it returns. `uloop hot-reload`'s compile fallback and `uloop run-tests` always compile the current scripts, so they need no extra compile.
