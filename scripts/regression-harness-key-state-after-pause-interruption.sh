#!/bin/sh
set -e
# Regression harness for the KeyStateAfterPauseInterruption trap:
# 1) A pause-point hit during simulate-keyboard Press must report
#    InterruptedByPausePoint=true (early return) and PressDeliveredToGame=true,
#    since the marker fires only after a gameplay update read the pressed key.
# 2) Resuming within 3s of the interrupt must NOT press the key again
#    (device stays unpressed without a new CLI input).
# 3) After a >6s pause, ReleaseAll while still paused must restore key
#    state without clearing pause-point captures, then a fresh Press succeeds.
# See docs/regression-harness.md.
#
# Contract under test: arm the pause-point on the key-consuming line in
# SpaceHoldPoller.cs *before* starting Press, so the hit fires naturally from
# game code once Press drives the key down (not from a concurrent CLI call).
#
# Usage: sh scripts/regression-harness-key-state-after-pause-interruption.sh [--project-path <path>]
#
# Prerequisites:
#   - Assets/RegressionHarness/KeyStateAfterPauseInterruption/KeyStateAfterPauseInterruption.unity
#     must be open in a running Unity Editor
#   - uloop CLI must be installed
#   - jq must be installed

PROJECT_PATH=""
# Why: reject malformed argv before cleanup can touch the wrong Unity project.
if [ "$#" -eq 0 ]; then
    :
elif [ "$#" -eq 2 ] && [ "$1" = "--project-path" ] && [ -n "$2" ]; then
    PROJECT_PATH="$2"
else
    printf '%s\n' "Usage: $0 [--project-path <path>]" >&2
    exit 2
fi

MARKER_FILE="Assets/RegressionHarness/KeyStateAfterPauseInterruption/SpaceHoldPoller.cs"
MARKER_LINE="19"
PRESS_DURATION="5"
# EDITOR_FRAME_WAIT_TIMEOUT_MS is 5000ms; the delayed-apply Red only reproduces when
# resume happens before that timeout from the interrupt moment.
APPLY_TIMEOUT_SECONDS="5"
RESULT_FILE="$(mktemp)"
PROBE_FILE="$(mktemp)"

run_uloop() {
    if [ -n "$PROJECT_PATH" ]; then
        uloop "$@" --project-path "$PROJECT_PATH"
    else
        uloop "$@"
    fi
}

log() {
    printf "\033[36m[key-state-after-pause]\033[0m %s\n" "$1"
}

cleanup() {
    rm -f "$RESULT_FILE" "$PROBE_FILE"
    run_uloop clear-pause-point --all > /dev/null 2>&1 || true
    run_uloop control-play-mode --action Stop > /dev/null 2>&1 || true
}
trap cleanup EXIT

