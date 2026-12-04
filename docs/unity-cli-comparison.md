# Measured comparison with the official Unity CLI

This document backs the rows marked (measured) in the comparison tables of the README: it records the setup, the commands, and the raw results, so the same measurement can be repeated when either tool releases a new version. Last measured on 2026-12-04.

## Versions and setup

- macOS, Unity 6000.5.8f1, Input System 1.20.0 (Active Input Handling: Input System only), uGUI 2.5.0; the EventSystem uses `InputSystemUIInputModule`.
- Official: Unity CLI 1.3.0, `com.unity.pipeline` 1.0.1.
- uloop: Unity package 3.37.0, dispatcher 3.18.4, project runner 3.15.0.
- Measured in the Editor on macOS: Play Mode for input and code changes, Edit Mode for dialogs (not in a built Player). The Game view was 2361x826.
- Test surface: when Play Mode starts, the probe script below creates a Screen Space - Overlay Canvas with a uGUI Button (logs the click count), a drag box (`IBeginDragHandler` / `IDragHandler` / `IEndDragHandler`; dragging moves the box), and a hold box (`IPointerDownHandler` / `IPointerUpHandler`; logs how many seconds it was held). Keys are logged through three readings at once: (a) reading the device directly, `Keyboard.current.spaceKey.wasPressedThisFrame` / `isPressed`; (b) polling an InputAction, `action.WasPressedThisFrame()` / `action.IsPressed()`; (c) InputAction callbacks, `started` / `performed` / `canceled`.

## Results: official Unity CLI

Commands: `unity command runtime simulate_pointer` and `unity command runtime simulate_key`.

| Operation | Result |
|---|---|
| Every command with Unity in the background (the Game view does not have focus) | Every command reports success, but nothing reaches the game. The cause is the Input System default `editorInputBehaviorInPlayMode = PointersAndKeyboardsRespectGameViewFocus` |
| `editor focus` | Unity comes to the front, but focus stays on another Editor window (Project Settings). Input reaches the game only after `editor invoke_menu "Window/General/Game"` focuses the Game view. With Unity in the background, `invoke_menu` alone does not focus it |
| All rows below: with the Game view focused | |
| Click the button (`--action click`) | Reaches the game (onClick fires once) |
| Drag (`down`, then `move` +200px, then `up`) | Does not drag. `BeginDrag` never arrives, and pointer up arrives at the destination with `dragging=False`. With four `move` steps in between (+20, +60, +120, +200), pointer up arrived at the position of the first `move`: sending `move` releases the button |
| Long-press for 1.5 seconds (`down`, wait 1.5 seconds in the shell, then `up`) | Reaches the game, but the box was held for 2.243 to 2.566 seconds. Each command takes 0.7 to 1.1 seconds (2.5 seconds for the first one) |
| `simulate_key --key Space` (press = press and release) | (a) Neither `wasPressedThisFrame` nor `isPressed` is ever true. (b) `WasPressedThisFrame()` is never true. (c) The callbacks `started`, `performed`, and `canceled` arrive in the same frame |
| W with `--action down`, 1 second, then `--action up` | (a) `isPressed` is true for about 2.05 seconds; `wasPressedThisFrame` is never true. (b) `IsPressed()` is true; `WasPressedThisFrame()` is never true. (c) `started` and `performed` arrive on down, `canceled` on up |

The official implementation (`Runtime/Commands/RuntimeInputCommand.cs` in the package) queues state events with `InputSystem.QueueEvent` and calls `InputSystem.Update()` right after, which is consistent with the press being processed outside the game's frame, where code in `Update` that checks per-frame presses cannot see it.

## Results: uloop

Unity was in the background with Finder in front (`Application.isFocused` was false).

