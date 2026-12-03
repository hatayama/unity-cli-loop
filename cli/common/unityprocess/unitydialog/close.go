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

// accessibilityCloseScript finds the first modal dialog window of the given process, reads it the
// way accessibilityPressScript does, and clicks its window's close button only when the dialog
// lists no named button. It prints what it read before the click as JSON.
// Why the click goes through a specifier rebuilt from the subrole and the title, never through the
// reading loop's window: a specifier is resolved again at the moment of the click, and once the
// dialog has closed, the index the loop read points at the main window, whose first button is also
// a close button; clicking through it closed the main window's specifier in a real Editor. A
// specifier that asks for an AXDialog with the dialog's title cannot resolve to the main window,
// which is an AXStandardWindow.
// Why each candidate's AXModal is checked again: a non-modal utility window
// (EditorWindow.ShowUtility) is also an AXDialog and can carry the same title; the click must reach
// the same kind of window the reading chose.
// Why only errors -1719 (invalid index) and -1728 (can't get object) count as nothing clicked: they
// are what resolving a specifier that matches no window or button throws, before any click. Any
// other error may come after the click reached the window, so the caller cannot know it is safe to
// try again.
// Why a dialog with named buttons is refused: what closing its window chooses differs by operating
// system and dialog kind, so the agent should pick one of the buttons it can read instead.
// Known limit: a different AXDialog with the same title that replaces the dialog between the AXModal
// check and the click cannot be told apart, the same kind of limit accessibilityPressScript has.
const accessibilityCloseScript = `function run(argv){const pid=parseInt(argv[0],10);const se=Application("System Events");const ps=se.processes.whose({unixId:pid});if(ps.length===0){return JSON.stringify({processFound:false});}const p=ps[0];for(let i=0;i<p.windows.length;i++){const w=p.windows[i];if(w.subrole()!=="AXDialog"){continue;}let modal=false;try{modal=w.attributes.byName("AXModal").value()===true;}catch(e){}if(!modal){continue;}const seen={processFound:true,dialogFound:true,closed:false,refusal:"",closeTargetGone:false,windowTitle:w.title(),texts:w.staticTexts.value(),buttons:w.buttons.name()};const named=seen.buttons.some(function(b){return !!b;});if(!seen.windowTitle&&!named){continue;}if(named){seen.refusal="hasButtons";return JSON.stringify(seen);}let closeEnabled=null;for(let j=0;j<w.buttons.length;j++){const b=w.buttons[j];if(b.subrole()==="AXCloseButton"){closeEnabled=b.enabled()===true;break;}}if(closeEnabled===null){seen.refusal="noCloseButton";return JSON.stringify(seen);}if(!closeEnabled){seen.refusal="closeButtonDisabled";return JSON.stringify(seen);}const cands=p.windows.whose({_and:[{subrole:"AXDialog"},{title:seen.windowTitle}]});try{const n=cands.length;for(let k=0;k<n;k++){const c=cands[k];let cModal=false;try{cModal=c.attributes.byName("AXModal").value()===true;}catch(e){}if(!cModal){continue;}c.buttons.whose({subrole:"AXCloseButton"}).at(0).click();seen.closed=true;return JSON.stringify(seen);}}catch(e){if(e.errorNumber===-1719||e.errorNumber===-1728){seen.closeTargetGone=true;return JSON.stringify(seen);}throw e;}seen.closeTargetGone=true;return JSON.stringify(seen);}return JSON.stringify({processFound:true,dialogFound:false});}`

// CloseWindow clicks the window close button of the frontmost modal dialog of this project's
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
// Why output that breaks the CloseResult contract is an error: a result that is unclear about the
// click must be reported neither as clicked nor as untouched. osascript has run by then, so it is
// not a PressNotStartedError either.
func closeResultFromAccessibilityOutput(output []byte) (CloseResult, error) {
	var raw struct {
		ProcessFound    bool   `json:"processFound"`
		DialogFound     bool   `json:"dialogFound"`
		Closed          bool   `json:"closed"`
		Refusal         string `json:"refusal"`
		CloseTargetGone bool   `json:"closeTargetGone"`
		accessibilityWindow
	}
	if err := json.Unmarshal(output, &raw); err != nil {
		return CloseResult{}, fmt.Errorf("unreadable osascript output: %w", err)
	}
	if !raw.ProcessFound {
		// The script returns before its click when it finds no process, so nothing was clicked.
		return CloseResult{}, PressNotStartedError{
			Err: errors.New("this project's Unity process is not listed by System Events"),
		}
	}
	if !raw.DialogFound {
		return CloseResult{DialogFound: false}, nil
	}
	if raw.CloseTargetGone {
		return CloseResult{}, PressNotStartedError{
			Err: errors.New("the dialog closed before its close button was pressed"),
		}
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
