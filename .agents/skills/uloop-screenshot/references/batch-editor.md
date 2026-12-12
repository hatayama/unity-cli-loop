# Batch Editor captures

`uloop launch --batch` starts the Editor with no window. Game View captures then render differently from a GUI Editor. This page lists the limits and the opt-in for a larger image.

## Without a window (default)

- `--capture-mode rendering` (and `auto` in Play Mode) renders the Play Mode cameras into an offscreen texture on each capture.
- The image is 640x480. `GameViewWidth` and `GameViewHeight` report that size. `--resolution-scale` still applies on top of it.
- The Game view resolution setting (`set-game-view-size`) has no effect, because no Game view exists.
- Screen Space - Overlay canvases are drawn. A scene with no Play Mode camera renders black.
- `--window-name` captures fail, because there is no window to capture.
- Offscreen rendering is not used on the Null graphics device, because nothing would draw.

## Larger image (opt-in window)

Run `uloop game-view-mode --to GameView` once. It opens a Game window in the batch Editor. Later captures read that window's render target, so the image uses the window's size. The window appears on screen, which is why this is opt-in and not the default.

## Why no window by default

A window in batch mode shows UI, and batch Editors are started so that they run without one. The offscreen path keeps the default windowless.
