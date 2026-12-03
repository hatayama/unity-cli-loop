#!/bin/sh
set -u
# Regression harness for uloop press-dialog-button --close-window. A modal Editor
# window whose buttons are UI Toolkit elements lists no Buttons, and closing its
# window must cancel it even while Unity is not the frontmost app. With no dialog
# open, --close-window must press nothing (the main window survives). A message
# box that lists buttons must be refused and stay open for --label. A modal window with another
# modal window opened over it must not be closed while the inner one is in front.
# See docs/regression-harness.md.
#
# Usage: sh scripts/regression-harness-modal-window-close.sh [--project-path <path>]
#
# Prerequisites:
#   - Unity Editor must already be running for this project and Ready
#   - dist/<platform>/uloop must be built (this checkout's development binary)
#   - jq must be installed
#   - macOS: the app that runs this script needs Accessibility access

PROJECT_PATH=""
if [ "$#" -eq 0 ]; then
    :
elif [ "$#" -eq 2 ] && [ "$1" = "--project-path" ] && [ -n "$2" ]; then
    PROJECT_PATH="$2"
else
    printf '%s\n' "Usage: $0 [--project-path <path>]" >&2
    exit 2
fi

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
REPO_ROOT=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
# Why macOS only: --close-window is implemented for macOS; Windows is covered separately.
case "$(uname -s)" in
    Darwin)
        case "$(uname -m)" in
            arm64) ULOOP_BIN="$REPO_ROOT/dist/darwin-arm64/uloop" ;;
            *) ULOOP_BIN="$REPO_ROOT/dist/darwin-amd64/uloop" ;;
        esac
        ;;
    *)
        printf '%s\n' "Unsupported platform: $(uname -s)" >&2
        exit 2
        ;;
esac

if [ ! -x "$ULOOP_BIN" ]; then
    printf '%s\n' "uloop binary not found or not executable: $ULOOP_BIN" >&2
    printf '%s\n' "Build with scripts/build-go-cli.sh first." >&2
    exit 2
fi

if ! command -v jq >/dev/null 2>&1; then
    printf '%s\n' "jq is required." >&2
    exit 2
fi

if [ -n "$PROJECT_PATH" ]; then
    if ! PROJECT_ROOT=$(CDPATH= cd -- "$PROJECT_PATH" && pwd); then
        printf '%s\n' "Project path not found: $PROJECT_PATH" >&2
        exit 2
    fi
else
    PROJECT_ROOT="$REPO_ROOT"
fi

PROBE="io.github.hatayama.UnityCliLoop.RegressionHarness.ModalWindowCloseProbe"
MODAL_TITLE="uloop Harness Modal"
MESSAGE_BOX_TITLE="uloop Harness Message Box"
NESTED_OUTER_TITLE="uloop Harness Outer Modal"
NESTED_INNER_TITLE="uloop Harness Inner Modal"
OUT_FILE="$(mktemp)"
ERR_FILE="$(mktemp)"
# OPEN_DIALOG names the dialog a failed or interrupted run must close before it exits:
# "modal" for Case A's window, "message-box" for Case C's, "nested" for Case D's outer window,
# empty when none is open.
OPEN_DIALOG=""

run_uloop() {
    "$ULOOP_BIN" "$@" --project-path "$PROJECT_ROOT"
}

# cleanup closes a dialog this run left open, so a failure does not leave Unity blocked.
# Why it never exits: it runs from the EXIT trap, where an exit would replace the code that fail
# or the signal traps chose.
cleanup() {
    close_left_dialog
    rm -f "$OUT_FILE" "$ERR_FILE"
}

