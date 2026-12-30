# Capture One Camera (`--camera`)

`uloop screenshot --camera <name or path>` saves what one camera of the loaded scenes sees, with the camera's own settings. It works in Edit and Play Mode, also while a pause point holds the game, and it needs no change to the scene: the game goes on showing what it showed.

```bash
uloop screenshot --camera "MinimapCamera"
uloop screenshot --camera "Rig/MinimapCamera"
uloop screenshot --camera "Main Camera#2"
```

A camera that is off (disabled, or on an inactive GameObject) is captured as well, and `Message` says so. Use this to check a cutscene, minimap, or replay camera before the game switches to it.

## Naming the camera

- A name, or a path from the scene root when the value contains `/`. Letter case counts. A leading `/` is optional, and `/Main Camera` means only a camera at the root.
- When several cameras fit, none is captured. `Message` lists a quoted value for each of them that means only that camera, whether it is off, and its scene when the cameras are in more than one. Pass that value back.
- `#2` after a name or path takes the second match in hierarchy order. The list uses it when even the paths are equal, for example with two scenes that both have a root `Main Camera`.
- When no camera fits, `Message` lists the cameras there are. One that a script creates exists only in Play Mode.

## What the image shows

- **Size**: the Game view's size (change it with `uloop set-game-view-size`). A camera with a Viewport Rect gives only its part of the screen, and one that draws into a RenderTexture gives an image of that texture's size.
- **UI**: a World Space Canvas and a Screen Space - Camera Canvas of this camera are included. A Screen Space - Overlay Canvas and UI Toolkit screen panels are not, because no camera draws them; use `--capture-mode rendering` for the picture with them.
- **Other cameras**: only this one is drawn. In the Built-in pipeline, a camera with Clear Flags "Depth only" or "Don't Clear" is drawn over black instead of over the others, and `Message` says so. With Background Type "Uninitialized" in URP or "None" in HDRP, the image can differ from the game where the camera draws nothing: the pipeline defines no color there.
- **URP camera stacks**: a Base camera includes its Overlay cameras. An Overlay camera has no picture of its own, so asking for it fails and `Message` names the Base camera that shows it.
- **Scripts**: nothing is switched on for the capture. What a script would do once the camera is enabled is not in the image.

## Options

- `--resolution-scale`, `--output-directory`, `--output-file-name`, `--trigger`, and `--delay-seconds` work as for the other captures.
- `--prefab-path`, `--prefab-background-color`, `--annotate-elements`, `--annotate-raycast-grid`, `--raycast-layer-mask`, `--elements-only`, `--capture-mode window`, and a `--window-name` of another window are rejected.

## Output

`ResolvedCaptureMode` is `"camera"` and `ImageCoordinateSystem` is `"top-left-camera-image"`. The pixels are not Game View coordinates, so `ScreenshotToInputFormula` reports that mouse input cannot use them.
