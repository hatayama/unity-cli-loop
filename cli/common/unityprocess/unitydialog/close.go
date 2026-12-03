package unitydialog

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"strconv"
)

// WindowCloseRefusal says why a close attempt clicked nothing in the dialog it found.
type WindowCloseRefusal int

const (
	// WindowCloseNotRefused means the attempt was not refused; it clicked the close button.
	WindowCloseNotRefused WindowCloseRefusal = iota
	// WindowCloseRefusedHasButtons means the dialog lists named buttons; press one by label.
	WindowCloseRefusedHasButtons
	// WindowCloseRefusedNoCloseButton means the window has no close button.
	WindowCloseRefusedNoCloseButton
	// WindowCloseRefusedCloseButtonDisabled means the close button is disabled.
	WindowCloseRefusedCloseButtonDisabled
)

// CloseResult is what one close attempt saw. Dialog is read before the click.
// Contract: !DialogFound => !Closed && Refusal == WindowCloseNotRefused
//
//	DialogFound && Closed => Refusal == WindowCloseNotRefused
//	DialogFound && !Closed => Refusal != WindowCloseNotRefused
type CloseResult struct {
	DialogFound bool
	Closed      bool
	Refusal     WindowCloseRefusal
	Dialog      Dialog
}

// ErrWindowCloseUnsupported is returned where closing a dialog's window is not implemented yet.
var ErrWindowCloseUnsupported = errors.New("closing a dialog's window is not supported on Windows yet")

// accessibilityCloseScript reads the modal dialogs of the given process through the
// Accessibility API (see accessibilityScriptPrelude), takes the frontmost one, and presses its
// window's close button only when the dialog lists no named button. It prints what it read before
// the press as JSON.
// Why the press goes to the close button element the read returned, never to a window looked up
// again by index or title: an element reference is not resolved again when it is pressed. Once the
// window has closed, pressing it fails with -25202 and reaches no other window, whereas a specifier
// resolved at the press could name the main window, whose first button is also a close button.
// Why only -25202 from the press counts as nothing pressed: it means the element no longer exists.
// Any other failure may come after Unity received the press, so the caller cannot know it is safe
// to try again. Every call before the press only reads, so a failure there pressed nothing.
// Why it skips a window with no title and no named button: Unity's splash screen is such a modal
// AXDialog while a project opens, and closing must reach the real dialog listed after it.
// Why a dialog with named buttons is refused: what closing its window chooses differs by operating
// system and dialog kind, so the agent should pick one of the buttons it can read instead.
const accessibilityCloseScript = accessibilityScriptPrelude + `function run(argv){
  const opened = openApplication(parseInt(argv[0], 10));
  if(!opened.processFound){ return JSON.stringify({accessibilityDenied: !!opened.accessibilityDenied, processFound: false}); }
  let dialogs;
  try{ dialogs = readModalDialogs(opened.app); }
  catch(e){
    if(e.axError === undefined){ throw e; }
    return JSON.stringify({processFound: true, axError: e.axError, axStep: e.axStep});
  }
  const named = function(d){ return d.buttons.some(function(b){ return !!b; }); };
  let front = null;
  for(let i = 0; i < dialogs.length; i++){ if(dialogs[i].windowTitle || named(dialogs[i])){ front = dialogs[i]; break; } }
  if(front === null){ return JSON.stringify({processFound: true, dialogFound: false}); }
  const seen = {processFound: true, dialogFound: true, closed: false, refusal: "", closeTargetGone: false,
                windowTitle: front.windowTitle, texts: front.texts, buttons: front.buttons};
  if(named(front)){ seen.refusal = "hasButtons"; return JSON.stringify(seen); }
  if(front.closeButton === null){ seen.refusal = "noCloseButton"; return JSON.stringify(seen); }
  let enabled;
  try{ enabled = asBoolean(copyAttribute(front.closeButton, "AXEnabled", "the close button")); }
  catch(e){
    if(e.axError === AX_INVALID_ELEMENT){ seen.closeTargetGone = true; return JSON.stringify(seen); }
    if(e.axError === undefined){ throw e; }
    return JSON.stringify({processFound: true, axError: e.axError, axStep: e.axStep});
  }
  if(enabled !== true){ seen.refusal = "closeButtonDisabled"; return JSON.stringify(seen); }
  const code = $.AXUIElementPerformAction(front.closeButton, $("AXPress"));
  if(code === 0){ seen.closed = true; }
  else if(code === AX_INVALID_ELEMENT){ seen.closeTargetGone = true; }
  else{ seen.pressError = code; }
  return JSON.stringify(seen);
}`

