# Focus return and open Scenes

The Unity package does nothing to open Scenes or the Prefab Stage when the Editor regains
focus. Files replaced outside Unity while it was unfocused (a `git checkout`, a revert, a tool
that writes or deletes a Scene) are Unity's to handle: Auto Refresh imports them, and Unity
raises its native "The open scene(s) have been modified externally" dialog for an open Scene
whose file changed. While that dialog holds the Editor, `uloop` commands stop with
`BLOCKED_BY_DIALOG`, `uloop status` lists the dialog with its buttons, and
`uloop press-dialog-button --label Reload` (or `Ignore`) answers it.

## Why there is no focus-return preflight

Package versions up to 3.36.10 ran a preflight on `EditorApplication.focusChanged(true)` and on
every return to Edit Mode. It saved dirty open Scenes and the dirty Prefab Stage when their file
had changed on disk, wrote missing Scene and Prefab files back from memory, and reloaded clean
changed ones, all so that native dialogs would not block `uloop` commands. It was removed because:

- It wrote files on every focus return with no `uloop` command running. A tool that creates and
  deletes a temporary Scene while that Scene is open had the Scene written back behind its back.
  When the Scene's folder was gone too, `EditorSceneManager.SaveScene` opened a Save Scene panel,
  and every later focus return opened it again.
- It treated the in-memory state as authoritative, so a `git checkout` of a dirty open Scene was
  overwritten with the unsaved edits — the very conflict the native dialog exists to ask about.
- The dialogs it avoided are now detected and answerable through `uloop status` and
  `uloop press-dialog-button`, which did not exist when the preflight was written.

What came back with the removal: a Scene file changed during Play Mode raises the native dialog
when Unity imports it after Play ends, and that dialog also holds `control-play-mode --action Stop`
until it is answered (#3047).

Do not reintroduce a focus-return step unless an Editor and platform that agents rely on cannot
report or answer the native dialog (Linux before Unity 6000.7 is the known gap). Even then, never
write an asset file on focus return; reloading a clean Scene from disk is the most such a step may do.

## What still resolves external Scene changes

- `uloop compile` compares each open Scene against a file fingerprint (`Exists`,
  `LastWriteTimeUtc`, `Length`) before it refreshes assets (`ExternalSceneChangeTracker` and
  `ExternalSceneChangeResolver` under `Packages/src/Editor/FirstPartyTools/Compile/`). A clean
  Scene that changed on disk is imported and reloaded; a dirty Scene that changed, or a Scene
  whose file is missing, is reported and never overwritten; dirty Scenes are saved first only when
  a reload of the whole Scene setup is required. `--stop-on-external-scene-changes` turns the
  reload into a hard stop. The changed Scene assets are imported synchronously before the reload:
  reloading first leaves the loaded Scene tied to the stale import, so the following
  `AssetDatabase.Refresh` raises the native dialog.
- The hot-reload Auto Refresh hold runs the same check before the refresh it starts on release
  (`ExternalSceneChangeCoordination.ResolveBeforeRefresh`).
- Fingerprints are recorded when a Scene is opened or saved, and Unity's native reload counts as an
  open, so a Scene reloaded through the dialog is not reported again. They survive domain reloads
  in `SessionState`, because a domain reload keeps the loaded Scenes in memory; only a new Editor
  session, which loads Scenes from disk, records a fresh baseline. A compile during Play (allowed
  when Script Changes While Playing is Recompile And Continue Playing) also records Scenes loaded
  only at runtime; returning to Edit Mode drops every fingerprint whose Scene is no longer open
  (`ExternalSceneSnapshotPruner`), so a later Play does not compare against them.
- `uloop run-tests` saves unsaved Scene and Prefab Stage changes before starting by default,
  and `uloop control-play-mode --action Play --unsaved-changes save` does so on request (its
  default `keep` saves nothing); that is an explicit, documented step in those tools.

## Why focus return does not hold Auto Refresh

Through 3.2.1 the package called `AssetDatabase.DisallowAutoRefresh` on focus loss and released
it only after the focus-return preflight ran. That hold is what caused issue #2575: Unity
evaluates its own focus-return Auto Refresh while the hold is still active, skips it, and does not
reschedule it after `AllowAutoRefresh`, so `.cs` files added or edited outside Unity stayed
unimported until an explicit `uloop compile`. Do not hold Auto Refresh across focus changes.

A different hold exists for live hot-reload patches. `HotReloadAutoRefreshHold` calls
`DisallowAutoRefresh` only while `HotReloadPatcher.ActiveChangeCount > 0`, so a
`uloop focus-window` cannot import edited `.cs` files and stop Play Mode. The hold is
released when the ledger returns to 0 (revert-all, a run that clears the last patch,
compile, or domain reload). Release then calls `AssetDatabase.Refresh` when the Editor is
focused and not playing; during Play the refresh is deferred to the next focus return or
`uloop compile`. Explicit `AssetDatabase.Refresh` from `uloop compile` still runs while
the hold is active.