# close_left_dialog closes or cancels the dialog named by OPEN_DIALOG.
# Why it reads the dialogs first: a dialog this run did not open, such as one the user opened,
# must not be closed or answered. When the frontmost dialog is another one, or the dialogs cannot
# be read, it presses nothing and says so.
close_left_dialog() {
    case "$OPEN_DIALOG" in
        modal) expected_title="$MODAL_TITLE" ;;
        message-box) expected_title="$MESSAGE_BOX_TITLE" ;;
        nested) expected_title="$NESTED_OUTER_TITLE" ;;
        *) expected_title="" ;;
    esac
    OPEN_DIALOG=""
    if [ -z "$expected_title" ]; then
        return 0
    fi
    dialogs_json="$(run_uloop get-dialogs 2>/dev/null)"
    dialogs_exit=$?
    if [ "$dialogs_exit" -ne 0 ]; then
        printf '%s\n' "cleanup: could not read Unity's dialogs; pressed nothing; close '$expected_title' in Unity if it is still open." >&2
        return 0
    fi
    if [ "$(printf '%s' "$dialogs_json" | jq -r '.Dialogs | length' 2>/dev/null)" = "0" ]; then
        return 0
    fi
    front_title="$(printf '%s' "$dialogs_json" | jq -r '.Dialogs[0].Title // empty' 2>/dev/null)"
    if [ "$front_title" != "$expected_title" ]; then
        printf '%s\n' "cleanup: the frontmost dialog is '$front_title', not '$expected_title'; pressed nothing." >&2
        return 0
    fi
    if [ "$expected_title" = "$MESSAGE_BOX_TITLE" ]; then
        run_uloop press-dialog-button --label Cancel > /dev/null 2>&1 || true
        return 0
    fi
    if ! close_when_in_front "$expected_title" > /dev/null 2>&1; then
        printf '%s\n' "cleanup: could not close '$expected_title'; close it in Unity if it is still open." >&2
    fi
}

trap cleanup EXIT
trap 'cleanup; exit 130' INT
trap 'cleanup; exit 143' TERM
trap 'cleanup; exit 129' HUP

log() {
    printf "\033[36m[modal-window-close]\033[0m %s\n" "$1"
}

fail() {
    printf '%s\n' "FAIL: $1" >&2
    if [ -s "$OUT_FILE" ]; then
        printf '%s\n' "stdout:" >&2
        cat "$OUT_FILE" >&2
    fi
    if [ -s "$ERR_FILE" ]; then
        printf '%s\n' "stderr:" >&2
        cat "$ERR_FILE" >&2
    fi
    exit 1
}

# run_capture runs a uloop command with its stdout and stderr in OUT_FILE and ERR_FILE, and leaves
# its exit code in LAST_EXIT.
run_capture() {
    run_uloop "$@" > "$OUT_FILE" 2> "$ERR_FILE"
    LAST_EXIT=$?
}

# wait_ready waits up to 30 seconds for uloop status to say Ready.
wait_ready() {
    attempt=0
    while [ "$attempt" -lt 30 ]; do
        if [ "$(run_uloop status 2>/dev/null | jq -r '.State // empty')" = "Ready" ]; then
            return 0
        fi
        attempt=$((attempt + 1))
        sleep 1
    done
    fail "Unity did not become Ready within 30 seconds."
}

# expect_blocked_by_dialog runs a snippet that opens a dialog and expects uloop to stop at the
# dialog titled $2.
# Why the title is checked: a dialog this run did not open could hold Unity instead, and the cases
# and the cleanup would then act on it.
expect_blocked_by_dialog() {
    run_capture execute-dynamic-code --code "$1"
    if [ "$LAST_EXIT" -eq 0 ]; then
        fail "execute-dynamic-code returned while the dialog should hold the main thread."
    fi
    code="$(jq -r '.Error.ErrorCode // empty' "$ERR_FILE" 2>/dev/null)"
    if [ "$code" != "BLOCKED_BY_DIALOG" ]; then
        fail "execute-dynamic-code failed with '$code', want BLOCKED_BY_DIALOG."
    fi
    blocking_title="$(jq -r '.Error.Details.Dialogs[0].Title // empty' "$ERR_FILE" 2>/dev/null)"
    if [ "$blocking_title" != "$2" ]; then
        fail "execute-dynamic-code was blocked by '$blocking_title', want '$2'."
    fi
}

