---
name: uloop-get-hierarchy
toolName: get-hierarchy
description: "Get the Unity scene hierarchy, or the tree inside a prefab asset without opening it, as a structured tree. Use for parent-child structure, descendants, roots, or subtrees under objects the user currently selected."
---

# uloop get-hierarchy

Get Unity Hierarchy structure from the whole scene, a root path, selected Hierarchy objects, or a prefab asset.

Use this for hierarchy structure, especially descendants under the current selection. Use `find-game-objects --search-mode selected` when you need selected object details or component properties.

## Usage

```bash
uloop get-hierarchy [options]
```

## Parameters

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `--root-path` | string | - | Root GameObject path to start from (case-sensitive); a path that matches no object is an error |
| `--prefab-path` | string | `""` | Prefab or model asset path to read instead of the open scene, in Edit or Play Mode. Open scenes, Prefab Mode, and the asset stay untouched. Cannot be combined with `--use-selection` |
| `--max-depth` | integer | `-1` | Maximum depth (-1 for unlimited) |
| `--no-include-components` | flag | - | Exclude component information |
| `--no-include-inactive` | flag | - | Exclude inactive GameObjects |
| `--include-paths` | flag | - | Include full path information |
| `--use-components-lut` | string | `auto` | Use LUT for components (`auto`, `true`, `false`) |
| `--use-selection` | flag | - | Use selected GameObject(s) as root(s). When set, `--root-path` is ignored. |

## Reading a prefab asset

```bash
uloop get-hierarchy --prefab-path Assets/UI/Panel.prefab --root-path Panel/Header
```

- Paths start with the prefab's root object.
- The answer shows the saved file, with edits a script made to the loaded asset without saving. If the file or a prefab nested in it changed since Unity imported it, it is imported first; while that prefab is open in Prefab Mode the command fails instead and asks to close it. Unsaved edits in Prefab Mode are not in the answer; read them without `--prefab-path` while the prefab is open.
- When Unity could not load a nested prefab, `Message` says where its content is missing and what to do. A deleted nested or base prefab, or a variant whose base cannot be loaded, is an error that names the prefab.
- `--no-include-inactive` leaves out objects that are switched off themselves or through a parent.
- `Context.sceneType` is `prefabAsset`, and `Context.sceneName` is the asset path.
- Use `find-game-objects --prefab-path` for component values.

## Output

Returns JSON in one of two forms, decided by size:

- 16 KB or less as one-line JSON: `Context` and `Hierarchy` (GameObject tree, components, etc.) are in the response itself. No file is written.
- Larger: the hierarchy is saved to a file, and the response has `HierarchyFilePath` (path to that JSON file) and `Message`. Open the file to read its `Context` and `Hierarchy`.

With `--use-selection` and nothing selected, the response is a success with an empty `Hierarchy` and a `Message` that says so. `Message` also says when `--no-include-inactive` left out an object that `--root-path` or the selection asks for.

When `--root-path` matches no object, the error contains a `find-game-objects` command that searches for the last name of the path and ignores letter case; run it and use the `Path` it returns.

Each node leaves out `tag` when it is `Untagged` and `layer` when it is 0. `missingScriptCount` is the number of scripts Unity cannot find, which `components` cannot list; it is left out when there are none, and with `--no-include-components`.
