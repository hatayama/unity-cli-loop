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

On macOS the dialog is read and its close button pressed through the Accessibility API, called
directly from JXA's ObjC bridge. The script reads the modal `AXDialog` windows of the Unity
application (skipping an untitled window without named buttons, as the `--label` press does), takes
the frontmost one, and sends `AXPress` to the close button element (`AXCloseButton`) that the read
returned. An element reference is not resolved again when it is pressed: once the window has
closed, the press fails with -25202 (`kAXErrorInvalidUIElement`) and reaches no other window. Only
-25202 counts as nothing pressed; any other press failure may come after Unity received it, so it
is not reported as safe to retry. Every call before the press only reads, so a failure there
pressed nothing. When a Unity window other than the untitled modal dialogs without named buttons that
the listing skips (such as a progress window; a real Editor listed its compile progress window
before the Safe Mode prompt) comes before the dialog found in `AXWindows`, the script presses nothing and fails with `DIALOG_NOT_ANSWERABLE` naming the window in front, before it
checks the dialog's buttons or close button. Each call waits at most 1 second for Unity, and missing Accessibility permission is
reported as such instead of as an empty dialog list.

On Windows the frontmost modal window is sent `WM_SYSCOMMAND` with `SC_CLOSE`, which is what a click
on its title bar's close button sends, after `WS_SYSMENU`, `CS_NOCLOSE`, and `GetTitleBarInfo` say the
button is there and enabled.

All four macOS dialog scripts (listing, `--label`, `--close-window`, and launch's answer to known
prompts) call the Accessibility API directly, so the only macOS permission they need is
Accessibility.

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
6. Pressing through that System Events specifier failed in a real run: `--close-window` returned
   `DIALOG_ANSWER_FAILED` after the 5-second limit, the following `get-dialogs` and `uloop status`
   dialog checks failed the same way, and the modal window stayed open. Bringing Unity to the front
   with `uloop focus-window` and running it again failed the same way.
7. Unity was not in front at that time. Its main thread kept running the modal loop
   (`ContainerWindow::MakeModal`); it was not frozen.
8. With Unity not in front, one System Events request such as reading a window's title took 0.6 to
   3.0 seconds; with Unity in front it took 0.3 to 0.4 seconds. After `uloop focus-window`, another
   app came back to the front within seconds and requests slowed down again. After the modal window
   had stayed open behind another app for five and a half minutes, `get-dialogs` failed twice after
   5.4 seconds.
9. Calling the Accessibility functions directly from JXA (`AXUIElementCopyAttributeValue`,
   `AXUIElementCopyMultipleAttributeValues`, `AXUIElementPerformAction`) took about 0.1 seconds per
   call with Unity not in front. After the same five and a half minutes, listing the windows and
   reading the dialog finished in 1.17 to 1.23 seconds in six runs (1.55 to 1.63 seconds including
   starting osascript).
10. `AXPress` on the close button element the read returned answered 0, the modal window closed,
    the `ShowModal()` result was `Cancel`, and status was `Ready`. Pressing the same element again
    after the window had closed answered -25202 and did nothing; the main window stayed open.
11. With Unity 6000.3.27f2, the real "Missing Signature" dialog opened when a package without a
    signature was added while the Editor was running. `get-dialogs` listed its title with an empty
    `Message` and `Buttons`, and `uloop launch` run against that Editor returned `BLOCKED_BY_DIALOG`
    and offered `--close-window`. With another app in front, `--close-window` closed the dialog in
    under a second and the front app did not change. `uloop launch` then answered `Ready`, and the
    windows Accessibility listed for Unity were the same as before the dialog opened: Package
    Manager did not open.
