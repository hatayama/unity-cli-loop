---
name: uloop-profile
toolName: profile
description: "Measure why a game in Play Mode stutters, drops frames, runs slowly or allocates too much garbage: names the methods behind the slow frames, the most time and the most garbage per frame, and with --lines the source lines of one method. Use before optimizing, and after a fix with --compare to see what got faster, instead of writing Profiler code."
---

# Task

Find the code that makes frames slow or allocates, fix it, and show with numbers that it helped, all without leaving Play Mode.

## Workflow

1. The game must be in Play Mode (`uloop control-play-mode --action Play`), in the situation that is slow.
2. Measure: `uloop profile --seconds 5`. When an action makes it slow, let the command run it: `uloop profile --seconds 2 --trigger "simulate-mouse-input --action Click --x 400 --y 300"` (a uloop command without the leading `uloop`). Prefer `simulate-mouse-input` and `simulate-keyboard`: the game handles them in a frame, while `simulate-mouse-ui` and `execute-dynamic-code` run its code between two frames, where it is not measured.
3. Read `SlowFrames` first: what made the frames over the limit slow, most time first. No slow frames but a low frame rate: read `MostTimePerFrame`. Hitches at irregular times that no script explains: read `MostGarbagePerFrame`, the garbage collector may cause them.
4. When a method of the project is the cause, `Message` ends with the command for its lines: `uloop profile --seconds 5 --lines Spiker.Update`. `Lines` shows which ones take the time.
5. Fix the method, then `uloop hot-reload`. Play Mode and its state go on.
6. Measure the same situation again with `--compare`: `uloop profile --seconds 5 --compare`. A cause with `Frames: 0` was slow before and is not any more.
7. Repeat from step 3 until no slow frame is left that matters.

Do not claim an improvement without step 6. Use the same `--seconds`, `--trigger` and `--slow-frame-ms` both times.

## Reading the answer

```json
{
  "Message": "Recorded 5.0 s of Play Mode, 524 frames. 10 frames took longer than 16.7 ms. To see which of its lines take the time: uloop profile --lines Spiker.Update",
  "MedianMs": 0.25, "P95Ms": 0.77, "WorstMs": 204.9, "GarbageBytesPerFrame": 35120,
  "SlowFrames": [
    {"Cause": "Spiker.Update()", "Frames": 8, "MedianMs": 180.5, "WorstMs": 204.9},
    {"Cause": "EnemySpawner.Update() > Instantiate", "Frames": 2, "MedianMs": 18.7, "WorstMs": 21.2}
  ],
  "MostTimePerFrame": [{"Name": "Spiker.Update()", "Ms": 2.89}],
  "MostGarbagePerFrame": [{"Name": "Spiker.Update()", "Bytes": 35091}]
}
```

- A frame's time is the work of the game on the main thread. The Editor, the overlays that show simulated input, and waiting for the frame rate limit or the display are not in it; neither is the time the GPU needs.
- `Cause` follows the call that takes at least 40 percent of the frame, `caller > callee`. `Several, most time in X` means that no single call does. The Profiler sees a script's message methods (`Update`, coroutines) and engine calls, not the plain C# methods they call; `--lines` does.
- A game that runs faster than 120 frames per second is held to that rate while it is measured. That makes a frame look up to 0.1 ms longer.
- The first simulated input of a Play session builds the overlay of uloop. That can show once as a slow frame in `UIEvents.WillRenderCanvases`; measure again to see it gone.
- `MostTimePerFrame` is the average time per frame an item takes itself, without what it calls. `GarbageBytesPerFrame` is the average of all garbage together, also what the list leaves out.
- Read `Message` to the end. It says when the numbers cover only part of the time, when Code Optimization is Debug or Deep Profile is on (C# is then slower than in a build), and when a pause, a pause point, the end of Play Mode or a compile cut in.
- The Editor is slower than a player on the target device. Compare measurements with each other, not with a device.

## Garbage with file and line

`uloop profile --seconds 5 --allocations` adds `At` (`Assets/Spiker.cs:20`) to `MostGarbagePerFrame`. It slows the game down, so take the times from a run without it. A method that a hot reload changed, or that has a pause point in it, has only the file until the next compile. An entry without `At` allocates outside the project's code.

## Around several commands

`uloop profile --action start`, then your own commands, then `uloop profile --action stop`. Options go with `start`. A measurement nobody stops ends after 60 seconds, or earlier when a longer one would take too much memory; `stop` still returns it once.

## Comparing

`--compare` compares with the last measurement of this project without `--lines`; every such measurement replaces it, also one without `--compare`, but not one that a failed `--trigger` or an interrupt cut short. It is kept across a compile and an Editor restart. `Message` says when there is nothing to compare with or the conditions differ.

## Tool Reference

```bash
uloop profile [--seconds <1-60>] [--trigger "<uloop command>"] [--slow-frame-ms <ms>] [--compare] [--allocations]
uloop profile [--seconds <1-60>] --lines <Type.Method> [--trigger "<uloop command>"]
uloop profile --action start [--slow-frame-ms <ms>] [--compare] [--allocations] | [--lines <Type.Method>]
uloop profile --action stop
```

### Parameters

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `--seconds` | integer | `5` | Seconds to measure, counted from the return of `--trigger` when there is one. 1 to 60. Not with `--action`. |
| `--trigger` | string | none | A uloop command to run right after the measurement starts. Not with `--action`. |
| `--slow-frame-ms` | number | `16.7` | Frames that take longer than this many milliseconds are slow; 16.7 is 60 frames per second, 33.3 is 30. Default 16.7. |
| `--compare` | flag | off | Show the previous measurement of this project beside this one, also after a compile or an Editor restart. |
| `--allocations` | flag | off | Add the file and line of each entry in `MostGarbagePerFrame`. Slows the game down while it measures. |
| `--lines` | string | none | Measure the source lines of one method, given as `Type.Method`, instead of the frames. Not with `--slow-frame-ms`, `--compare` or `--allocations`. |
| `--action` | enum | none | `start` - measure until `stop`, `stop` - end the measurement and return it. Without it the command measures, waits and answers by itself. |

## Output

Exit code 0 and one JSON as above. `Before` holds the previous numbers with `--compare`, `Lines` the measured lines with `--lines`, `Trigger` what the trigger returned. A measurement without a single frame, a refused start (not in Play Mode, paused, one already running) and a failed trigger exit with 1 and say why.
