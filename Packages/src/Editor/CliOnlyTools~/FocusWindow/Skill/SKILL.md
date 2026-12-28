---
name: uloop-focus-window
description: "Bring the Unity Editor window to front. Use only when the user asks to see Unity, or when a uloop warning or error says to. It takes the user's screen, and captures, input, and Play Mode work without it."
---

# uloop focus-window

Bring Unity Editor window to front using OS-level commands.

## When not to use it

This takes the screen and the keyboard away from what the user is doing. Do not run it before `uloop screenshot`, `uloop record-video`, `uloop simulate-keyboard`, or `uloop simulate-mouse-*`, or to keep Play Mode running: they work while Unity is behind other windows, hidden, or minimized.

## Usage

```bash
uloop focus-window
```

## Output

Returns JSON with:

- `Success`: Whether the focus operation succeeded
- `Message`: Status message (e.g. `Unity Editor window focused (PID: 12345)`, or the failure reason such as `Unity project not found` / `No running Unity process found for this project` / `Failed to focus Unity window: <reason>` / `The Unity Editor for this project runs in batch mode, which focus-window does not support. ...`)

## Notes

- A batch Editor (`uloop launch --batch`, or one another tool started with `-batchmode`) is not supported: the command fails there and focuses nothing, even after a Game window was opened in it. A batch Editor is not throttled while unfocused, so captures, recordings, and Play Mode do not need the focus
