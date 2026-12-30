---
name: uloop-screenshot
toolName: screenshot
description: "Capture Unity Editor windows, Game View rendering, or what one camera sees as PNG. Use for visual checks, debugging, documentation, or annotated UI element coordinates. A screenshot is one frame; for flicker, stutter, one-frame glitches, or anything that changes between frames, use record-video."
---

# uloop screenshot

Save a PNG of the game or of any Unity EditorWindow by name, in Edit or Play Mode.

## Usage

```bash
uloop screenshot [--window-name <name>] [--resolution-scale <scale>] [--match-mode <mode>] [--capture-mode <mode>] [--annotate-elements] [--annotate-raycast-grid] [--raycast-layer-mask <layers>] [--elements-only] [--output-directory <path>] [--output-file-name <name>] [--trigger "<uloop command>"] [--delay-seconds <seconds>] [--camera <name|path>] [--prefab-path <path>] [--prefab-background-color <color>]
```

## Parameters

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `--window-name` | string | `Game` | Window to capture (for example `Game`, `Scene`, `Console`, `Inspector`). `Game` and `Simulator` mean the game; any other name captures that window, in Play Mode too, and is an error with `--capture-mode rendering` or an annotate option. When only a Device Simulator tab is open, `Game` falls back to it. |
| `--resolution-scale` | number | `1.0` | Resolution scale (0.1 to 1.0) |
| `--match-mode` | enum | `exact` | Window name matching mode: `exact`, `prefix`, or `contains`. Used by window captures only. |
| `--capture-mode` | enum | `auto` | `auto` - window when `--window-name` names another window than the game's, or outside Play Mode when a Game or Simulator tab is open; rendering otherwise. `window` - capture EditorWindow including toolbar, `rendering` - capture the game's cameras and UI only, in Edit or Play Mode, `GameView` - alias for `rendering`. Before passing raw rendering pixels to simulate-mouse-input (including `--dry-run`) or simulate-mouse-ui, divide them by `ResolutionScale` and add `ImageToInputOffsetY` to y. |
| `--output-directory` | string | `""` | Output directory path for saving screenshots. When empty, uses default path (.uloop/outputs/Screenshots/). Accepts absolute paths. |
| `--output-file-name` | string | `""` | PNG name without a folder; `.png` is added, several windows get `_1`, `_2`, and an existing file is overwritten. Empty: `<Window>_<timestamp>.png`. |
| `--trigger` | string | - | CLI-only. uloop command (no leading `uloop`) to run first; the capture follows when it returns. A failed trigger takes no screenshot. |
| `--delay-seconds` | number | - | CLI-only. Seconds (0-60) to wait after the trigger, or before the capture without one. |
| `--annotate-elements` | flag | - | Annotate interactive uGUI elements and UI Toolkit controls on screen-space panels with index labels and interaction hints (A / CLICK, B / DRAG, ...). The response lists them in `AnnotatedElements`. Play Mode only. |
| `--annotate-raycast-grid` | flag | - | Annotate clustered 3D physics collider candidates as `PhysicsCollider` entries in `AnnotatedElements`. Uses `Camera.main` visibility and the same top-left Game View coordinates as `simulate-mouse-input`. Play Mode only. |
| `--raycast-layer-mask` | string | `""` | Comma-separated names of the physics layers that `--annotate-raycast-grid` clusters, as far as `Camera.main` shows them. When omitted, `Physics.DefaultRaycastLayers`. |
| `--elements-only` | flag | - | Return only annotated element JSON without capturing a screenshot image. Requires `--annotate-elements` or `--annotate-raycast-grid`. Play Mode only. |
| `--camera` | string | `""` | Capture what one camera of the loaded scenes sees, even one that is off, without changing the scene. Takes its name, or its path when several share the name. If several or none match, nothing is captured and the cameras are listed. |
| `--prefab-path` | string | `""` | Prefab or model asset path to render alone in an isolated preview scene, in Edit or Play Mode. Open scenes, Prefab Mode, and the asset stay untouched. |
| `--prefab-background-color` | string | `""` | Background for `--prefab-path` as `#RRGGBB` or `#RRGGBBAA`. Empty uses `#808080`. |

