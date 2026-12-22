# uloop get-dialogs / uloop press-dialog-button

`uloop get-dialogs` lists the modal dialogs that block the Unity Editor for this project. `uloop press-dialog-button` presses a button in the frontmost one, or, with `--close-window`, presses the close button of its window when it lists no `Buttons`. Both talk to the operating system, not to Unity's uloop server, so they work while a dialog holds Unity's main thread.

## When to Use

- `uloop status` reports `BlockedByDialog` and its `NextActions` point at `uloop press-dialog-button`.
- A command you sent opened a dialog (for example a save prompt) and you know which button the user's request calls for.

## Usage

```bash
uloop get-dialogs
uloop press-dialog-button --label "<button>"
uloop press-dialog-button --close-window
uloop get-dialogs --project-path <path>
```

`get-dialogs` takes no options. `press-dialog-button` needs exactly one of `--label` and `--close-window`, given once. `--label` takes the button label exactly as listed in `Buttons`: same case, same spaces, and presses that button in the frontmost modal dialog. `--close-window` takes no value; it presses the close button of the frontmost modal dialog's window, and only when that dialog lists no `Buttons`.

## Output

`get-dialogs` exits 0 and returns JSON with:

- `Success`: `true`
- `Dialogs`: each open modal dialog's `Title`, `Message`, and `Buttons`, frontmost first; an empty array when none is open

On Windows, `Buttons` are in the order they are drawn, left to right. Choose a button by its label, never by its position: the order is not the same on every system.

`press-dialog-button` presses the button and then looks again, up to 5 times, until the pressed dialog is gone:

- The dialog is gone: exit 0, with `NextDialogs` when another dialog is open.
- A look failed or was interrupted: exit 0 without `NextDialogs`, because the press already happened. Run `uloop get-dialogs` when you need to know what is open now.
- The dialog is still open after every look: exit 1 with `DIALOG_ANSWER_FAILED`, even though the button was pressed.

uloop treats the dialog as still open while the frontmost dialog has the same `Title`, `Message`, and `Buttons` it read before the press. So a new dialog that looks exactly the same as the pressed one ends in `DIALOG_ANSWER_FAILED`, and the same dialog that stays open with different content counts as closed and exits 0. In either case, run `uloop get-dialogs` to see what is open now.

On exit 0 it returns JSON with:

- `Success`: `true`
- `Pressed`: the label that was pressed
- `Title`, `Message`, `Buttons`: the dialog that was pressed, as read just before the press
- `NextDialogs`: every modal dialog open after the press, frontmost first, if any (the first one is what `press-dialog-button` presses next)

`press-dialog-button --close-window` looks again after the click by the same rules, and on exit 0 it returns JSON with:

- `Success`: `true`
- `ClosedWindow`: `true`
- `Title`, `Message`, `Buttons`: the dialog whose window was closed, as read just before the click (`Buttons` is empty)
- `NextDialogs`: every modal dialog open after the click, frontmost first, if any; left out when the look after the click failed or was interrupted

## Errors

Errors of `get-dialogs` and `press-dialog-button` go to stderr, nothing goes to stdout, and they exit 1. `BLOCKED_BY_DIALOG` comes from the command that a dialog blocked instead: it goes to stderr and exits 1, and when a first `uloop hot-reload` apply had already answered, that answer is on stdout.