| Operation | Result |
|---|---|
| `screenshot --capture-mode rendering --annotate-elements --elements-only` | Returns `SimX` / `SimY` for all three elements. The button and the hold box have `Interaction: Click`; the drag box has `Interaction: Drag` |
| `simulate-mouse-ui --action Click` | Reaches the game (onClick fires once) |
| `simulate-mouse-ui --action Drag` (+200px) | Drags in one command: `BeginDrag`, 56 `Drag` events, then `EndDrag`; the box moves to the target position |
| `simulate-mouse-ui --action LongPress --duration 1.5` | The box was held for 1.512 seconds |
| `simulate-keyboard --action Press --key Space` | (a) `wasPressedThisFrame` is true; the key is held for 5 frames (0.027 to 0.031 seconds). (b) `WasPressedThisFrame()` is true. (c) `started` and `performed`, then `canceled` 5 frames later |
| `simulate-keyboard --action Press --key W --duration 1` | Held for 1.004 to 1.013 seconds. (a), (b), and (c) all see it |
| After the run | Finder stays in front; uloop did not bring Unity to the front |

## Results: changing code in Play Mode

The probe logs once a second `plain=<version>` from a private method without an attribute (`PlainVersion`) and `tagged=<version>` from a public `[MethodReload]` method (`TaggedVersion`). Unity was in the background during Play Mode.

| Step | Official `script.methodreload reload <file>` | uloop `hot-reload` |
|---|---|---|
| Change the version string in both methods | Applied `TaggedVersion` only (the result listed `OfficialCliProbe.TaggedVersion`); `plain` kept the old version, with no error | Applied both (`PatchedTotal=2`) |
| Add a public field `ExtraCounter` and increment it in `TaggedVersion` | Failed to compile: CS1061, `'OfficialCliProbe' does not contain a definition for 'ExtraCounter'`; nothing was applied | Applied; the field counted up in the log |

## Results: a modal dialog in Edit Mode

A dialog was opened with `EditorUtility.DisplayDialog("Probe dialog", ..., "OK", "Cancel")` through `EditorApplication.delayCall`, then each command was run while it stayed open.

| Command | Result | Time |
|---|---|---|
| `unity status` | Reported the Editor as `unreachable` (exit 12); no mention of the dialog | 5.3 s |
| `unity command console status` (does not need the main thread) | Answered | 1.1 s |
| `unity command scene list_open` (needs the main thread) | Waited for its 60-second timeout, then exit 18: a modal dialog is open, no command can answer, close it in the Editor. The dialog's title and buttons were not shown | 61.1 s |
| `unity command editor dialog` | `No command named 'editor dialog' is available.` | 0.7 s |
| `uloop status` | `BlockedByDialog`, with the title, the message, and the buttons | 1.3 s |
| `uloop get-dialogs` | The title, the message, and the buttons | 0.2 s |
| `uloop get-hierarchy` | `BLOCKED_BY_DIALOG`: "was not run" | 1.2 s |
| `uloop press-dialog-button --label Cancel` | Pressed Cancel; the dialog closed | 0.6 s |
| `uloop status` (after the press) | `Ready` | 0.1 s |

## Other observations

- Updating the Pipeline package from 0.8.0-exp.1 to 1.0.1 broke compilation of existing scripts, because 1.0 renamed `[CodeReload]` to `[MethodReload]` (namespace `Unity.Pipeline.MethodReload`), and the Editor stopped at the "Enter Safe Mode?" prompt. `unity status --until-ready --timeout 400` kept reporting `starting` and did not touch the dialog. `unity pipeline editors` showed `serverReachable=false` with an empty `safeMode` column.
- `unity command editor dialog` returned `No command named 'editor dialog' is available.` on Unity 6000.5.8f1. The official CLI release notes (1.0.0-beta.16, 2026-11-03) say "In Unity Editor versions that support it" and "needs an Editor that serves its own endpoint".
- `unity open` in the official CLI 1.3.0 has `--until-ready`, which waits until the Editor can take commands.
- The official `test run` (`filter` is a partial match; `filter-type` is TestName, Assembly, or Category), `console get` (`tail` / `level` / `since`), `scene get_hierarchy` (a whole scene), and `editor.playmode start` / `pause` / `stop` (no single-frame step) match the existing table rows in the Pipeline 1.0 command reference.
- Command round trip, median of five runs after one warm-up run, with the Editor idle in Edit Mode and in the background: `unity command console get --tail 10` took 0.71 s and `uloop get-logs --max-count 10` took 0.10 s; `unity command scene get_hierarchy` took 0.84 s and `uloop get-hierarchy` took 0.10 s. `unity shell`, which runs many commands in one warm process, was not measured.