12. With Unity 6000.3.27f2 and modal windows stacked:
    - A modal Editor window opened with `ShowModal()` from inside another one (scheduled from the
      outer window's `CreateGUI`) had the subrole `AXDialog` but `AXModal` false, so it was not
      listed, and `get-dialogs` returned only the outer window. `AXWindows` was [inner, outer, main
      window], and `--close-window` closed the outer window and answered `ClosedWindow: true` while
      the inner one stayed open.
    - With a `DisplayDialog` alert opened over a modal Editor window, `AXWindows` was [modal window,
      alert, main window]. `--close-window` pressed the modal window's close button, nothing
      closed, and it answered `DIALOG_ANSWER_FAILED`.
    - In every state measured, the order of `AXWindows` matched the front-to-back order of
      `CGWindowListCopyWindowInfo`.
    - A lone modal window, a lone `DisplayDialog`, and the real "Missing Signature" dialog were each
      first in `AXWindows` with a utility window, a floating Editor window, and uloop's Setup window
      open, whether Unity was in front or not.
    - With uloop's Setup window open and the real "Missing Signature" dialog shown, right after
      `uloop launch` brought Unity to the front, `AXWindows` was [Missing Signature, Setup window,
      main window]; the CG window level was 8 for the dialog and 3 for the Setup window. With Finder
      then put in front, `--close-window` closed the dialog, and Finder stayed in front.

What is known about the slowness is only that it depends on whether Unity is in front. Whether
another session using System Events at the same time contributed was not ruled out.

While the macOS screen was locked, a modal Editor window that `CGWindowListCopyWindowInfo` listed
on screen could not be read through Accessibility: the application's `AXWindows`, `AXMainWindow`,
and `AXFocusedWindow` each returned an element whose `AXRole` was `AXApplication`, System Events
listed no windows, and bringing Unity to the front changed nothing. `get-dialogs` then answered an
empty list, and a command held by that window waited for more than 5 minutes instead of failing
with `BLOCKED_BY_DIALOG`. The scripts therefore check the session's lock state before reading and
fail a read whose window does not have the role `AXWindow`, so neither case is reported as no
dialog. For the same reason, an attribute value that carries an AXError other than "unsupported" or
"no value" fails the read instead of counting as a missing attribute.

On Windows 11 with Unity 2022.3, a probe that called Win32 directly from PowerShell found the window
to close was the one `get-dialogs` lists first: each time, it was the only window that was visible
and enabled with a disabled owner. `WM_SYSCOMMAND` with `SC_CLOSE` and `WM_CLOSE`, each sent once
with `SendMessageTimeout`, closed and cancelled all three kinds of window tried: a modal Editor
window (`EditorWindow.ShowModal`, class `UnityContainerWndClass`, no `Buttons`) returned `Cancel`, a
file picker (class `#32770`, no `Buttons`) returned an empty string, and a message box (class
`#32770`, `Buttons` `OK` and `Cancel`) returned `false`. `SendMessageTimeout` returned nonzero for every send, though each window
destroyed itself while closing. The modal Editor window also closed with another
app in front, and the front app did not change; two seconds later `get-dialogs` was empty and status was
`Ready`. All three had `WS_SYSMENU` and no `CS_NOCLOSE`. After the probe had opened the first modal
window and read the main window through `GetSystemMenu(h, FALSE)`, `GetMenuState(SC_CLOSE)` on the
main window answered -1 (no such item) and did not recover. A `#32770` with an editable text box was
not measured on Windows.

On Windows 11 with Unity 6000.3.18f1, the real "Missing Signature" dialog listed empty `Buttons`.
`uloop launch` returned `BLOCKED_BY_DIALOG` in 5.8 seconds, and the first of its `NextActions`
offered `--close-window`. `--close-window`, sent with another app in front, returned `ClosedWindow:
true` in 1.8 seconds, and the front app did not change. Two seconds later `get-dialogs` was empty and
status was `Ready`, and `uloop launch` run again returned `Ready` with `AlreadyRunning: true`. The
Package Manager window did not open. In the same run, uloop's Setup window (`ShowUtility`) was in
front of "Missing Signature" in the Z order after `uloop launch`, and was disabled while the dialog
was open; the listing took "Missing Signature", `--close-window` closed it, and the Setup window
stayed. The package that had been added stayed in `Packages/manifest.json` after the close, as it did
on macOS with Unity 6000.3.27f2: closing the dialog only dismisses it and does not undo the addition.

On Windows 11 with Unity 2022.3.62f3, nested modal windows (the harness's `OpenNestedModals`) both had
the disabled main window as their owner, and both were enabled. The inner window was in front of the
outer one in the Z order. `get-dialogs` listed the inner window and then the outer one, and
`--close-window` closed the inner window first and the outer one next; the log also showed the inner
window closing before the outer one.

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
- Bring Unity to the front before reading: rejected. Measurements 6 and 8 show that another app
  comes back to the front within seconds, and reading failed even right after bringing Unity forward.
- Raise the time limit: rejected. With Unity not in front one System Events request took 0.6 to 3.0
  seconds and a read needs ten or more of them, and `uloop status` would answer that much later.
- Press through a System Events `whose` specifier matched by subrole and title: rejected. It was the
  first implementation; reading through System Events ran past the 5-second limit (measurement 6).
- Allow `--close-window` on a dialog that lists buttons: rejected. What closing chooses differs by
  system (a Windows message box answers a close as its cancel button; a macOS alert has no close
  button), so the agent could not know which answer it gave.

- Send `WM_CLOSE` on Windows: not chosen. It made no difference in the probe, but a click on the
  close button sends `WM_SYSCOMMAND` with `SC_CLOSE`, so that is the message that does what the ×
  does.
- Read the close button through `GetSystemMenu` and `GetMenuState` on Windows: rejected. Reading
  through `GetSystemMenu(h, FALSE)` makes a copy of the window's system menu, so the read itself
  changes the window. During the probe the main window's `SC_CLOSE` item went missing and did not come
  back; whether that copy or Unity caused it was not established, and the read-only alternative
  avoids the question.

## Consequences

- An agent can get past a modal Editor window without readable buttons where cancelling fits, without
  asking the user.
- Closing is a cancel in the dialogs measured, not in every dialog. The guidance therefore asks the
  agent to check that cancelling fits and loses no work before closing.
- On Windows a file picker and a dialog with a text box are expected to close as their Cancel button
  would. That was measured for a file picker; for a dialog with a text box it is the documented
  behavior of a standard dialog (`DefDlgProc` turns `WM_CLOSE` into `IDCANCEL`), not a measurement,
  and a dialog with its own close handler may do something else.

## Revisit When

- Unity exposes UI Toolkit buttons to macOS Accessibility or to Windows UI Automation, so their labels
  can be read: prefer `--label` and reduce the `--close-window` guidance.
- A modal window is found where closing confirms instead of cancelling: name that window in the
  guidance and the documentation, and ask the user before closing it.
- A macOS release stops exposing the AX functions to JXA's ObjC bridge (`ObjC.import("ApplicationServices")`):
  read and press through a small native helper instead.
- A Unity modal window on Windows whose close button works but that `GetTitleBarInfo` reports as
  unavailable or invisible, or the reverse.
