# simulate-mouse-ui Output Fields

Returns JSON with:

- `Success`: Whether the operation succeeded
- `Message`: Status message (e.g. "Clicked 'ButtonStart' at (400.0, 300.0)" or "Clicked at (400.0, 300.0) - no UI element hit"). When a press ran to its end, it also carries `NotInteractableReason` and names `BlockedTargetPath`, if they are set
- `Action`: Echoes which action was executed (`Click`, `Drag`, `DragStart`, `DragMove`, `DragEnd`, or `LongPress`)
- `HitGameObjectName`: Name of the GameObject that received the pointer events (nullable string; null if nothing was hit). It is the event-handler target resolved up the hierarchy from the raycast hit (the first `IPointerDownHandler`, else the first `IPointerClickHandler`, for `Click`/`LongPress`; the first `IDragHandler` for drags), so it can be an ancestor of the topmost raycast hit — a Button's child Text reports the Button. With `--bypass-raycast` it is the handler resolved the same way from `--target-path` (also possibly an ancestor), not the raycast hit and not necessarily the raw path GameObject itself. For a UI Toolkit hit it is the name of the outermost control an annotation would list (the same as the annotation's `Name`); when the picked element is not inside such a control (a bare `Label` or `VisualElement`), it is that element's own `name`, or its type name when empty, and the element is not annotated. Unlike uGUI, which reports null when no handler is found, UI Toolkit reports the picked element whether or not it handles pointer events
- `UiSystem`: Which UI system received the press (nullable string; `Click`/`LongPress` and drags, null if nothing was hit): `UGUI` for a target under a Canvas, `UIToolkit` for a UI Toolkit control, and `""` for a non-UI target such as a physics object
- `HitPath`: Path of the hit target in the form `AnnotatedElements[].Path` uses (nullable string; `Click`/`LongPress` and drags): a hierarchy path for GameObjects, `Document/Path#element` for UI Toolkit controls. Null when nothing was hit, or when the hit element belongs to no document, such as the menu of an open dropdown
- `NotInteractableReason`: Why a uGUI control under a `Click`/`LongPress` ignores it (nullable string), e.g. `Button on 'Canvas/Panel/Buy' is not interactable: CanvasGroup.interactable is false on 'Canvas/Panel'`. It names the control and lists every cause: its own `enabled` and `interactable`, and each `CanvasGroup` above it.
  - Read right before the event is sent, or at the hit test when no event is sent.
  - It is about that control only. Another component on the same object can still react, and when a child takes the pointer-down but its parent takes the click, the reason can be about the child; it then ends with `; the click goes to '<path>'`.
  - Null for UI Toolkit and drags, when the target has no uGUI control (`Selectable`), and when a timeout or pause came before the event was sent. Null does not prove that the game reacted: a Button without a listener or a control that refuses in its own code is not detected
- `BlockedTargetPath`: Path of the nearest uGUI or physics target behind the element under the pointer (nullable string), set when that element takes no click or press itself and so keeps the pointer from it, as a faded-out modal does. `NotInteractableReason` may then be about this target. Null when the press reached a target (see `HitPath`), when nothing behind would take it, when a timeout or pause came before the event was sent, and always for UI Toolkit and drags
- `PositionX`: Target X coordinate that was used (0 when a bypass press omitted it)
- `PositionY`: Target Y coordinate that was used (0 when a bypass press omitted it)
- `EndPositionX`: Drag end X coordinate (nullable float; populated for drag actions only)
- `EndPositionY`: Drag end Y coordinate (nullable float; populated for drag actions only)
- `InterruptedByPausePoint` / `PausePointId` / `PausePointHitCount` / `PausePointHits`: Pause-point interruption info (all nullable except the boolean). `PausePointHits` lists every marker hit during this input in hit order; `PausePointId` only names the latest one. See the Pause Point Inspection section in SKILL.md

Verify the visual outcome with a follow-up `uloop screenshot --capture-mode rendering --annotate-elements`.

A missing coordinate and a `--target-path` without `--bypass-raycast` return `Success = false` before any pointer event is sent; `Message` names the options.

Note: Click and LongPress on empty space (no UI element) still return `Success = true` with `HitGameObjectName = null`. Drag actions on empty space return `Success = false`.
When a uGUI element or physics object is under the pointer but takes no click or press, the result is the same no-hit result, and `Message` names that element and what it takes: a drag-only element (such as a draggable box) says to use `--action Drag`, a drop target says to drag something onto it, and anything else says it takes no clicks.

## UI Toolkit Elements

`Click`, `LongPress`, and the drag actions reach UI Toolkit controls at their annotated `SimX`/`SimY` (`--from-x`/`--from-y` for `Drag`). How presses and drags are delivered and what is not supported: `ui-toolkit.md`.
