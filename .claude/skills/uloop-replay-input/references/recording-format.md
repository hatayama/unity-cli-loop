# Recording Format

Read this before writing or editing a recording JSON by hand. A recording made from **Window > Unity CLI Loop > Recordings** has the same format.

## Shape

```json
{
  "metadata": { "totalFrames": 12 },
  "frames": [
    { "frame": 0, "events": [{ "type": "mouse_position", "data": "78,382" }] },
    { "frame": 2, "events": [{ "type": "mouse_click", "data": "Left" }] },
    { "frame": 5, "events": [{ "type": "mouse_release", "data": "Left" }] }
  ]
}
```

- `frame` counts Play Mode frames from the start of the replay, starting at 0. List the frames in increasing order.
- A key or button stays held from its down event until its up event, on every frame in between.
- The replay ends after the last listed frame and after `totalFrames`, whichever comes later.

| `type` | `data` |
|---|---|
| `key_down`, `key_up` | An Input System `Key` name, case-insensitive: `Space`, `A`, `Digit1`, `LeftArrow`, `Enter`, `Escape`, ... |
| `mouse_click`, `mouse_release` | `Left`, `Right`, or `Middle`. `mouse_click` only presses the button |
| `mouse_position` | `"x,y"` in screen pixels, origin at the **bottom-left** |
| `mouse_delta` | `"x,y"` pointer movement for that frame |
| `mouse_scroll` | One number, the vertical scroll for that frame |

Only keyboard and mouse are replayed; a game that reads touch input directly does not see them.

## Checks Before Replay

`replay-input --action start` checks every event first. An unknown `type`, a key or button name that does not exist, a position or delta that is not two numbers, a scroll that is not a number, a negative frame, or a frame listed after a later one fails the start with `Success: false`, and `Message` lists the first problems with their frame numbers. Nothing is replayed then.

## Examples

Set a frame rate before replaying: frames are converted to time by the game's frame rate, and a batch Editor without a Game view runs uncapped, so a hold of 90 frames would end in a moment.

```bash
uloop execute-dynamic-code --code 'UnityEngine.Application.targetFrameRate = 30; return "30";'
```

Coordinates from `screenshot --annotate-elements` (`SimX`/`SimY`, used by `simulate-mouse-ui`) have their origin at the top-left. Convert the y value: `y = Screen height - SimY`. For an element annotated at `SimX 78, SimY 98` on a 640x480 Game view, write `"78,382"`.

**Click a UI button** — the example under Shape: move first, press on a later frame, release a few frames later.

**Long press (3 s at 30 fps)** — hold a few frames longer than 90, because a hold of exactly 90 frames measures just under 3 s:

```json
{ "metadata": { "totalFrames": 100 }, "frames": [
  { "frame": 0, "events": [{ "type": "mouse_position", "data": "352,382" }] },
  { "frame": 2, "events": [{ "type": "mouse_click", "data": "Left" }] },
  { "frame": 97, "events": [{ "type": "mouse_release", "data": "Left" }] }
] }
```

**Drag and drop** — press, move in small steps over several frames, then release over the target. The drag starts only after the pointer moves past the EventSystem's `pixelDragThreshold`.

```json
{ "metadata": { "totalFrames": 30 }, "frames": [
  { "frame": 0, "events": [{ "type": "mouse_position", "data": "290,89" }] },
  { "frame": 2, "events": [{ "type": "mouse_click", "data": "Left" }] },
  { "frame": 4, "events": [{ "type": "mouse_position", "data": "282,104" }] },
  { "frame": 6, "events": [{ "type": "mouse_position", "data": "265,139" }] },
  { "frame": 8, "events": [{ "type": "mouse_position", "data": "244,180" }] },
  { "frame": 10, "events": [{ "type": "mouse_position", "data": "221,220" }] },
  { "frame": 12, "events": [{ "type": "mouse_position", "data": "213,240" }] },
  { "frame": 16, "events": [{ "type": "mouse_release", "data": "Left" }] }
] }
```

To see a replay frame by frame, start it as a `record-video` trigger: `uloop record-video --seconds 2 --trigger "replay-input --action start --input-path scripts/drag.json"`.

## Common Mistakes

- **Press and release on the same frame**: the button is never seen as held, so nothing is clicked. Put the release at least one frame later.
- **No `mouse_position` event**: the click lands wherever the mouse pointer last was, which after an earlier replay or `simulate-mouse-*` call can still be over some element.
- **Ending while held**: release every key and button on a frame you choose before the end, so the game sees the release when you expect it.
- **Screen size**: positions are not scaled. Replay a recording at the Game view size it was recorded at (`set-game-view-size`).
- **Waiting for something to appear**: frame numbers do not wait for loading or network. Get to the screen first, then replay the part that needs exact frame timing.