# leave_front puts another app in front, the condition --close-window first failed under.
leave_front() {
    if ! open -a Finder; then
        fail "could not put another app in front of Unity."
    fi
    sleep 1
}

# close_when_in_front closes the modal window titled $1 with --close-window, trying again every
# 2 seconds for up to 40 seconds while another Unity window is in front of it. Case D's inner window
# closes itself after 15 seconds.
# Why the dialogs are read before every attempt: the window may have been closed during the wait
# and another one opened, which must not be closed.
close_when_in_front() {
    attempt=0
    while [ "$attempt" -lt 20 ]; do
        run_capture get-dialogs
        if [ "$LAST_EXIT" -ne 0 ] || [ "$(jq -r '.Dialogs[0].Title // empty' "$OUT_FILE")" != "$1" ]; then
            return 1
        fi
        run_capture press-dialog-button --close-window
        if [ "$LAST_EXIT" -eq 0 ]; then
            [ "$(jq -r '.ClosedWindow' "$OUT_FILE")" = "true" ] && [ "$(jq -r '.Title' "$OUT_FILE")" = "$1" ]
            return
        fi
        if [ "$(jq -r '.Error.ErrorCode // empty' "$ERR_FILE")" != "DIALOG_NOT_ANSWERABLE" ]; then
            return 1
        fi
        attempt=$((attempt + 1))
        sleep 2
    done
    return 1
}

expect_log() {
    run_capture get-logs
    if ! grep -q "$1" "$OUT_FILE"; then
        fail "get-logs does not contain '$1'."
    fi
}

log "Preflight..."
# Why the lock check: while the screen is locked macOS does not let Accessibility read Unity's
# windows, so every dialog check fails and the run cannot tell anything about --close-window.
SCREEN_LOCKED="$(osascript -l JavaScript -e 'ObjC.import("CoreGraphics");const d=$.CGSessionCopyCurrentDictionary();d&&ObjC.unwrap(ObjC.castRefToObject(d).objectForKey("CGSSessionScreenIsLocked"))===true' 2>/dev/null)"
if [ "$SCREEN_LOCKED" = "true" ]; then
    printf '%s\n' "screen is locked; unlock it and run again" >&2
    exit 2
fi
if [ "$(run_uloop status 2>/dev/null | jq -r '.State // empty')" != "Ready" ]; then
    printf '%s\n' "Unity is not Ready for $PROJECT_ROOT; start it with uloop launch first." >&2
    exit 2
fi
# Why first: an earlier run or a manual check can leave the result lines this harness looks for.
if ! run_uloop clear-console > /dev/null; then
    printf '%s\n' "uloop clear-console failed; stale probe logs could pass the log checks." >&2
    exit 2
fi

log "Case A: close a modal Editor window that lists no Buttons..."
OPEN_DIALOG="modal"
expect_blocked_by_dialog "$PROBE.OpenButtonlessModal(); return \"returned\";" "$MODAL_TITLE"
leave_front
run_capture get-dialogs
if [ "$(jq -r '.Dialogs[0].Title // empty' "$OUT_FILE")" != "$MODAL_TITLE" ] ||
    [ "$(jq -r '.Dialogs[0].Buttons | length' "$OUT_FILE")" != "0" ]; then
    fail "get-dialogs does not list '$MODAL_TITLE' without Buttons."
fi
CLOSE_START="$(date +%s)"
run_capture press-dialog-button --close-window
CLOSE_END="$(date +%s)"
if [ "$LAST_EXIT" -ne 0 ] || [ "$(jq -r '.ClosedWindow' "$OUT_FILE")" != "true" ] ||
    [ "$(jq -r '.Title' "$OUT_FILE")" != "$MODAL_TITLE" ]; then
    fail "press-dialog-button --close-window did not close '$MODAL_TITLE'."
fi
OPEN_DIALOG=""
log "close-window took $((CLOSE_END - CLOSE_START))s"
wait_ready
expect_log "\[ModalWindowCloseProbe\] modal result=Cancel"

