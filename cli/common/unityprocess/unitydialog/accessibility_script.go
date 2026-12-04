package unitydialog

import (
	"errors"
	"fmt"
)

// axErrorAPIDisabled is kAXErrorAPIDisabled: the app that runs the script may not use Accessibility.
const axErrorAPIDisabled = -25211

var errAccessibilityDenied = errors.New(
	"the app that runs uloop is not allowed to use Accessibility; " +
		"allow it in System Settings > Privacy & Security > Accessibility")

var errScreenLocked = errors.New(
	"the screen is locked, and macOS does not let uloop read Unity's windows until it is unlocked")

var errUnityNotAnApplication = errors.New("this project's Unity process is not running as an application")

// accessibilityScriptPrelude is the JXA shared by the macOS dialog scripts: it opens the Unity
// application through the Accessibility API and reads its modal dialog windows, frontmost first.
// Why the AX functions are called directly instead of through System Events: with the Editor not
// in front, one System Events request took 0.6 to 3.0 seconds, so reading a modal Editor window ran
// past the 5-second limit and the dialog could be neither listed nor closed. A direct call took
// about 0.1 seconds there, and a whole read finished within about 1.6 seconds.
// Why AXIsProcessTrusted comes first: without Accessibility every call fails with -25211, and
// macOS does not ask the user for it, so the script reports the missing permission by itself.
// Why the messaging timeout is 1 second: a request Unity does not answer then fails as -25204
// inside the script, which says what it was reading, instead of the whole osascript being stopped
// at the inspector's limit with nothing known about how far it got.
// Why a window whose own attributes fail with -25202 is skipped: that is a window that closed in
// the meantime, which is not open any more. A part of a window that fails with -25202 is a failed
// read instead, because the window it belongs to may still be open.
// Why copyAttributes checks each value: AXUIElementCopyMultipleAttributeValues succeeds as a whole
// and puts an AXError value in place of each attribute it could not read. Treating that as a missing
// attribute would turn a window's unreadable children into a dialog without buttons.
// Why a locked screen and a window whose AXRole is not AXWindow are failed reads: while the screen
// is locked, macOS answers AXWindows with the application element itself, so the read would find no
// dialogs and say so. The role check catches the same substitution for any other cause.
// Why frontmostDialog skips a window with no title and no named button: Unity's splash screen and
// its progress windows are such modal AXDialogs while a project opens, and a real Editor listed its
// compile progress before the Safe Mode prompt; the dialog to act on is the first one after them.
// dialogsFromAccessibilityWindows leaves the same windows out on the Go side.
// A failed read throws an error that carries axError and axStep; the scripts print those so the
// caller can tell a read that failed from a read that found nothing. Element references
// (buttonElements, closeButton) never leave the script.
const accessibilityScriptPrelude = `ObjC.import("ApplicationServices");
ObjC.import("AppKit");
ObjC.import("CoreGraphics");
const AX_INVALID_ELEMENT = -25202;
const AX_ATTRIBUTE_UNSUPPORTED = -25205;
const AX_NO_VALUE = -25212;
const AX_FAILURE = -25200;
const AX_VALUE_AX_ERROR_TYPE = 5; // kAXValueAXErrorType
function axFailure(step, code){ const e = new Error("AXError " + code + " while reading " + step); e.axStep = step; e.axError = code; return e; }
function unreadableWindow(role){ const e = new Error("a window read as " + role); e.unreadableWindowRole = typeof role === "string" ? role : ""; return e; }
function readFailure(e){
  if(e.unreadableWindowRole !== undefined){ return {processFound: true, unreadableWindowRole: e.unreadableWindowRole}; }
  if(e.axError !== undefined){ return {processFound: true, axError: e.axError, axStep: e.axStep}; }
  return null;
}
function notOpened(opened){ return {accessibilityDenied: !!opened.accessibilityDenied, screenLocked: !!opened.screenLocked, processFound: false}; }
function screenIsLocked(){
  const session = $.CGSessionCopyCurrentDictionary();
  if(!session){ return false; }
  const locked = ObjC.castRefToObject(session).objectForKey("CGSSessionScreenIsLocked");
  return ObjC.unwrap(locked) === true;
}
function copyAttribute(element, name, step){
  const ref = Ref();
  const code = $.AXUIElementCopyAttributeValue(element, $(name), ref);
  if(code !== 0){ throw axFailure(step, code); }
  return ObjC.castRefToObject(ref[0]);
}
function copyAttributes(element, names, step){
  const ref = Ref();
  const code = $.AXUIElementCopyMultipleAttributeValues(element, $(names), 0, ref);
  if(code !== 0){ throw axFailure(step, code); }
  const values = ObjC.castRefToObject(ref[0]);
  const out = [];
  for(let i = 0; i < names.length; i++){ out.push(attributeValue(values.objectAtIndex(i), step)); }
  return out;
}
function attributeValue(value, step){
  if($.CFGetTypeID(value) !== $.AXValueGetTypeID() || $.AXValueGetType(value) !== AX_VALUE_AX_ERROR_TYPE){ return value; }
  const code = Ref("i");
  if(!$.AXValueGetValue(value, AX_VALUE_AX_ERROR_TYPE, code)){ throw axFailure(step, AX_FAILURE); }
  if(code[0] === AX_ATTRIBUTE_UNSUPPORTED || code[0] === AX_NO_VALUE){ return null; }
  throw axFailure(step, code[0]);
}
function asString(value){ if(value === null){ return null; } const v = ObjC.unwrap(value); return typeof v === "string" ? v : null; }
function asBoolean(value){ if(value === null){ return null; } const v = ObjC.unwrap(value); return typeof v === "boolean" ? v : null; }
function isElement(value){ return value !== null && $.CFGetTypeID(value) === $.AXUIElementGetTypeID(); }
function isArray(value){ return value !== null && $.CFGetTypeID(value) === $.CFArrayGetTypeID(); }
function openApplication(pid){
  if(!$.AXIsProcessTrusted()){ return {accessibilityDenied: true, processFound: false}; }
  if(screenIsLocked()){ return {screenLocked: true, processFound: false}; }
  if($.NSRunningApplication.runningApplicationWithProcessIdentifier(pid).isNil()){ return {processFound: false}; }
  $.AXUIElementSetMessagingTimeout($.AXUIElementCreateSystemWide(), 1.0);
  return {processFound: true, app: $.AXUIElementCreateApplication(pid)};
}
function readModalDialogs(app){
  const windows = copyAttribute(app, "AXWindows", "windows");
  const dialogs = [];
  for(let i = 0; i < windows.count; i++){
    const dialog = readModalDialog(windows.objectAtIndex(i));
    if(dialog){ dialog.windowIndex = i; dialogs.push(dialog); }
  }
  return dialogs;
}
function readModalDialog(window){
  let w;
  try{ w = copyAttributes(window, ["AXRole", "AXSubrole", "AXModal", "AXTitle", "AXChildren", "AXCloseButton"], "a window"); }
  catch(e){
    if(e.axError === AX_INVALID_ELEMENT){ return null; }
    throw e;
  }
  if(asString(w[0]) !== "AXWindow"){ throw unreadableWindow(asString(w[0])); }
  const v = w.slice(1);
  if(asString(v[0]) !== "AXDialog" || asBoolean(v[1]) !== true){ return null; }
  const texts = [], buttons = [], buttonElements = [];
  if(isArray(v[3])){
    for(let k = 0; k < v[3].count; k++){
      const kid = v[3].objectAtIndex(k);
      const c = copyAttributes(kid, ["AXRole", "AXTitle", "AXValue"], "a dialog's contents");
      const role = asString(c[0]);
      if(role === "AXStaticText"){ texts.push(asString(c[2])); }
      if(role === "AXButton"){ buttons.push(asString(c[1])); buttonElements.push(kid); }
    }
  }
  return {windowTitle: asString(v[2]), texts: texts, buttons: buttons, buttonElements: buttonElements,
          closeButton: isElement(v[4]) ? v[4] : null};
}
function titleOfWindowAt(app, index){
  const windows = copyAttribute(app, "AXWindows", "windows");
  if(index >= windows.count){ return ""; }
  return asString(copyAttributes(windows.objectAtIndex(index), ["AXTitle"], "the front window")[0]) || "";
}
function hasNamedButton(dialog){ return dialog.buttons.some(function(b){ return !!b; }); }
function frontmostDialog(dialogs){
  for(let i = 0; i < dialogs.length; i++){ if(dialogs[i].windowTitle || hasNamedButton(dialogs[i])){ return dialogs[i]; } }
  return null;
}
function dialogsForOutput(dialogs){
  return dialogs.map(function(d){ return {windowTitle: d.windowTitle, texts: d.texts, buttons: d.buttons}; });
}
`

