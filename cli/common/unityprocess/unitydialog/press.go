package unitydialog

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"strconv"
)

var errDialogPressUnsupported = errors.New("pressing a dialog button is supported only on macOS and Windows")

// PressResult is what one press attempt saw. DialogFound is false when no modal dialog was
// open; Pressed is false when Dialog has no button with the label. Dialog is read before the press.
type PressResult struct {
	DialogFound bool
	Pressed     bool
	Dialog      Dialog
}

// PressNotStartedError is a press that failed before anything reached the dialog: before
// osascript started on macOS, before the click was sent on Windows. No click can have happened,
// so pressing again is safe.
type PressNotStartedError struct {
	Err error
}

func (err PressNotStartedError) Error() string {
	return err.Err.Error()
}

func (err PressNotStartedError) Unwrap() error {
	return err.Err
}

// accessibilityPressScript reads the modal dialogs of the given process through the
// Accessibility API (see accessibilityScriptPrelude), presses the button whose title equals the
// label exactly in the frontmost one, and prints what it read as JSON.
// Why it returns what it read before the press: once the dialog closes, it cannot be read again.
// Why the reading and the press are one script, and why it presses the button element the read
// returned: an element reference is not resolved again when it is pressed, so a dialog that closed
// in between fails the press with -25202 instead of turning it into a press of another window's
// button. Only -25202 counts as nothing pressed; any other failure may come after Unity received the
// press. Every call before the press only reads, so a failure there pressed nothing.
const accessibilityPressScript = accessibilityScriptPrelude + `function run(argv){
  const label = argv[1];
  const opened = openApplication(parseInt(argv[0], 10));
  if(!opened.processFound){ return JSON.stringify({accessibilityDenied: !!opened.accessibilityDenied, processFound: false}); }
  let dialogs;
  try{ dialogs = readModalDialogs(opened.app); }
  catch(e){
    if(e.axError === undefined){ throw e; }
    return JSON.stringify({processFound: true, axError: e.axError, axStep: e.axStep});
  }
  const front = frontmostDialog(dialogs);
  if(front === null){ return JSON.stringify({processFound: true, dialogFound: false}); }
  const seen = {processFound: true, dialogFound: true, pressed: false, pressTargetGone: false,
                windowTitle: front.windowTitle, texts: front.texts, buttons: front.buttons};
  const idx = front.buttons.indexOf(label);
  if(idx < 0){ return JSON.stringify(seen); }
  const code = $.AXUIElementPerformAction(front.buttonElements[idx], $("AXPress"));
  if(code === 0){ seen.pressed = true; }
  else if(code === AX_INVALID_ELEMENT){ seen.pressTargetGone = true; }
  else{ seen.pressError = code; }
  return JSON.stringify(seen);
}`

// canPress reports whether press works on this operating system.
func (inspector Inspector) CanPress() bool {
	return inspector.goos == "darwin" || inspector.goos == "windows"
}

// Press presses the button labeled exactly label in the frontmost modal dialog of this project's
// Editor, and returns that dialog as it was before the press.
func (inspector Inspector) Press(ctx context.Context, projectRoot string, label string) (PressResult, error) {
	if !inspector.CanPress() {
		return PressResult{}, PressNotStartedError{Err: errDialogPressUnsupported}
	}
	pid, err := inspector.unityPid(ctx, projectRoot)
	if err != nil {
		return PressResult{}, PressNotStartedError{Err: err}
	}
	if inspector.goos == "windows" {
		return inspector.pressWin32Button(ctx, pid, label)
	}
	pressCtx, cancel := context.WithTimeout(ctx, inspector.timeout)
	defer cancel()
	output, err := inspector.runCommand(
		pressCtx, "osascript", "-l", "JavaScript", "-e", accessibilityPressScript, strconv.Itoa(pid), label)
	// Why before err: a stopped command fails with "signal: killed", which hides why it stopped.
	if stopErr := inspector.stoppedLookError(ctx, pressCtx, "osascript did not answer"); stopErr != nil {
		return PressResult{}, stopErr
	}
	if err != nil {
		return PressResult{}, fmt.Errorf("osascript could not press the button: %w", err)
	}
	return pressResultFromAccessibilityOutput(output)
}

// pressResultFromAccessibilityOutput turns the press script's JSON into a result.
// Why a failed read and a button gone before the press are PressNotStartedErrors: the script
// reports them only when nothing was pressed. A failed press is a plain error, because Unity may
// have received it.
func pressResultFromAccessibilityOutput(output []byte) (PressResult, error) {
	var raw struct {
		accessibilityScriptStatus
		DialogFound     bool `json:"dialogFound"`
		Pressed         bool `json:"pressed"`
		PressTargetGone bool `json:"pressTargetGone"`
		PressError      int  `json:"pressError"`
		accessibilityWindow
	}
	if err := json.Unmarshal(output, &raw); err != nil {
		return PressResult{}, fmt.Errorf("unreadable osascript output: %w", err)
	}
	if err := raw.readError(); err != nil {
		return PressResult{}, PressNotStartedError{Err: err}
	}
	if !raw.DialogFound {
		return PressResult{DialogFound: false}, nil
	}
	if raw.PressTargetGone {
		return PressResult{}, PressNotStartedError{Err: errors.New("the dialog closed before its button was pressed")}
	}
	if raw.PressError != 0 {
		return PressResult{}, fmt.Errorf(
			"pressing the dialog's button returned AXError %d; the dialog may have been answered anyway", raw.PressError)
	}
	return PressResult{DialogFound: true, Pressed: raw.Pressed, Dialog: raw.dialog()}, nil
}