# Writes Result like: devicePressed=False isSpaceHeld=False
# When clear_sticky=1, clears SpaceHoldPoller's sticky latch before reading.
probe_space_state() {
    clear_sticky="$1"
    run_uloop execute-dynamic-code --code "
using UnityEngine;
using UnityEngine.InputSystem;
using io.github.hatayama.UnityCliLoop.RegressionHarness;
SpaceHoldPoller poller = Object.FindObjectOfType<SpaceHoldPoller>();
if (poller == null) { return \"error=no-poller\"; }
if ($clear_sticky == 1) { poller.ClearStickyHeld(); }
bool devicePressed = Keyboard.current != null && Keyboard.current[Key.Space].isPressed;
return \"devicePressed=\" + devicePressed + \" isSpaceHeld=\" + poller.IsSpaceHeld;
" > "$PROBE_FILE"
}

# --- Scenario 1: interrupt reports InterruptedByPausePoint ---
log "Stopping any existing Play Mode session..."
run_uloop control-play-mode --action Stop > /dev/null

log "Clearing any existing pause-point markers..."
run_uloop clear-pause-point --all > /dev/null

log "Starting Play Mode..."
run_uloop control-play-mode --action Play > /dev/null

log "Arming pause-point on $MARKER_FILE:$MARKER_LINE (before Press starts)..."
run_uloop enable-pause-point --file "$MARKER_FILE" --line "$MARKER_LINE" --timeout-seconds 30 > /dev/null

log "Pressing Space for ${PRESS_DURATION}s (the key-down should hit the marker)..."
START_SECONDS=$(date +%s)
# Why stdout only: jq reads this file as JSON, and notices the CLI prints on stderr would break it.
run_uloop simulate-keyboard --action Press --key Space --duration "$PRESS_DURATION" > "$RESULT_FILE" || true
# Why interrupt clock starts here: delayed-apply Red only fires when resume is within
# EDITOR_FRAME_WAIT_TIMEOUT_MS of the interrupt, not of the Play CLI call.
INTERRUPT_AT=$(date +%s)
ELAPSED_SECONDS=$(( INTERRUPT_AT - START_SECONDS ))

INTERRUPTED="$(jq -r '.InterruptedByPausePoint' "$RESULT_FILE")"
SUCCESS="$(jq -r '.Success' "$RESULT_FILE")"
DELIVERED="$(jq -r '.PressDeliveredToGame' "$RESULT_FILE")"

if [ "$SUCCESS" != "true" ] || [ "$INTERRUPTED" != "true" ]; then
    log "FAIL: expected Success=true and InterruptedByPausePoint=true, got Success=$SUCCESS InterruptedByPausePoint=$INTERRUPTED"
    cat "$RESULT_FILE"
    exit 1
fi

# Why delivered: the marker sits on the line that reads the pressed key, so it can only fire after a gameplay
# update applied the press. A discarded press would mean the pause came from somewhere else.
if [ "$DELIVERED" != "true" ]; then
    log "FAIL: expected PressDeliveredToGame=true because the marker fires from the line that reads the key, got $DELIVERED"
    cat "$RESULT_FILE"
    exit 1
fi

# Why: a swallowed pause completes only after the full requested duration, so
# an early return is what distinguishes a real interruption from a coincidence.
if [ "$ELAPSED_SECONDS" -ge "$PRESS_DURATION" ]; then
    log "FAIL: Press took ${ELAPSED_SECONDS}s, not less than the requested ${PRESS_DURATION}s — the pause did not interrupt it early."
    cat "$RESULT_FILE"
    exit 1
fi

log "PASS scenario 1: Press interrupted after ${ELAPSED_SECONDS}s (< ${PRESS_DURATION}s)."

# --- Scenario 2: resume within 3s of interrupt must not re-press ---
log "Scenario 2: probe device while still paused, clear sticky latch, resume within ${APPLY_TIMEOUT_SECONDS}s of interrupt..."
probe_space_state 1
PROBE_RESULT="$(jq -r '.Result' "$PROBE_FILE")"
case "$PROBE_RESULT" in
    *devicePressed=False*|*devicePressed=false*) ;;
    *)
        log "FAIL scenario 2: expected devicePressed=false while paused after interrupt cleanup, got: $PROBE_RESULT"
        cat "$PROBE_FILE"
        exit 1
        ;;
esac

SECONDS_SINCE_INTERRUPT=$(( $(date +%s) - INTERRUPT_AT ))
if [ "$SECONDS_SINCE_INTERRUPT" -ge "$APPLY_TIMEOUT_SECONDS" ]; then
    log "FAIL scenario 2: ${SECONDS_SINCE_INTERRUPT}s already elapsed since interrupt (>=${APPLY_TIMEOUT_SECONDS}s apply timeout); probe was too slow to exercise the delayed-apply path."
    exit 1
fi

run_uloop control-play-mode --action Play > /dev/null
RESUME_AT=$(date +%s)
INTERRUPT_TO_RESUME=$(( RESUME_AT - INTERRUPT_AT ))
if [ "$INTERRUPT_TO_RESUME" -ge "$APPLY_TIMEOUT_SECONDS" ]; then
    log "FAIL scenario 2: interrupt→resume took ${INTERRUPT_TO_RESUME}s (>=${APPLY_TIMEOUT_SECONDS}s); delayed-apply Red would not reproduce."
    exit 1
fi

# Observe without sending any new keyboard CLI input.
sleep 2

probe_space_state 0
PROBE_AFTER="$(jq -r '.Result' "$PROBE_FILE")"
case "$PROBE_AFTER" in
    *devicePressed=True*|*devicePressed=true*|*isSpaceHeld=True*|*isSpaceHeld=true*)
        log "FAIL scenario 2: resume re-pressed Space without CLI input: $PROBE_AFTER"
        cat "$PROBE_FILE"
        exit 1
        ;;