| ErrorCode | Meaning | What to do |
|-----------|---------|------------|
| `DIALOG_NOT_OPEN` | `press-dialog-button` found no modal dialog | Run `uloop status` to see what Unity is doing |
| `DIALOG_HAS_BUTTONS` | `--close-window` was used on a dialog that lists buttons; nothing was pressed. `Details.Buttons` lists the labels | Press one of `Details.Buttons` with `uloop press-dialog-button --label`, spelled exactly |
| `DIALOG_BUTTON_NOT_FOUND` | The frontmost dialog has no button with that label; `Details.Buttons` lists the labels it has | Run `uloop press-dialog-button --label` again with one of those labels, spelled exactly |
| `DIALOG_NOT_ANSWERABLE` | uloop cannot look or press on this system, `--label` was used on a dialog with no button labels uloop can read, or with `--close-window`, the window has no close button, it is disabled, or (macOS) another Unity window is in front of the dialog | For a dialog without `Buttons`, follow `NextActions` (`--close-window` where it fits); otherwise ask the user to answer the dialog in Unity |
| `DIALOG_CHECK_FAILED` | Listing failed, for example because Unity's process was not found or the operating system did not let uloop read its windows; `Message` says why | Follow `NextActions` |
| `DIALOG_ANSWER_FAILED` | The press failed or timed out, or the dialog was still open after the press | Run `uloop get-dialogs` to see whether the dialog is still open before pressing again; if it stays open, ask the user |
| `BLOCKED_BY_DIALOG` | A modal dialog holds Unity's main thread, and uloop stopped waiting. The Message tells which case: `was not run` (nothing ran; it comes back at once when uloop found the dialog before sending the command, within seconds (about 3 on macOS) when uloop finds it while the command waits, and after about 30 seconds otherwise, as with an older package or Linux before Unity 6000.7; on macOS and Windows, a dialog Unity shows while it starts, before the uloop server is up, is reported in this form after about 5 seconds), `had already started` (`compile`, and `run-tests` that compiles first, answer this within seconds on macOS and Windows, or with Unity 6000.7 or later; another command whose own code was running when the dialog opened, such as an `execute-dynamic-code` snippet that opened it, answers about 3 seconds after it opened there (up to about 10 more when the command's own work had already held the main thread before it opened), and, there too, after about 40 seconds with an older package; the command goes on in Unity once the dialog is closed, or, while uloop waited for its response, may still finish there), or neither when uloop cannot tell. `uloop hot-reload` stops with a Message that says `nothing was applied` instead, and nothing ran. `uloop launch` and the wait of `uloop execute-dynamic-code` for its domain reload also stop with it, after about 5 seconds without readiness (launch on macOS and Windows only; the reload wait there too, and on any system with Unity 6000.7 or later, whose Editor reports its own dialogs): launch's Message says `the Editor keeps running`, and its last step is to run `uloop launch` again; execute-dynamic-code's says neither, and the snippet may have run | Read `Details.Dialogs` and follow `NextActions`: answer the dialog, then take the last step. Run a command that had already started again only where that step says so, and check `SafeToRetry` first |

`BLOCKED_BY_DIALOG` carries `Details.CommandNotRun: true` in the `was not run` form and in the pause-point case below, where the command is known not to have run; the key is absent otherwise, including when uloop cannot tell. `uloop hot-reload`'s `nothing was applied` stop does not carry it either: read its Message instead.

A pause-point wait (`await-pause-point`, or `enable-pause-point --await`) that a dialog stops leaves the marker armed and puts its id in `Details.PausePointId`. When its `--trigger` command was not run, its Message says `its --trigger command was not run`, `Details.CommandNotRun` is `true`, `SafeToRetry` is `true`, and its last step is to run `uloop await-pause-point` again with the same `--trigger`; it comes back within seconds of the trigger finding the dialog, or of Unity confirming the trigger did not start once the wait's own look reports the dialog. When the wait found the dialog before it sent its `--trigger`, usually because the dialog was already open, its Message says `its --trigger command was not sent` instead, with the same `CommandNotRun`, `SafeToRetry`, and last step (naming `--resume-play` too when it was given); a `--resume-play`-only wait says `--resume-play did not resume PlayMode` and asks for the same `--resume-play`. Otherwise its last step is to check `uloop pause-point-status` and wait again without `--trigger`: a trigger it had then started or may have, and leaving it out keeps it from being sent twice.

