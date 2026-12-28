# Batch Editor captures

`uloop launch --batch` starts the Editor with no window. Game View captures then render differently from a GUI Editor with its Game view open. This page lists the limits and how to get a larger image. A GUI Editor with no Game view or Simulator is covered at the end.

## Without a window (default)

- A plain `uloop screenshot` and `--capture-mode rendering` render the game's cameras into an offscreen texture on each capture, in Edit Mode as in Play Mode.
- The image is 640x480 unless you set another size (see below). `GameViewWidth` and `GameViewHeight` report the size. `--resolution-scale` still applies on top of it.
- Screen Space - Overlay canvases and IMGUI (`OnGUI`) are drawn. With no game camera the rest of the image is black.
- Only cameras that target Display 1 are rendered.
- Nothing draws between captures, so `OnGUI` runs only while a capture or a recording frame renders.
- Nothing paces Play Mode either: it runs without a frame-rate cap, at thousands of frames per second, unless the game sets `Application.targetFrameRate`. Movement that scales with `Time.deltaTime` is tiny per frame, and input replays finish faster than they were recorded.
- Window captures (`--window-name Inspector`, or `--capture-mode window`) and window recordings work once a script or a command has opened that window, for example `EditorWindow.GetWindow` through `uloop execute-dynamic-code`. Until then they fail.
- Each capture renders inside a 1x1 Editor window at the top left corner of the screen, because Unity renders the game's cameras only while an Editor view paints. It is transparent (on Windows nearly so), never shown on macOS, has no taskbar button, and closes when the capture ends. A recording keeps one until it stops.
- On a Null graphics device (for example `-nographics`, which `uloop launch --batch` passes only on Linux with no X display), offscreen rendering is not used. Rendering capture and recording then fail at once instead of waiting.

## Larger image (still without a window)

`uloop set-game-view-size --width W --height H` changes the size the batch Editor renders at. No window opens, and the user-wide Game View size list stays as it is.

- `Screen`, camera pixel sizes, UI layout, captures, recordings, and input coordinates all use the new size.
- It can be set in Edit Mode or in Play Mode. It survives leaving Play Mode and domain reloads, and ends with `--reset` (back to 640x480) or when the Editor quits.
- While Play Mode is paused, `Screen` takes the new size on the next frame, so run `uloop control-play-mode --action Step` before a capture that depends on it.
- A recording keeps the size it started with. Frames rendered after a size change are skipped and counted in `SkippedFrameCount`, so set the size before recording.
- Unity's Editor-only `Handles.GetMainGameViewSize()` keeps answering 640x480. Editor scripts that need the size should read `Camera.pixelWidth` / `pixelHeight`.

## Opening a Game window

`uloop game-view-mode --to GameView` opens a visible Game window in the batch Editor, at the window's own size. In Play Mode captures then read that window, and `set-game-view-size` changes its size. In Edit Mode a plain `uloop screenshot` then captures the window with its toolbar, and `--capture-mode rendering` still renders Display 1 offscreen, at the window's Game view size. Open it only to look at the game: the window stays on screen, and `--reset` does not close it. It does not come back by itself on the next batch start. A batch Editor without a graphics device refuses to open it.

Once the window closes, the batch Editor is back at the windowless size: `Screen`, camera pixel sizes, captures, and input coordinates return to it within a frame in Play Mode, and the next Play Mode session starts at it.

## GUI Editor with no Game view

A GUI Editor whose Game view and Simulator are closed captures the game the same way: rendering captures and Game View recordings render the cameras offscreen at 640x480 with overlay UI, and `GameViewWidth` and `GameViewHeight` report that size. A Game view that was opened and closed again leaves no trace in later captures or input coordinates. With a Game view or Simulator open again, captures in Play Mode read that view at its size; in Edit Mode they behave as described above for an open Game window.