// CloseWindow presses the window close button of the frontmost modal dialog of this project's
// Editor when that dialog lists no named button, and returns the dialog as it was before the click.
// A dialog that lists buttons, or whose window has no usable close button, is refused untouched.
func (inspector Inspector) CloseWindow(ctx context.Context, projectRoot string) (CloseResult, error) {
	if !inspector.CanPress() {
		return CloseResult{}, PressNotStartedError{Err: errDialogPressUnsupported}
	}
	// Why before the lookup: Windows must not start a process scan for an action it cannot take.
	if inspector.goos == "windows" {
		return CloseResult{}, ErrWindowCloseUnsupported
	}
	pid, err := inspector.unityPid(ctx, projectRoot)
	if err != nil {
		return CloseResult{}, PressNotStartedError{Err: err}
	}
	closeCtx, cancel := context.WithTimeout(ctx, inspector.timeout)
	defer cancel()
	output, err := inspector.runCommand(
		closeCtx, "osascript", "-l", "JavaScript", "-e", accessibilityCloseScript, strconv.Itoa(pid))
	// Why before err: a stopped command fails with "signal: killed", which hides why it stopped.
	if stopErr := inspector.stoppedLookError(ctx, closeCtx, "osascript did not answer"); stopErr != nil {
		return CloseResult{}, stopErr
	}
	if err != nil {
		return CloseResult{}, fmt.Errorf("osascript could not close the dialog's window: %w", err)
	}
	return closeResultFromAccessibilityOutput(output)
}

// closeResultFromAccessibilityOutput turns the close script's JSON into a result.
// Why a failed read is a PressNotStartedError: the script reports one only before its press.
// Why a failed press and output that breaks the CloseResult contract are plain errors: a result
// that is unclear about the press must be reported neither as pressed nor as untouched.
func closeResultFromAccessibilityOutput(output []byte) (CloseResult, error) {
	var raw struct {
		accessibilityScriptStatus
		DialogFound     bool   `json:"dialogFound"`
		Closed          bool   `json:"closed"`
		Refusal         string `json:"refusal"`
		CloseTargetGone bool   `json:"closeTargetGone"`
		PressError      int    `json:"pressError"`
		accessibilityWindow
	}
	if err := json.Unmarshal(output, &raw); err != nil {
		return CloseResult{}, fmt.Errorf("unreadable osascript output: %w", err)
	}
	if err := raw.readError(); err != nil {
		return CloseResult{}, PressNotStartedError{Err: err}
	}
	if !raw.DialogFound {
		return CloseResult{DialogFound: false}, nil
	}
	if raw.CloseTargetGone {
		return CloseResult{}, PressNotStartedError{
			Err: errors.New("the dialog closed before its close button was pressed"),
		}
	}
	if raw.PressError != 0 {
		return CloseResult{}, fmt.Errorf(
			"pressing the dialog's close button returned AXError %d; the window may have closed anyway", raw.PressError)
	}
	refusal, err := windowCloseRefusalFromScript(raw.Refusal)
	if err != nil {
		return CloseResult{}, err
	}
	if raw.Closed == (refusal != WindowCloseNotRefused) {
		return CloseResult{}, fmt.Errorf(
			"unreadable osascript output: closed=%v with refusal %q", raw.Closed, raw.Refusal)
	}
	return CloseResult{DialogFound: true, Closed: raw.Closed, Refusal: refusal, Dialog: raw.dialog()}, nil
}

// windowCloseRefusalFromScript maps the close script's refusal word to a WindowCloseRefusal.
func windowCloseRefusalFromScript(refusal string) (WindowCloseRefusal, error) {
	switch refusal {
	case "":
		return WindowCloseNotRefused, nil
	case "hasButtons":
		return WindowCloseRefusedHasButtons, nil
	case "noCloseButton":
		return WindowCloseRefusedNoCloseButton, nil
	case "closeButtonDisabled":
		return WindowCloseRefusedCloseButtonDisabled, nil
	default:
		return WindowCloseNotRefused, fmt.Errorf("unreadable osascript output: unknown refusal %q", refusal)
	}
}