## Window Name

The window name is the text in the window's title bar (tab), in any letter case. More names: Project, Hierarchy, Animation, Animator, Profiler, or a custom EditorWindow's title. Examples for `--match-mode`: [references/match-modes.md](references/match-modes.md). When another tab covers the window or the Game view, the capture first switches to its tab.

## Device Simulator

Read [references/device-simulator.md](references/device-simulator.md) before capturing or clicking through the Simulator.

## Capturing a moment

To capture right after an action, read [references/trigger.md](references/trigger.md).

## Output

Returns JSON with:

- `ScreenshotCount`: Number of images
- `ResolvedCaptureMode`: `"window"`, `"rendering"`, `"camera"`, or `"prefab"` — the mode actually used after resolving `auto`
- `Warning`: Appears when a window capture shows the Game or Simulator tab during Play Mode, and for any image captured while Play Mode is paused (UGUI/canvas content may show the frame rendered before the pause; run `uloop control-play-mode --action Step` once and capture again to refresh it).
- `Screenshots`: Array of screenshot info, each containing:
  - `ImagePath`: Absolute path to the saved PNG file. Empty (`""`) when `--elements-only` is used because no image file is written; `FileSizeBytes`, `Width`, and `Height` are then `0`, while `GameViewWidth`/`GameViewHeight` and `AnnotatedElements` still carry real values. Otherwise open exactly this file: the newest one in the folder (`ls -t`) can be an older capture.
  - `FileSizeBytes`: File size
  - `Width`, `Height`: Captured image size in pixels
  - `ImageCoordinateSystem`: `"top-left-game-view"`, `"top-left-window"`, `"top-left-camera-image"`, or `"top-left-prefab-image"`
  - `ResolutionScale`: The scale used
  - `ImageToInputOffsetY`: Y offset for top-left-game-view coordinates
  - `GameViewWidth`, `GameViewHeight`: Game View size in input coordinates at capture time, the basis for `SimX`/`SimY`. Rendering captures only, including `--elements-only`
  - `RequestedAtGameTime`, `CapturedAtGameTime`, `CapturedAtFrame`: Play Mode rendering and camera only; game time at start and read
  - `ScreenshotToInputFormula`: Window/camera/prefab captures only: why their pixels are not input coordinates
  - `AnnotatedElements`: Annotated element metadata, only when `--annotate-elements` or `--annotate-raycast-grid` finds one.
  - `RaycastLayerSummaries` / `RaycastLayerNamesChecked`: Physics-layer diagnostics, only when `--annotate-raycast-grid` has values.

For `AnnotatedElements` / `RaycastLayerSummaries` fields and gameView coordinate conversion, read [references/annotated-elements.md](references/annotated-elements.md) before using screenshot coordinates with mouse simulation tools.

When several windows match (several Inspectors, or `contains` mode), each is captured with a number in its file name (`Inspector_1_*.png`).

## Edit Mode

Outside Play Mode a rendering capture draws the open scenes as they are now, unsaved edits included, on Display 1 at the Game view's size, without switching tabs.

## No Game view

With no Game view or Simulator (a batch Editor, or a GUI Editor without them), rendering captures are 640x480 with overlay UI. For a larger image, run `uloop set-game-view-size` first. A batch Editor captures any other window once a script or command has opened it. See [references/batch-editor.md](references/batch-editor.md).

## Notes

- Unity can stay behind other windows; skip focus-window
- A window capture needs its window open in Unity Editor
- Before using --camera, read [references/camera-capture.md](references/camera-capture.md); before --prefab-path, [references/prefab-capture.md](references/prefab-capture.md).
