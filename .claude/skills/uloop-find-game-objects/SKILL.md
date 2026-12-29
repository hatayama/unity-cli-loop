---
name: uloop-find-game-objects
toolName: find-game-objects
description: "Find or inspect Unity GameObjects in the scene or inside a prefab asset without opening it, especially objects the user currently selected in the Hierarchy. Use for details, components, tags, layers, or name/path searches."
---

# uloop find-game-objects

Find GameObjects with search criteria or get details for currently selected Hierarchy objects.

Use this before `execute-dynamic-code` when identifying or inspecting selected GameObjects. Use `get-hierarchy` instead when you need the child tree, parent-child structure, or descendants under the selection.

## Usage

```bash
uloop find-game-objects [options]
```

## Parameters

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `--name-pattern` | string | - | Name pattern to search |
| `--search-mode` | string | `exact` | Search mode: `exact`, `path`, `regex`, `contains`, `selected` |
| `--required-components` | array | - | Required component types, each by its short or full name |
| `--tag` | string | - | Tag filter |
| `--layer` | integer | - | Layer filter (layer number) |
| `--max-count` | integer | `20` | Maximum number of results; must be at least 1 |
| `--include-inactive` | flag | - | Include inactive GameObjects |
| `--prefab-path` | string | `""` | Prefab or model asset path to search instead of the open scene, in Edit or Play Mode. Open scenes, Prefab Mode, and the asset stay untouched. Cannot be combined with `--search-mode selected` |
| `--include-inherited-properties` | flag | - | Include inherited properties in results |

Pass at least one of `--name-pattern`, `--required-components`, `--tag`, or `--layer`; with `--search-mode selected`, none of them.

In Play Mode every search also covers the objects in the `DontDestroyOnLoad` scene.

## Search Modes

| Mode | Description |
|------|-------------|
| `exact` | Exact name match (default). **Trap**: `--name-pattern "Camera"` will not match a GameObject named `"Main Camera"` — use `contains` or `regex` for partial matching. When nothing has the name, `Message` says so. |
| `path` | Hierarchy path search (e.g., `Canvas/Button`; a leading `/` anchors the first name at a scene root). Resolves inactive objects too, then applies `--include-inactive`, `--required-components`, `--tag`, and `--layer`. An empty result always carries a `Message`: nothing exists at the path, every reason the filters held the object back, or that reading it failed (see `ProcessingErrors`), so a missing object and a switched-off one are not confused. |
| `regex` | Regular expression pattern (.NET syntax). A pattern that cannot be parsed fails with the parser's reason. |
| `contains` | Partial name match |
| `selected` | The objects currently selected in the Editor |

When only inactive objects match and `--include-inactive` is not passed, `Message` says how many.

## Searching a prefab asset

```bash
uloop find-game-objects --prefab-path Assets/UI/Panel.prefab --required-components Button
```

- Paths start with the prefab's root object. All options except `--search-mode selected` work as in a scene, and a search criterion is needed here too.
- The answer shows the saved file, with edits a script made to the loaded asset without saving. If the file or a prefab nested in it changed since Unity imported it, it is imported first; while that prefab is open in Prefab Mode the command fails instead and asks to close it. Unsaved edits in Prefab Mode are not in the answer; search them without `--prefab-path` while the prefab is open.
- When Unity could not load a nested prefab, `Message` says where its content is missing and what to do. A deleted nested or base prefab, or a variant whose base cannot be loaded, is an error that names the prefab.
- An object counts as active when it and all its parents in the prefab are switched on; `ActiveInHierarchy` reports that.

## Output

Returns JSON with:

- `PrefabPath` (string): The searched asset, only with `--prefab-path`
- `Results` (array): Matching GameObjects, each containing:
  - `Name` (string): GameObject name
  - `Path` (string): Hierarchy path (e.g., `Canvas/Panel/Button`)
  - `ActiveSelf` (boolean): The object's own active state (`GameObject.activeSelf`)
  - `ActiveInHierarchy` (boolean): Whether it is active in the scene (`GameObject.activeInHierarchy`). `ActiveSelf: true` with `ActiveInHierarchy: false` means an inactive parent hides it
  - `Tag` (string): GameObject tag
  - `Layer` (number): Layer index
  - `Components` (array): Each entry has `Type` (short name, e.g., `Rigidbody`), `FullTypeName` (e.g., `UnityEngine.Rigidbody`), and `Properties` (every field the Inspector shows, as `{Name, Type, Value}`; see [Field values](#field-values))
  - `MissingScriptCount` (number): Scripts of the object that Unity cannot find, which `Components` cannot list. Only when there are any
- `TotalFound` (number): Results returned (after `--max-count` clipping). For multi-selection file export, this is the number exported.
- `HasMore` (boolean): `true` when more GameObjects matched than `--max-count` returned; `Message` then says to raise `--max-count`. `false` only means the limit did not clip the search: objects that could not be read are in `ProcessingErrors`, and a multi-selection export is in `ResultsFilePath`.
- `ErrorMessage` (string): Why the search did not run, set only with `Success: false`: no search criterion, a `--max-count` below 1, an invalid `regex` pattern, a component type, tag, or layer the project does not have, a `--prefab-path` that cannot be read, or a search that broke off. A search that ran and matched nothing is a success
- `ProcessingErrors` (array): GameObjects that matched but whose components could not be read, each `{GameObjectName, GameObjectPath, Error}`; they are left out of `Results`. Omitted/null on clean runs.

### Field values

| Field | `Type` | `Value` |
|-------|--------|---------|
| number, bool, string, char, `LayerMask` | `Integer`, `Float`, ... | the value itself |
| enum | `Enum` | member name; `"Left, Top"` for combined flags; the number when it has no name |
| vector, color, rect, bounds, ... | `Vector3`, ... | `{"x", "y", "z"}`, `{"r", "g", "b", "a"}`, ... |
| object reference | `ObjectReference`, `ExposedReference` | `{name, type, entityId}`; `name` is `None` when unset, `Missing` when the object is gone |
| array, list | `int[]`, `Material[]`, ... | `{count, items}`: the real number of elements and the first 10 |
| serializable class, struct, `UnityEvent` | the type's name | object with the serialized field names of the code |
| `[SerializeReference]` | `ManagedReference` | `{type, fields}` with the concrete type; `null` when unset. When a class was renamed or deleted, `<unset, or its class is missing>`, and `Omitted` names the class |
| curve, gradient | `AnimationCurve`, `Gradient` | keys and modes |

A property with `Omitted` shows only a part of its value: `count` is larger than the listed `items`, `"..."` tells how many fields are missing, or `<Type: not opened>` or `<Type: cannot be read>` stands in place. Limits: 5 levels, 50 nested values per field, and after 100 nested values in one component only the first value of each further field. Read the rest with `execute-dynamic-code`, for example `return GameObject.Find("Player").GetComponent<Inventory>().items;`.

### Multi-selection file export

For `selected` mode with **multiple** successfully serialized GameObjects, inline `Results` is not populated and the data is written to a file instead. Two extra fields appear:

- `ResultsFilePath` (string): Relative path under `.uloop/outputs/FindGameObjectsResults/`
- `Message` (string): e.g., "5 selected GameObjects exported to file."

A single selection and all other modes return inline. `selected` mode returns empty `Results` plus a `Message` when nothing is selected. Without `--include-inactive` it leaves inactive objects out, and `Message` says how many.