esac
case "$PROBE_AFTER" in
    *devicePressed=False*|*devicePressed=false*) ;;
    *)
        log "FAIL scenario 2: unexpected probe result after resume: $PROBE_AFTER"
        cat "$PROBE_FILE"
        exit 1
        ;;
esac

log "PASS scenario 2: no re-press after resume ${INTERRUPT_TO_RESUME}s after interrupt ($PROBE_AFTER)."

run_uloop clear-pause-point --all > /dev/null
run_uloop control-play-mode --action Stop > /dev/null

# --- Scenario 3: >6s pause → ReleaseAll while paused → capture intact → resume → Press succeeds ---
log "Scenario 3: interrupt, hold pause >6s, ReleaseAll while paused (captures intact), resume, Press must succeed..."
run_uloop control-play-mode --action Play > /dev/null
run_uloop enable-pause-point --file "$MARKER_FILE" --line "$MARKER_LINE" --timeout-seconds 60 > /dev/null
run_uloop simulate-keyboard --action Press --key Space --duration "$PRESS_DURATION" > "$RESULT_FILE" || true
INTERRUPTED3="$(jq -r '.InterruptedByPausePoint' "$RESULT_FILE")"
PAUSE_POINT_ID="$(jq -r '.PausePointId // empty' "$RESULT_FILE")"
if [ "$INTERRUPTED3" != "true" ]; then
    log "FAIL scenario 3 setup: expected InterruptedByPausePoint=true"
    cat "$RESULT_FILE"
    exit 1
fi

sleep 7

# Why before Play: ReleaseAll must work while paused; that is the recovery path under test.
run_uloop simulate-keyboard --action ReleaseAll > "$RESULT_FILE" || true
RELEASE_SUCCESS="$(jq -r '.Success' "$RESULT_FILE")"
RELEASE_ACTION="$(jq -r '.Action' "$RESULT_FILE")"
if [ "$RELEASE_SUCCESS" != "true" ] || [ "$RELEASE_ACTION" != "ReleaseAll" ]; then
    log "FAIL scenario 3: ReleaseAll while paused failed"
    cat "$RESULT_FILE"
    exit 1
fi

# Why: ReleaseAll must not clear pause-point capture holders used by TryGetCapturedValue.
run_uloop execute-dynamic-code --code "
using io.github.hatayama.UnityCliLoop.Runtime;
(bool found, object value) = UloopPausePoint.TryGetCapturedValue(\"this\");
return \"captureFound=\" + found;
" > "$PROBE_FILE"
CAPTURE_RESULT="$(jq -r '.Result' "$PROBE_FILE")"
case "$CAPTURE_RESULT" in
    *captureFound=True*|*captureFound=true*) ;;
    *)
        log "FAIL scenario 3: TryGetCapturedValue lost capture after paused ReleaseAll (got: $CAPTURE_RESULT; pausePointId=$PAUSE_POINT_ID)"
        cat "$PROBE_FILE"
        exit 1
        ;;
esac

run_uloop control-play-mode --action Play > /dev/null

run_uloop simulate-keyboard --action Press --key Space --duration 0.2 > "$RESULT_FILE" || true
PRESS_SUCCESS="$(jq -r '.Success' "$RESULT_FILE")"
PRESS_INTERRUPTED="$(jq -r '.InterruptedByPausePoint // false' "$RESULT_FILE")"
ALREADY_DOWN="$(jq -r '.PressEdgeKeyAlreadyPressedBeforeQueue // false' "$RESULT_FILE")"
if [ "$PRESS_SUCCESS" != "true" ] || [ "$PRESS_INTERRUPTED" = "true" ]; then
    log "FAIL scenario 3: Press after ReleaseAll did not succeed cleanly"
    cat "$RESULT_FILE"
    exit 1
fi
if [ "$ALREADY_DOWN" = "true" ]; then
    log "FAIL scenario 3: Press still reported key already down after ReleaseAll"
    cat "$RESULT_FILE"
    exit 1
fi

log "PASS scenario 3: paused ReleaseAll kept captures and recovered key state; Press succeeded."
log "PASS: all key-state-after-pause-interruption scenarios."
exit 0