log "Case B: no dialog, nothing is pressed..."
run_capture press-dialog-button --close-window
if [ "$LAST_EXIT" -eq 0 ] || [ "$(jq -r '.Error.ErrorCode // empty' "$ERR_FILE")" != "DIALOG_NOT_OPEN" ]; then
    fail "press-dialog-button --close-window without a dialog must fail with DIALOG_NOT_OPEN."
fi
# Why status: a press that reached the main window's close button would leave no Ready Editor.
if [ "$(run_uloop status 2>/dev/null | jq -r '.State // empty')" != "Ready" ]; then
    fail "Unity is not Ready after --close-window found no dialog."
fi

log "Case C: a dialog that lists buttons is refused..."
OPEN_DIALOG="message-box"
expect_blocked_by_dialog "$PROBE.OpenMessageBox(); return \"returned\";" "$MESSAGE_BOX_TITLE"
leave_front
run_capture press-dialog-button --close-window
if [ "$LAST_EXIT" -eq 0 ] || [ "$(jq -r '.Error.ErrorCode // empty' "$ERR_FILE")" != "DIALOG_HAS_BUTTONS" ] ||
    [ "$(jq -r '.Error.Details.Buttons | index("Cancel") != null' "$ERR_FILE")" != "true" ]; then
    fail "press-dialog-button --close-window must refuse the message box with DIALOG_HAS_BUTTONS listing Cancel."
fi
run_capture get-dialogs
if [ "$(jq -r '.Dialogs[0].Title // empty' "$OUT_FILE")" != "$MESSAGE_BOX_TITLE" ]; then
    fail "the refused message box '$MESSAGE_BOX_TITLE' is no longer open."
fi
run_capture press-dialog-button --label Cancel
if [ "$LAST_EXIT" -ne 0 ]; then
    fail "press-dialog-button --label Cancel failed."
fi
OPEN_DIALOG=""
wait_ready
expect_log "\[ModalWindowCloseProbe\] message box result=False"

log "Case D: a modal window with another modal window in front of it is not closed..."
OPEN_DIALOG="nested"
expect_blocked_by_dialog "$PROBE.OpenNestedModals(); return \"returned\";" "$NESTED_OUTER_TITLE"
# Why the wait: the inner window opens half a second after the outer one.
sleep 2
run_capture get-dialogs
if [ "$(jq -c '[.Dialogs[].Title]' "$OUT_FILE")" != "[\"$NESTED_OUTER_TITLE\"]" ]; then
    fail "get-dialogs must list only '$NESTED_OUTER_TITLE'; the inner window is not a listed dialog."
fi
run_capture press-dialog-button --close-window
if [ "$LAST_EXIT" -eq 0 ] || [ "$(jq -r '.Error.ErrorCode // empty' "$ERR_FILE")" != "DIALOG_NOT_ANSWERABLE" ] ||
    ! jq -r '.Error.Message // empty' "$ERR_FILE" | grep -qF "$NESTED_INNER_TITLE"; then
    fail "press-dialog-button --close-window must refuse '$NESTED_OUTER_TITLE' with DIALOG_NOT_ANSWERABLE naming '$NESTED_INNER_TITLE'."
fi
run_capture get-dialogs
if [ "$(jq -r '.Dialogs[0].Title // empty' "$OUT_FILE")" != "$NESTED_OUTER_TITLE" ]; then
    fail "'$NESTED_OUTER_TITLE' is no longer open after the refused close."
fi
if ! close_when_in_front "$NESTED_OUTER_TITLE"; then
    fail "press-dialog-button --close-window did not close '$NESTED_OUTER_TITLE' after its inner window closed."
fi
OPEN_DIALOG=""
wait_ready
expect_log "\[ModalWindowCloseProbe\] nested inner closed"
expect_log "\[ModalWindowCloseProbe\] nested outer closed"

printf '%s\n' "PASS"
exit 0