## Not tested

- A built Player (the official CLI can also send input to a Player with `--runtime`)
- IL2CPP, Windows, and Linux
- Input to UI Toolkit runtime panels
- Projects on the legacy Input Manager
- Games that receive input through the `PlayerInput` component's Send Messages or Unity Events behaviors
- The dialog commands on Unity 6000.7 or later, where the official `editor dialog` is expected to work.

## How to measure again

1. In a Unity 6.x project with the Input System package (Active Input Handling: Input System), install both tools: `unity pipeline install --force` and the uloop package. Use a scene whose EventSystem has no input module or already has `InputSystemUIInputModule`; the probe adds `InputSystemUIInputModule` only when the EventSystem has none.
2. Add the probe script below under `Assets/` and compile.
3. Before entering Play Mode, make the Game view at least 800 pixels wide so all three elements are on screen; the measurement used 2361x826 (for example `uloop set-game-view-size --width 2361 --height 826`). Enter Play Mode. The probe logs `[PROBE] layout ...` with the screen centers (origin bottom-left) of the button, drag box, and hold box.
4. Official CLI: focus the Game view first (`unity command editor focus`, then `unity command editor invoke_menu "Window/General/Game"`), then run `unity command runtime simulate_pointer` / `simulate_key` with those coordinates.
5. uloop: Bring another application (for example Finder) to the front so that Unity is in the background, then get coordinates from `uloop screenshot --capture-mode rendering --annotate-elements --elements-only` (origin top-left), then run `uloop simulate-mouse-ui` / `uloop simulate-keyboard`.
6. Read the `[PROBE]` lines with `uloop get-logs --search-text "[PROBE]"` or `unity command console get`.
7. Code changes: in Play Mode, edit the version strings in `PlainVersion` and `TaggedVersion`, then run `unity command script.methodreload reload <absolute path of the probe file>` or `uloop hot-reload`, and read the `[PROBE] reload` lines. To check a new field, add `public int ExtraCounter;`, increment it in `TaggedVersion` and include it in the log line, then run `unity command script.methodreload reload` and `uloop hot-reload` in that order. Edit the file with Unity in the background and keep it there until both commands have run: when Unity comes to the front with Auto Refresh on, it compiles the change itself, and the result no longer shows what either tool applied.
8. Dialogs: in Edit Mode, run `uloop execute-dynamic-code --code 'UnityEditor.EditorApplication.delayCall += () => UnityEditor.EditorUtility.DisplayDialog("Probe dialog", "A dialog opened by the comparison probe.", "OK", "Cancel"); return "scheduled";'`, then run the commands in the table above while the dialog is open.

### Probe script