// accessibilityScriptStatus is what every script built on accessibilityScriptPrelude prints about
// whether it could read Unity at all.
type accessibilityScriptStatus struct {
	AccessibilityDenied bool `json:"accessibilityDenied"`
	ScreenLocked        bool `json:"screenLocked"`
	// UnreadableWindowRole is a pointer so that an empty role is still reported.
	UnreadableWindowRole *string `json:"unreadableWindowRole"`
	ProcessFound         bool    `json:"processFound"`
	AXError              int     `json:"axError"`
	AXStep               string  `json:"axStep"`
}

// readError says why the script could not read Unity's dialogs, or nil when it could. Every case
// it reports happened before anything was pressed.
func (status accessibilityScriptStatus) readError() error {
	if status.AccessibilityDenied || status.AXError == axErrorAPIDisabled {
		return errAccessibilityDenied
	}
	if status.ScreenLocked {
		return errScreenLocked
	}
	if status.UnreadableWindowRole != nil {
		return fmt.Errorf("accessibility returned something other than a window for Unity's windows "+
			"(role %q), so its dialogs cannot be read", *status.UnreadableWindowRole)
	}
	if !status.ProcessFound {
		return errUnityNotAnApplication
	}
	if status.AXError != 0 {
		return fmt.Errorf("no answer from Unity to an accessibility request: AXError %d while reading %s",
			status.AXError, status.AXStep)
	}
	return nil
}
