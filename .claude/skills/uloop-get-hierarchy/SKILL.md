---
name: uloop-get-hierarchy
toolName: get-hierarchy
description: "Get the Unity scene hierarchy as a structured tree. Use for parent-child structure, descendants, roots, or subtrees under objects the user currently selected."
---

# uloop get-hierarchy

Get Unity Hierarchy structure from the whole scene, a root path, or selected Hierarchy objects.

Use this for hierarchy structure, especially descendants under the current selection. Use `find-game-objects --search-mode selected` when you need selected object details or component properties.

## Usage

```bash
uloop get-hierarchy [options]
```

## Parameters

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `--root-path` | string | - | Root GameObject path to start from (case-sensitive); a path that matches no object is an error |
| `--max-depth` | integer | `-1` | Maximum depth (-1 for unlimited) |
| `--no-include-components` | flag | - | Exclude component information |
| `--no-include-inactive` | flag | - | Exclude inactive GameObjects |
| `--include-paths` | flag | - | Include full path information |
| `--use-components-lut` | string | `auto` | Use LUT for components (`auto`, `true`, `false`) |
| `--use-selection` | flag | - | Use selected GameObject(s) as root(s). When set, `--root-path` is ignored. |

## Output

Returns JSON in one of two forms, decided by size:

- 16 KB or less as one-line JSON: `Context` and `Hierarchy` (GameObject tree, components, etc.) are in the response itself. No file is written.
- Larger: the hierarchy is saved to a file, and the response has `HierarchyFilePath` (path to that JSON file) and `Message`. Open the file to read its `Context` and `Hierarchy`.

With `--use-selection` and nothing selected, the response is a success with an empty `Hierarchy` and a `Message` that says so. `Message` also says when `--no-include-inactive` left out an object that `--root-path` or the selection asks for.

When `--root-path` matches no object, the error contains a `find-game-objects` command that searches for the last name of the path and ignores letter case; run it and use the `Path` it returns.

Each node leaves out `tag` when it is `Untagged` and `layer` when it is 0.