```csharp
using System.Collections;
using Unity.Pipeline.MethodReload;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Builds a uGUI test surface when Play Mode starts and logs, with a [PROBE] prefix, which
// simulated pointer and keyboard input actually reaches it.
public sealed class OfficialCliProbe : MonoBehaviour
{
    private int _clickCount;
    private float _spacePressedAt = -1f;
    private int _spacePressedFrame = -1;
    private float _wPressedAt = -1f;
    private int _wPressedFrame = -1;
    private int _wHeldFrames;
    private bool _spaceLevel;
    private bool _wLevel;
    private bool _mouseLevel;
    private bool _forwardActionLevel;
    private InputAction _jumpAction;
    private InputAction _forwardAction;
    private float _nextReloadLogAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        GameObject host = new GameObject("OfficialCliProbe");
        host.AddComponent<OfficialCliProbe>();
    }

    private IEnumerator Start()
    {
        CreateActions();
        EnsureInputModule();
        Canvas canvas = CreateCanvas();
        RectTransform button = CreateButton(canvas.transform);
        RectTransform drag = CreateBox(canvas.transform, "DragBox", new Vector2(0f, 0f), new Color(0.2f, 0.6f, 1f));
        drag.gameObject.AddComponent<OfficialCliDragProbe>();
        RectTransform hold = CreateBox(canvas.transform, "HoldBox", new Vector2(300f, 0f), new Color(1f, 0.6f, 0.2f));
        hold.gameObject.AddComponent<OfficialCliHoldProbe>();

        // Layout settles after the first frame, so read screen positions only then.
        yield return null;
        Debug.Log($"[PROBE] layout screen={Screen.width}x{Screen.height} button={ScreenCenter(button)} drag={ScreenCenter(drag)} hold={ScreenCenter(hold)}");
    }

    private void Update()
    {
        LogReloadVersions();
        // Action-level polling is the other common way games read input, next to the callbacks.
        if (_jumpAction.WasPressedThisFrame())
        {
            Debug.Log($"[PROBE] action jump WasPressedThisFrame frame={Time.frameCount}");
        }

        if (_forwardAction.WasPressedThisFrame())
        {
            Debug.Log($"[PROBE] action forward WasPressedThisFrame frame={Time.frameCount}");
        }

        LogLevel("action forward IsPressed", _forwardAction.IsPressed(), ref _forwardActionLevel);

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        LogSpace(keyboard.spaceKey);
        LogW(keyboard.wKey);
        // Edge checks such as wasPressedThisFrame miss a press that was processed outside the player
        // loop, so also log level changes the game would see by polling isPressed.
        LogLevel("space", keyboard.spaceKey.isPressed, ref _spaceLevel);
        LogLevel("w", keyboard.wKey.isPressed, ref _wLevel);
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            LogLevel($"mouseLeft pos={mouse.position.ReadValue()}", mouse.leftButton.isPressed, ref _mouseLevel);
        }
    }

    // Logs once a second which body of each method runs, so a reload shows up as a new version.
    private void LogReloadVersions()
    {
        if (Time.realtimeSinceStartup < _nextReloadLogAt)
        {
            return;
        }

        _nextReloadLogAt = Time.realtimeSinceStartup + 1f;
        Debug.Log($"[PROBE] reload plain={PlainVersion()}");
        TaggedVersion();
    }

    private string PlainVersion()
    {
        return "v1";
    }

    [MethodReload]
    public void TaggedVersion()
    {
        Debug.Log("[PROBE] reload tagged=v1");
    }

    private void CreateActions()
    {
        _jumpAction = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
        _forwardAction = new InputAction("Forward", InputActionType.Button, "<Keyboard>/w");
        SubscribeCallbacks(_jumpAction, "jump");
        SubscribeCallbacks(_forwardAction, "forward");
        _jumpAction.Enable();
        _forwardAction.Enable();
    }

    private static void SubscribeCallbacks(InputAction action, string name)
    {
        action.started += _ => LogCallback(name, "started");
        action.performed += _ => LogCallback(name, "performed");
        action.canceled += _ => LogCallback(name, "canceled");
    }

    private static void LogCallback(string name, string phase)
    {
        Debug.Log($"[PROBE] callback {name} {phase} frame={Time.frameCount} t={Time.realtimeSinceStartup:F3}");
    }

    private void OnDestroy()
    {
        _jumpAction?.Dispose();
        _forwardAction?.Dispose();
    }

    private static void LogLevel(string name, bool value, ref bool last)
    {
        if (value == last)
        {
            return;
        }

        last = value;
        Debug.Log($"[PROBE] level {name} -> {value} frame={Time.frameCount} t={Time.realtimeSinceStartup:F3}");
    }

    private void LogSpace(KeyControl key)
    {
        if (key.wasPressedThisFrame)
        {
            _spacePressedAt = Time.realtimeSinceStartup;
            _spacePressedFrame = Time.frameCount;
            Debug.Log($"[PROBE] space pressed frame={Time.frameCount} isPressed={key.isPressed} releasedSameFrame={key.wasReleasedThisFrame}");
        }

        if (key.wasReleasedThisFrame && _spacePressedFrame >= 0)
        {
            Debug.Log($"[PROBE] space released frame={Time.frameCount} heldFrames={Time.frameCount - _spacePressedFrame} heldSeconds={Time.realtimeSinceStartup - _spacePressedAt:F3}");
            _spacePressedFrame = -1;
        }
    }

    private void LogW(KeyControl key)
    {
        if (key.wasPressedThisFrame)
        {
            _wPressedAt = Time.realtimeSinceStartup;
            _wPressedFrame = Time.frameCount;
            _wHeldFrames = 0;
            Debug.Log($"[PROBE] w pressed frame={Time.frameCount}");
        }

        if (key.isPressed)
        {
            _wHeldFrames++;
        }

        if (key.wasReleasedThisFrame && _wPressedFrame >= 0)
        {
            Debug.Log($"[PROBE] w released heldFramesWithIsPressed={_wHeldFrames} heldSeconds={Time.realtimeSinceStartup - _wPressedAt:F3}");
            _wPressedFrame = -1;
        }
    }

    private static void EnsureInputModule()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            GameObject eventSystemObject = new GameObject("EventSystem");
            eventSystem = eventSystemObject.AddComponent<EventSystem>();
        }

        // The sample scene's EventSystem has no input module, and uGUI receives nothing without one.
        if (eventSystem.GetComponent<BaseInputModule>() == null)
        {
            eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
        }
    }

    private static Canvas CreateCanvas()
    {
        GameObject canvasObject = new GameObject("ProbeCanvas");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Draw above the scene's own canvas so raycasts reach the probe elements first.
        canvas.sortingOrder = 100;
        canvasObject.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    private RectTransform CreateButton(Transform parent)
    {
        RectTransform rect = CreateBox(parent, "ClickButton", new Vector2(-300f, 0f), new Color(0.3f, 0.9f, 0.4f));
        Button button = rect.gameObject.AddComponent<Button>();
        button.onClick.AddListener(OnButtonClicked);
        return rect;
    }

    private void OnButtonClicked()
    {
        _clickCount++;
        Debug.Log($"[PROBE] button clicked count={_clickCount}");
    }

    private static RectTransform CreateBox(Transform parent, string name, Vector2 anchoredPosition, Color color)
    {
        GameObject box = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = box.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(150f, 150f);
        rect.anchoredPosition = anchoredPosition;
        box.GetComponent<Image>().color = color;
        return rect;
    }

    private static string ScreenCenter(RectTransform rect)
    {
        Vector2 point = RectTransformUtility.WorldToScreenPoint(null, rect.position);
        return $"({point.x:F0},{point.y:F0})";
    }
}

// Logs the drag callbacks a box receives and moves the box with the pointer.
public sealed class OfficialCliDragProbe : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    private int _dragEvents;

    public void OnPointerDown(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] drag-box down at={eventData.position}");
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] drag-box up at={eventData.position} dragging={eventData.dragging}");
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        _dragEvents = 0;
        Debug.Log($"[PROBE] drag begin at={eventData.position}");
    }

    public void OnDrag(PointerEventData eventData)
    {
        _dragEvents++;
        transform.position += (Vector3)eventData.delta;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] drag end at={eventData.position} dragEvents={_dragEvents} boxNow={RectTransformUtility.WorldToScreenPoint(null, transform.position)}");
    }
}

// Logs how long a box was held between pointer down and up.
public sealed class OfficialCliHoldProbe : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    private float _downAt;
    private int _downFrame;

    public void OnPointerDown(PointerEventData eventData)
    {
        _downAt = Time.realtimeSinceStartup;
        _downFrame = Time.frameCount;
        Debug.Log($"[PROBE] hold down frame={Time.frameCount}");
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] hold up heldFrames={Time.frameCount - _downFrame} heldSeconds={Time.realtimeSinceStartup - _downAt:F3}");
    }
}
```
