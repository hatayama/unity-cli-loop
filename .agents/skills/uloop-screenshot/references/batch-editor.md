# Batch Editor captures

`uloop launch --batch` starts the Editor with no window. Game View captures then render differently from a GUI Editor with its Game view open. This page lists the limits and how to get a larger image. A GUI Editor with no Game view or Simulator is covered at the end.

## Without a window (default)

- `--capture-mode rendering` (and `auto` in Play Mode) renders the Play Mode cameras into an offscreen texture on each capture.
- The image is 640x480 unless you set another size (see below). `GameViewWidth` and `GameViewHeight` report the size. `--resolution-scale` still applies on top of it.
- Screen Space - Overlay canvases and IMGUI (`OnGUI`) are drawn. With no Play Mode camera the rest of the image is black.
- Only cameras that target Display 1 are rendered.
- Nothing draws between captures, so `OnGUI` runs only while a capture or a recording frame renders.
- Nothing paces Play Mode either: it runs without a frame-rate cap, at thousands of frames per second, unless the game sets `Application.targetFrameRate`. Movement that scales with `Time.deltaTime` is tiny per frame, and input replays finish faster than they were recorded.
- Window captures (`--window-name`, or `--capture-mode auto` outside Play Mode) and window recordings fail until that window is open.
- On Windows, the first capture or recording, Play Mode entry, `uloop set-game-view-size` change or reset, or Game window closing in Play Mode creates one hidden 1x1 Editor window (`UnityCliLoopOffscreenRenderHost`), because Unity's camera render crashes there without any window and the windowless size is set through it. It stays hidden, has no taskbar button, and is not the process main window.
- On a Null graphics device (for example `-nographics`, which `uloop launch` does not pass), offscreen rendering is not used. Rendering capture and recording then fail at once instead of waiting.

## Larger image (still without a window)

`uloop set-game-view-size --width W --height H` changes the size the batch Editor renders at. No window opens, and the user-wide Game View size list stays as it is.

- `Screen`, camera pixel sizes, UI layout, captures, recordings, and input coordinates all use the new size.
- It can be set in Edit Mode or in Play Mode. It survives leaving Play Mode and domain reloads, and ends with `--reset` (back to 640x480) or when the Editor quits.
- While Play Mode is paused, `Screen` takes the new size on the next frame, so run `uloop control-play-mode --action Step` before a capture that depends on it.
- A recording keeps the size it started with. Frames rendered after a size change are skipped and counted in `SkippedFrameCount`, so set the size before recording.
- Unity's Editor-only `Handles.GetMainGameViewSize()` keeps answering 640x480. Editor scripts that need the size should read `Camera.pixelWidth` / `pixelHeight`.

## Opening a Game window

`uloop game-view-mode --to GameView` opens a visible Game window in the batch Editor, at the window's own size. Captures then read that window, and `set-game-view-size` changes its size. Open it only to look at the game: the window stays on screen, and `--reset` does not close it. It does not come back by itself on the next batch start.

Once the window closes, the batch Editor is back at the windowless size: `Screen`, camera pixel sizes, captures, and input coordinates return to it within a frame in Play Mode, and the next Play Mode session starts at it.

## GUI Editor with no Game view

A macOS or Linux GUI Editor whose Game view and Simulator are closed captures Play Mode the same way: rendering captures and Game View recordings render the cameras offscreen at 640x480 with overlay UI, and `GameViewWidth` and `GameViewHeight` report that size. A Game view opened and closed during Play Mode leaves no trace in later captures. With a Game view or Simulator open again, captures read that view at its size.

A Windows GUI Editor has no offscreen path, because it does not keep the windowless size. Rendering captures and Game View recordings there fail until a Game view or Simulator is open, and Play Mode frames keep the size of the view that closed.
