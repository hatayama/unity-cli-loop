---
name: uloop-execute-dynamic-code
toolName: execute-dynamic-code
description: "Execute C# with Unity APIs when existing uloop tools cannot inspect or edit enough. Use for reachable scene/component state, scene/prefab/menu automation, and PlayMode checks"
---

# Task

Run focused C# snippets in the active Unity Editor with `uloop execute-dynamic-code`.

For the selected GameObjects or their properties, use `find-game-objects --search-mode selected` first.

This tool can inspect reachable Unity state — GameObjects, components, public properties, static values, method results — but it cannot read local variables inside an already-running method. When those values matter, follow the `uloop-pause-point` skill: a pause point's `CapturedVariables` carries the locals, parameters, and instance fields at that line, and while Unity stays paused `UloopPausePoint.TryGetCapturedValue(name)` gives this tool live captured references (it returns `(bool Found, object Value)`; see its `references/captured-variables.md`). That skill also covers the reverse: an `EditorApplication.update` watcher, registered from this tool, that freezes Unity on the first frame a condition holds. Never poll or sleep inside a snippet: the body runs on the main thread, and a long await keeps other tool commands BUSY — pass `ct` (see [references/cancellation.md](references/cancellation.md)).

When a PlayMode session is merely in the wrong state (a stuck scenario, a private flag that blocks the path under test), fix the state instead of the code: write the field from here (reflection reaches private fields) and go on. Nothing reloads, so the session survives, and project rules against reflection in production code do not apply.

## Parameters

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `--code` | string | - | Inline C# statements to execute, with any types they need declared next to them. `return` is optional, and `using` directives may appear at the top of the snippet. |
| `--parameters` | object | - | Shell-quoted JSON object literal for reusing a snippet with varying data or keeping values outside the code. Values are exposed as `parameters["param0"]`, `parameters["param1"]`, and so on. Omit for most snippets; never pass a JSON string value. |
| `--undoable` | flag | - | Edit Mode only. Put the open scenes back when the snippet fails, and make its changes one Undo step when it succeeds. Marks the scenes as changed, so omit it for snippets that only read. |
| `--wait-for-domain-reload` | flag | - | Wait for Domain Reload recovery after snippets that intentionally trigger Unity script reload or import work. Omit for normal inspection and editor-state workflows. |
| `--yield-to-foreground-requests` | flag | - | Allow foreground requests to preempt this execution |

CLI-only flag, accepted instead of a schema parameter:

- `--code-file <path>`: Read the C# statements from a file instead of `--code`. Use it when the shell cannot preserve inline code exactly. Exactly one of `--code` or `--code-file` is required.

## Code Rules

Write direct statements from your own Unity API knowledge — no class or method around them. `await` works, and a returned `Task` is awaited: its value becomes `Result`, its exception a failure.

```csharp
using UnityEngine;
float x = Mathf.PI;
return x;
```

Types may stand next to the statements: `class`, `struct`, `interface`, `enum`, `delegate`, `record`. They cannot see the snippet's locals, and a namespace is refused. A declared `MonoBehaviour` or `ScriptableObject` works until the next domain reload but cannot be saved: [references/declared-types.md](references/declared-types.md).

Prefer terminal commands for file operations.

A type an active hot reload introduced is nameable here; write its full name. Members hot reload *added* to a type are not; see the hot-reload skill's `added-field-wiring.md`.

Snippets run in the Editor context: `Screen.width` and `Screen.height` are Editor pixels, not the Game View or Simulator size; game code running in Play Mode sees that. For a ray through the Game View center, use `cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))`.

## Known transpiler constraints

On CS8421, CS8820, or a surprising type error around numeric literals (e.g. `Color32`
needing `(byte)255`), read [references/transpiler-constraints.md](references/transpiler-constraints.md)
— snippets hoist literals in ways that constrain `static` local functions and lambdas.

## Shell Quoting

In zsh/bash, single-quote the whole snippet: `--code 'return "hi";'`. When the shell mangles a snippet, or on Windows/PowerShell, read [references/shell-quoting.md](references/shell-quoting.md) or use `--code-file`.

## When To Use Input Simulation Tools Instead

Calling UI handlers or runtime methods directly from a snippet is better for automation, state control, and quick diagnostics. Switch to the input tools only when the input route itself is what you verify:

| Scenario | Recommended tool | Why |
|----------|------------------|-----|
| Verify that a uGUI element responds through the real EventSystem pointer path | `simulate-mouse-ui` | Fires pointer and drag events through EventSystem raycasts. |
| Test gameplay that reads `Mouse.current`, button state, delta, or scroll | `simulate-mouse-input` | Injects Input System mouse state, which game code reads like player input. Requires the New Input System; without it, use a snippet instead of changing project settings. |
| Jump straight to a known callback, invoke a method, inspect state, or set up a test precondition | `execute-dynamic-code` | Direct, without the full input pipeline. |

## Output

Returns JSON:

- `Success`: boolean — overall execution success
- `Result`: value of the snippet's `return` statement (empty string when omitted), so return the data itself instead of building a string:
  - JSON for lists, dictionaries, groups (`{Key, Items}`), tuples, anonymous types, your own classes and structs (public fields and properties), and Unity values such as `Vector3`, at every level
  - a string for a single number, bool, enum, text, date, or a type with its own `ToString()`; a Unity object is `"Player (UnityEngine.GameObject)"`, so return the members you need
- `ResultOmitted` (string, optional): what was left out: beyond 10 levels or 10000 values, or members of a list class besides its items
- `SceneChanges` (string, optional): what became of the snippet's changes in the open scenes ([references/undoable.md](references/undoable.md))
- `Logs`: string[] — execution messages from the dynamic-code tool; read Unity Console `Debug.Log` output with `get-logs`
- `PartialResults` (object, optional): values that a snippet explicitly saves before it completes or fails
- `CompilationErrors`: object[] — Roslyn diagnostics with `Message`, `Line`, `Column`, `ErrorCode`, `Context` (the line the error is on, with a ^ under the error; a line of the wrapped code when the error is outside your snippet), optional `Hint` and `Suggestions`
- `ErrorMessage`: string — top-level failure summary (empty on success)
- `UpdatedCode` (string, optional): the wrapped form actually compiled; present only when a compilation error points outside your snippet (for example at a hoisted using directive)
- `Warning` (string, optional): Play Mode runs slowly because the Editor is unfocused and Run In Background is off. Follow its advice; `uloop focus-window` is not needed.

To retain an intermediate value across a later exception, opt in before the risky code:

```csharp
UloopDynamicCodePartialResults.Set("completedSteps", completedSteps);
```

`PartialResults` holds only values saved this way, as their `ToString()` text.

On `Success: false`, inspect `CompilationErrors` first. If empty, read `ErrorMessage` and `Logs`: it was a runtime exception, a cancellation, or an earlier cancelled snippet that is still running. The snippet runs in whichever mode (EditMode or PlayMode) the Editor is in.
