# Capturing right after an action

`--trigger` runs a uloop command first, in the same process, and captures as soon as it returns. `--delay-seconds` waits that long after it (or before the capture when there is no trigger). Without the start-up time of a second uloop command, the capture lands a few milliseconds after the action instead of a few hundred.

```bash
# The frame right after Space is pressed
uloop screenshot --capture-mode rendering --trigger "simulate-keyboard --action Press --key Space"

# Half a second into an animation started from C#
uloop screenshot --capture-mode rendering --delay-seconds 0.5 \
  --trigger "execute-dynamic-code --code 'GameObject.Find(\"<Object>\").GetComponent<Animator>().Play(\"<State>\"); return null;'"

# The frame where a line runs (Play Mode stays paused there)
uloop screenshot --capture-mode rendering \
  --trigger "enable-pause-point --file Assets/Scripts/<Script>.cs --line <n> --await"
```

- The trigger is a uloop command without the leading `uloop`, quoted as one value. `screenshot` itself is refused.
- A trigger that fails, or that answers `Success: false`, takes no screenshot: the error is `SCREENSHOT_TRIGGER_FAILED`, with the trigger's answer in `Details.Trigger.Result`.
- On success the response gets `Trigger`: `Command`, `DelaySeconds`, and `Result` (the trigger's own answer).
- To check which moment the image shows, compare `CapturedAtGameTime` / `CapturedAtFrame` with the game time the trigger saw (for example an `execute-dynamic-code` trigger that returns `Time.time`). `RequestedAtGameTime` is the game time the Editor started the capture: the gap to `CapturedAtGameTime` is the capture itself, and the gap from the trigger's time minus the delay is the request reaching the Editor.
- The first capture after something loads for the first time (an Editor start, a first spawn of a prefab) can land later, because the loading holds the frame. When comparing captures, take one throwaway capture first.
- The delay counts wall-clock seconds in the CLI, not frames. For the exact frame of an event, use a pause point trigger as above, or `record-video --trigger` to see every frame around it.
- A capture taken while Play Mode is paused can show UGUI from the frame before the pause; the response's `Warning` says so.
- Name the files with `--output-file-name` to compare runs, for example `before` and `after`, or one name per resolution after `uloop set-game-view-size`.
