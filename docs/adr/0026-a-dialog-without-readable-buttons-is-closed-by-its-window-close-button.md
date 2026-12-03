# A Dialog Without Readable Buttons Is Closed by Its Window Close Button

Date: 2026-12-03

## Decision

`uloop press-dialog-button --close-window` presses the close button of the frontmost modal dialog's
window. It takes no value, and `press-dialog-button` takes exactly one of `--label` and
`--close-window`, each once. It acts only on the frontmost modal dialog, as `--label` does.

- When the frontmost dialog lists one or more `Buttons`, `--close-window` presses nothing and fails
  with the new error code `DIALOG_HAS_BUTTONS`, with the labels in `Details.Buttons` and a step to
  press one with `--label`.
- When the window has no close button, or its close button is disabled, it presses nothing and fails
  with `DIALOG_NOT_ANSWERABLE`.
- After the click, it looks again with the same rules as `--label` until the dialog is gone. On
  success it prints `Success`, `ClosedWindow: true`, the `Title`, `Message`, and `Buttons` read
  before the click, and `NextDialogs` when another dialog is open. It does not print `Pressed`, and
  the `--label` output does not change.
- Where uloop can press dialog buttons and the frontmost dialog lists no `Buttons`, the `NextActions`
  of `uloop status`, of a command stopped by a dialog, and of `uloop launch` offer `--close-window`,
  say that closing usually cancels the dialog, and ask the agent to close it only when cancelling
  fits the user's request and loses no work, and to ask the user otherwise. `uloop launch` adds its
  old-package step after either the press or the close guidance.
- On Windows, `--close-window` returns `DIALOG_NOT_ANSWERABLE` until it is implemented there.

On macOS the click goes through System Events. The script reads the dialog with the same conditions
as the `--label` press (an `AXDialog` window whose `AXModal` is true, skipping an untitled window
without named buttons), and then rebuilds the click target from the `AXDialog` subrole and the title
it read, never from the index the reading loop used. It checks each candidate's `AXModal` again, and
clicks the button whose subrole is `AXCloseButton`. When resolving that target throws -1719 (invalid
index) or -1728 (can't get object), nothing was clicked, and the error is safe to retry; any other
script error may come after the click, so it is not.

The remaining limit: a different `AXDialog` with the same title that replaces the dialog between the
`AXModal` check and the click cannot be told apart. The `--label` press has the same kind of limit.

## Context

Some modal dialogs are `EditorWindow`s opened with `ShowModal()` whose buttons are UI Toolkit or
IMGUI elements. The operating system cannot see those buttons: they are not in macOS Accessibility,
and they are not Win32 child windows. Package Manager's "Missing Signature" dialog in Unity 6000.3 is
one: `uloop get-dialogs` reads its title but no message and no buttons, `--label` cannot answer it,
and `uloop launch` stops at it with `BLOCKED_BY_DIALOG`. An agent could only ask the user.

Measured on macOS with a probe modal window built the same way (two UI Toolkit buttons, `ShowModal()`):

1. `get-dialogs` printed the window's title with an empty `Message` and `Buttons`.
2. Accessibility showed only the three frame buttons, all without names: `AXCloseButton` (enabled),
   `AXZoomButton` (enabled), and `AXMinimizeButton` (disabled).
3. Clicking `AXCloseButton` closed the modal window. When `ShowModal()` returned, the result the UI
   Toolkit buttons set was still its initial value, the same value the dialog's own "Close" button
   leads to. In Package Manager's dialog the result starts as `Cancel` and only a button click
   changes it, so closing the window cancels it and does not open Package Manager.
4. A window specifier built from an index (`windows[0]`) is resolved again at the moment of the
   click. Once the dialog had closed, index 0 named the Editor's main window, whose first button is
   also an `AXCloseButton`; reading the title through the same specifier after the click returned the
   main window's title. Clicking through an index can close the main window.
5. A specifier that asks for an `AXDialog` with the dialog's title closed the modal window while it
   was open, and threw -1719 without clicking anything when no dialog was open; the Editor stayed
   `Ready`. The main window's subrole is `AXStandardWindow`, so that specifier never resolves to it.

## Considered Options

- Press the default button with Enter: rejected. The default button of "Missing Signature" is "Open
  Package Manager", not a cancel, and a key press needs Unity in front, where it can land in another
  window.
- Press a button by its position: rejected. There are no buttons to list, and the dialog guidance
  says not to choose a button by its position.
- Send Escape: rejected. This kind of window has no Escape handling, so nothing promises it closes.
- Recognize known dialogs by title: rejected. Titles are translated, so the match fails in an Editor
  that is not in English.
- Press the close button through an index specifier: rejected. Measurement 4 shows it can resolve to
  the main window's close button.
- Allow `--close-window` on a dialog that lists buttons: rejected. What closing chooses differs by
  system (a Windows message box answers a close as its cancel button; a macOS alert has no close
  button), so the agent could not know which answer it gave.

## Consequences

- An agent can get past a modal Editor window without readable buttons where cancelling fits, without
  asking the user.
- Closing is a cancel in the dialogs measured, not in every dialog. The guidance therefore asks the
  agent to check that cancelling fits and loses no work before closing.
- Windows still asks the user for such a dialog until its own implementation lands.

## Revisit When

- Unity exposes UI Toolkit buttons to macOS Accessibility or to Windows UI Automation, so their labels
  can be read: prefer `--label` and reduce the `--close-window` guidance.
- A modal window is found where closing confirms instead of cancelling: name that window in the
  guidance and the documentation, and ask the user before closing it.
- Matching the title with `whose` turns out to miss, for example with non-ASCII titles: change how
  the click target is matched.
