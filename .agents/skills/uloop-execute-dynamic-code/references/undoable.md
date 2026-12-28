# Undoable Snippets

```bash
uloop execute-dynamic-code --undoable --code-file place.cs
```

| The snippet | The open scenes |
|---|---|
| fails or is cancelled | go back to their state before the run: new objects are gone, and changed, moved, or destroyed ones are back |
| succeeds | keep the changes, and one Undo takes back all of them: `Undo.PerformUndo()` in a later snippet, or Edit > Undo |

Write ordinary code. `Undo.RecordObject` and `Undo.RegisterCreatedObjectUndo` are not needed, and do no harm.

`SceneChanges` in the result says what happened to the changes. Read it after a failure before you run the snippet again.

A script reload in the middle of the run ends the snippet, and the open scenes go back then too. The command returns a connection error instead of `SceneChanges`.

## What is covered

- Everything in the scenes that are open when the snippet starts, and in the prefab open in Prefab Mode: objects, components, their order, prefab overrides, and scene settings such as fog and ambient light.
- A scene the snippet opens in place of the others, from the moment it is open. The scenes it replaced stay closed.

## What is not covered

- Files, assets, and project settings. That includes materials, prefab assets, and a scene file the snippet has saved: the open scene goes back, the saved file does not.
- Scenes the snippet opens next to the others. `SceneChanges` names them.
- Play Mode. The snippet is refused and does not run. Leave the option out there: Play Mode changes go away when it stops.

## When the changes stay after a failure

Unity clears its Undo history when a scene that was open before the run is closed, when Prefab Mode is left, and on `Undo.ClearAll()`. `SceneChanges` then says that nothing was taken back, and the scenes are left as the snippet left them. Do such steps in a snippet of their own.

A snippet that ignores `ct` goes on after it was cancelled and can change the scenes again; see [cancellation.md](cancellation.md).

## When to leave it out

For snippets that only read. The option marks the open scenes as changed even when nothing changes, and scenes with many objects take longer to record.

Without the option, a failed snippet leaves its changes. `SceneChanges` then names the first new root objects and counts the destroyed ones. Changes below them, or to objects that were there before, are not listed.
