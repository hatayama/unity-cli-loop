#!/bin/sh
set -eu
# Starts a batch Editor for this project and runs the Game View tools against it in a fixed order, saving what
# each command printed. It judges nothing and keeps going after a failed command, so one run shows every tool
# that failed; `go run ./cmd/check-batch-editor-tool-outputs` in cli/release-automation judges the saved files.
# The Linux Batch Editor Tools workflow runs it in a Linux container; it also runs as is on macOS.
#
# Usage: sh scripts/capture-batch-editor-tool-outputs.sh <uloop-binary> <output-dir>
#
# Prerequisites:
#   - No Editor is running for this project (launch starts a fresh batch Editor)
#   - The Unity version in ProjectVersion.txt is installed where uloop launch looks for it
#   - The Editor gets a graphics device: on Linux that needs an X display, even in batch mode
#
# The Editor keeps running afterwards; quit it with `<uloop-binary> launch -q`.

if [ "$#" -ne 2 ] || [ -z "$1" ] || [ -z "$2" ]; then
    printf '%s\n' "Usage: $0 <uloop-binary> <output-dir>" >&2
    exit 2
fi

ULOOP_BIN="$1"
OUTPUT_DIR="$2"
CHECK_SCENE_PATH="Assets/Scenes/GameViewCaptureCheckScene.unity"
SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
PROJECT_PATH=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)

if [ ! -x "$ULOOP_BIN" ]; then
    printf '%s\n' "uloop binary is not executable: $ULOOP_BIN" >&2
    exit 2
fi
mkdir -p "$OUTPUT_DIR"

# Why stdout, stderr and the exit code go to separate files: stderr carries progress text, and mixed into the
# JSON it would make the check misread the response.
run_step() {
    step_name="$1"
    shift
    printf '== %s: %s\n' "$step_name" "$*"
    set +e
    "$ULOOP_BIN" "$@" --project-path "$PROJECT_PATH" >"$OUTPUT_DIR/$step_name.stdout" 2>"$OUTPUT_DIR/$step_name.stderr"
    step_status=$?
    set -e
    printf '%s\n' "$step_status" >"$OUTPUT_DIR/$step_name.exit"
    printf '   exit %s\n' "$step_status"
}

run_step launch launch --batch --log-file "$OUTPUT_DIR/unity-editor.log"
# Why open a scene: a fresh batch Editor starts with an empty scene and no camera, so every capture would be black.
# The scene's overlay marks let the check confirm the framing and that overlay UI is drawn.
run_step open-scene execute-dynamic-code --code "UnityEditor.SceneManagement.EditorSceneManager.OpenScene(\"$CHECK_SCENE_PATH\"); return UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;"
run_step play control-play-mode --action Play
run_step screenshot-without-view screenshot --capture-mode rendering
run_step record-without-view record-video --seconds 2
run_step stop control-play-mode --action Stop
# Why before any Game view opens: with a view open the keeper test ignores itself.
run_step keeper-tests run-tests --test-mode PlayMode --filter-type class --filter-value WindowlessPlayModeViewSizeKeeperTests
# Why last: opening a real window is the least proven operation in a Linux batch Editor.
run_step play-again control-play-mode --action Play
run_step open-view set-game-view-size --width 1000 --height 400
run_step screenshot-with-view screenshot --capture-mode rendering
run_step close-view set-game-view-size --reset
run_step screenshot-after-view-closed screenshot --capture-mode rendering
run_step stop-again control-play-mode --action Stop
