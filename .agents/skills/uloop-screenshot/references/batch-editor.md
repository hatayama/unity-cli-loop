# Batch Editor captures

`uloop launch --batch` starts the Editor with no window. Game View captures then render differently from a GUI Editor. This page lists the limits and the ways to get a larger image.

## Without a window (default)

- `--capture-mode rendering` (and `auto` in Play Mode) renders the Play Mode cameras into an offscreen texture on each capture.
- The image is 640x480. `GameViewWidth` and `GameViewHeight` report that size. `--resolution-scale` still applies on top of it.
- Screen Space - Overlay canvases and IMGUI (`OnGUI`) are drawn. With no Play Mode camera the rest of the image is black.
- Only cameras that target Display 1 are rendered.
- Nothing draws between captures, so `OnGUI` runs only while a capture or a recording frame renders.
- Nothing paces Play Mode either: it runs without a frame-rate cap, at thousands of frames per second, unless the game sets `Application.targetFrameRate`. Movement that scales with `Time.deltaTime` is tiny per frame, and input replays finish faster than they were recorded.
- Window captures (`--window-name`, or `--capture-mode auto` outside Play Mode) and window recordings fail until that window is open.
- On Windows, the first capture or recording creates one hidden 1x1 Editor window (`UnityCliLoopOffscreenRenderHost`), because Unity's camera render crashes there without any window. It stays hidden, has no taskbar button, and is not the process main window.
- On a Null graphics device (for example `-nographics`, which `uloop launch` does not pass), offscreen rendering is not used. Rendering capture and recording then fail at once instead of waiting.

## Larger image (opens a window)

These open a visible Game window in the batch Editor. Captures then read that window at its size:

- `uloop game-view-mode --to GameView` opens the Game view at the window's current size.
- `uloop set-game-view-size --width W --height H` opens it at that size. It also adds an entry to the user-wide Game View size list (`GameViewSizes.asset`, shared by every project). `--reset` removes the entry and, on macOS and Linux, closes the window that this command opened.

The window stays visible on screen, which is why this is opt-in. It does not come back by itself on the next batch start.

Closing the window puts a macOS or Linux batch Editor back at 640x480: `Screen`, camera pixel sizes, captures, and input coordinates return to it within a frame in Play Mode, and the next Play Mode session starts at it.

On Windows only the capture image returns to 640x480. `Screen` keeps the closed window's size until the Editor restarts, so UI is laid out for that size and clicks at annotated coordinates can miss. Restart the batch Editor after closing a Game window there.

## Why no window by default

A window in batch mode shows UI, and batch Editors are started so that they run without one. The offscreen path keeps the default windowless.