`DIALOG_ANSWER_FAILED` has `SafeToRetry: false` once the press was attempted: it may have landed, and pressing the same label again could press a button of the dialog that opened next. It has `SafeToRetry: true` only when the press failed before anything was clicked (for example, Unity's process was not found).

## What It Can Press

- Message boxes whose button labels uloop can read, such as `EditorUtility.DisplayDialog` prompts and the prompts Unity shows while it starts. On Windows this includes one hidden because Unity's window was minimized after it opened.
- Not the buttons of modal Editor windows (drawn with UI Toolkit or IMGUI), such as Package Manager's "Missing Signature": the operating system cannot read them, so `Buttons` is empty and `--label` returns `DIALOG_NOT_ANSWERABLE`. `press-dialog-button --close-window` presses the window's close button instead. That is what the window's × does, and it usually cancels the dialog.
- Not file pickers, or (Windows) dialogs with an editable text box, shown or hidden: `Buttons` is empty for them too. On macOS a file picker has no usable close button, so `--close-window` returns `DIALOG_NOT_ANSWERABLE`; ask the user to answer it. On Windows a file picker or a dialog with a text box has a close button, and `--close-window` usually closes it as its Cancel button would; that was measured for a file picker, not for a dialog with a text box.
- Not a dialog with another Unity window in front of it (macOS), such as a modal window opened over a modal window: only the window behind is listed, and `--close-window` presses nothing and returns `DIALOG_NOT_ANSWERABLE` naming the window in front; ask the user to answer it in Unity.
- Not a button the dialog has disabled (Windows): it is listed in `Buttons`, but `press-dialog-button` presses nothing and returns `DIALOG_ANSWER_FAILED` with `SafeToRetry: true`.

## Before Pressing

Press a button only when it clearly fits what the user asked for. Ask the user first when no button clearly fits, or when the choice would discard work (such as `Don't Save` or `Discard`).

`--close-window` usually cancels the dialog, but not in every dialog. Use it only when cancelling fits what the user asked for and loses no work; when that is not clear, or the dialog may do something else when closed, show the user the dialog's `Title` and ask them to answer it in Unity.

## Supported Systems

- Listing and pressing: macOS and Windows.
- Closing a window with `--close-window`: macOS and Windows.
- On macOS, both need Accessibility access for the app that runs uloop (System Settings > Privacy & Security > Accessibility); macOS does not ask for it, so allow it there before the first use. On Windows, neither needs a permission.
- Not while the macOS screen is locked: macOS does not let uloop read other apps' windows then, so `get-dialogs` returns `DIALOG_CHECK_FAILED` and says the screen is locked. Unlock it, or ask the user to.
- Not a Unity Editor started as administrator on Windows while uloop runs as a standard user: uloop cannot tell which project that Editor has open, so `get-dialogs` returns `DIALOG_CHECK_FAILED` and `press-dialog-button` returns `DIALOG_ANSWER_FAILED` with `SafeToRetry: true`. Nothing is pressed; ask the user to answer the dialog.

## How uloop status finds a dialog

Unity 6000.7 or later reports message boxes and modal Editor windows itself, on every OS. uloop also looks in Unity's windows, so it finds dialogs in older Editors and startup prompts: on Windows as soon as an answer that would say `Ready`, `Compiling`, or `ImportingAssets` shows a main thread that has not run for 0.3 seconds; on macOS when the main thread has not run for 1 second or more and still has not when asked again; on both when it has not run for 5 seconds or more while a command runs, or when Unity runs without its server. On Linux it does not look: with an Editor older than 6000.7, or before the package has loaded, such a dialog shows as `Busy`, `MainThreadBlocked`, or `ServerUnavailable`.

On macOS that look needs Accessibility access for the app that runs uloop; on Windows it needs no permission. When it fails, the state is unchanged and, once the main thread has not run for 5 seconds or more, `DialogCheckError` says why; a dialog may still be open.
