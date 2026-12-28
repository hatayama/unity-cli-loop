#!/bin/sh
set -eu
# Starts a batch Editor for this project and runs uloop's tools against it in a fixed order, saving what each
# command printed: first the Game View tools, then, in a restarted Editor, the other tools, the PlayMode tests, and
# the regression harnesses that work without a window. It judges nothing and keeps going after a failed command, so
# one run shows every tool that failed; `go run ./cmd/check-batch-editor-tool-outputs` in cli/release-automation
# judges the saved files.
# The Linux Batch Editor Tools workflow runs it in a Linux container; it also runs as is on macOS.
#
# Usage: sh scripts/capture-batch-editor-tool-outputs.sh <uloop-binary> <output-dir>
#
# Prerequisites:
#   - No Editor is running for this project (launch starts a fresh batch Editor)
#   - The Unity version in ProjectVersion.txt is installed where uloop launch looks for it
#   - The Editor gets a graphics device: on Linux that needs an X display, even in batch mode. The last steps run
#     on Linux only and restart the Editor with DISPLAY unset, which launch must start without graphics
#   - jq is installed (this script and the regression harnesses read responses with it)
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
save_output() {
    step_name="$1"
    shift
    printf '== %s: %s\n' "$step_name" "$*"
    set +e
    "$@" >"$OUTPUT_DIR/$step_name.stdout" 2>"$OUTPUT_DIR/$step_name.stderr"
    step_status=$?
    set -e
    printf '%s\n' "$step_status" >"$OUTPUT_DIR/$step_name.exit"
    printf '   exit %s\n' "$step_status"
}

run_uloop() {
    "$ULOOP_BIN" "$@" --project-path "$PROJECT_PATH"
}

run_step() {
    run_step_name="$1"
    shift
    save_output "$run_step_name" run_uloop "$@"
}

# Prints the position at the end of the get-logs answer a step saved, or nothing when that step failed.
next_position() {
    jq -r '.Next // empty' "$OUTPUT_DIR/$1.stdout" || true
}

open_scene() {
    run_uloop execute-dynamic-code --code "UnityEditor.SceneManagement.EditorSceneManager.OpenScene(\"$1\"); return UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;"
}

# Why open the scene here: the harnesses expect their scene to be open already.
# Why change PATH: some harnesses call uloop by name, which must be the binary under test.
open_scene_and_run_harness() {
    open_scene "$2" || return 1
    PATH="$(dirname -- "$ULOOP_BIN"):$PATH" sh "$SCRIPT_DIR/regression-harness-$1.sh" --project-path "$PROJECT_PATH"
}

run_harness() {
    save_output "harness-$1" open_scene_and_run_harness "$1" "Assets/RegressionHarness/$2/$2.unity"
}

# Waits until the Editor runs run-tests, for at most 60 seconds: a cancel sent earlier would find nothing to cancel.
wait_for_running_tests() {
    attempt=0
    while [ "$attempt" -lt 60 ]; do
        if run_uloop status 2>/dev/null | grep -q '"RunningToolName":"run-tests"'; then
            return 0
        fi
        sleep 1
        attempt=$((attempt + 1))
    done
}

run_step launch launch --batch --log-file "$OUTPUT_DIR/unity-editor.log"
# Why open a scene: a fresh batch Editor starts with an empty scene and no camera, so every capture would be black.
# The scene's overlay marks let the check confirm the framing and that overlay UI is drawn.
save_output open-scene open_scene "$CHECK_SCENE_PATH"
run_step play control-play-mode --action Play
run_step screenshot-without-view screenshot --capture-mode rendering
run_step record-without-view record-video --seconds 2
run_step stop control-play-mode --action Stop
# Why before any Game view opens: with a view open the keeper test ignores itself.
run_step keeper-tests run-tests --test-mode PlayMode --filter-type class --filter-value WindowlessPlayModeViewSizeKeeperTests
# Why after every windowless capture: an Editor that has shown a Game view is no longer in its fresh state.
run_step play-again control-play-mode --action Play
# Why another size: at 640x480 a tool that asks Unity instead of uloop for the size gets the same answer, so only
# another size shows that captures, recordings, and clicks all follow the one that was set.
run_step set-size set-game-view-size --width 1000 --height 400
run_step screenshot-at-set-size screenshot --capture-mode rendering
run_step record-at-set-size record-video --seconds 1
run_step click-at-set-size simulate-mouse-input --action Click --x 900 --y 300
run_step open-view game-view-mode --to GameView
run_step size-view set-game-view-size --width 800 --height 500
run_step screenshot-with-view screenshot --capture-mode rendering
# Why through C#: no uloop command closes a window.
run_step close-view execute-dynamic-code --code "foreach (UnityEditor.EditorWindow window in UnityEngine.Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>()) { if (window.GetType().Name == \"GameView\") { window.Close(); } } return \"closed\";"
run_step screenshot-after-view-closed screenshot --capture-mode rendering
run_step reset-size set-game-view-size --reset
run_step screenshot-after-reset screenshot --capture-mode rendering
run_step stop-again control-play-mode --action Stop

# Why restart: the steps below must not depend on the window opened above, and a restart is a launch option to check.
run_step restart launch --restart --batch --log-file "$OUTPUT_DIR/unity-editor-restarted.log"
run_step launch-again launch --batch
# Why first: an Editor on a machine without Unity preferences starts in Release. There a pause point cannot be armed
# in Play Mode, as the harnesses do, and Unity leaves Release only in Edit Mode.
run_step debug-optimization set-code-optimization debug
# Why right after the switch: leaving Release makes Unity compile every script and reload the domain, and the switch must
# not answer before that is done, because every command sent until then only waits for it.
run_step status status
run_step compile compile
run_step list list --names
run_step sync sync
run_step hello-world hello-world --name Batch
# Why this sample too: Unity finds a tool written as one method in another way than a tool class.
run_step method-tool place-cubes --name Batch --count 2
# Why before a scene opens: Unity gives the cameras its own size when an Editor makes its first one, which a game that
# starts from a scene without a camera does only in Play Mode, after the size was set.
run_step set-size-before-first-camera set-game-view-size --width 1000 --height 400
run_step play-before-first-camera control-play-mode --action Play
run_step first-camera-size execute-dynamic-code --code "UnityEngine.Camera camera = new UnityEngine.GameObject(\"FirstCamera\").AddComponent<UnityEngine.Camera>(); return camera.pixelWidth + \"x\" + camera.pixelHeight;"
run_step stop-after-first-camera control-play-mode --action Stop
run_step reset-size-after-first-camera set-game-view-size --reset
save_output open-scene-again open_scene "$CHECK_SCENE_PATH"
run_step find-game-objects find-game-objects --name-pattern CaptureMarks
run_step get-hierarchy get-hierarchy --max-depth 0
run_step write-log execute-dynamic-code --code "UnityEngine.Debug.Log(\"batch tool check\"); return \"logged\";"
run_step get-logs get-logs --log-type Log --search-text "batch tool check"
run_step clear-console clear-console
run_step get-logs-after-clear get-logs --log-type Log --search-text "batch tool check"
run_step get-dialogs get-dialogs

# Why without a capture mode: a batch Editor in Edit Mode has no Game tab, and the default must then still render the game.
run_step screenshot-in-edit-mode screenshot

# These commands must refuse: they need a window or Play Mode, which a batch Editor in Edit Mode does not have.
run_step refuse-focus-window focus-window
run_step refuse-edit-mode-annotation screenshot --annotate-elements
run_step refuse-window-capture screenshot --window-name Inspector
run_step refuse-window-recording record-video --window-name Inspector --seconds 1

run_step play-for-input control-play-mode --action Play
run_step simulate-keyboard simulate-keyboard --action Press --key Space
run_step simulate-mouse-input simulate-mouse-input --action Click --x 100 --y 100
run_step pause control-play-mode --action Pause
run_step enable-watch enable-watch --id frame --expression "UnityEngine.Time.frameCount"
run_step step-frame control-play-mode --action Step
run_step get-watch-values get-watch-values --id frame
run_step clear-watch clear-watch --all
run_step resume control-play-mode --action Resume
# Why here: with Unity's default preferences a resume can open a Game view, and every later step would then render at its
# size instead of the windowless one.
run_step no-view-after-resume game-view-mode
run_step stop-after-input control-play-mode --action Stop
# Why after Play Mode: Unity stops telling its handlers about logs when it ends. Behind the position of an empty Console,
# only the count of those logs shows that one came and went.
run_step clear-console-after-play clear-console
run_step get-logs-of-empty-console get-logs
run_step write-log-to-lose execute-dynamic-code --code "UnityEngine.Debug.Log(\"log to lose\"); return \"logged\";"
run_step clear-console-again clear-console
run_step get-logs-after-lost-log get-logs --after "$(next_position get-logs-of-empty-console)"

# Why change the settings: this project turns off the domain reload on entering Play Mode and already runs in the
# background, so it cannot show whether uloop's own Run In Background survives that reload, as Unity's defaults need.
run_step use-default-play-settings execute-dynamic-code --code "UnityEditor.EditorSettings.enterPlayModeOptionsEnabled = false; UnityEditor.PlayerSettings.runInBackground = false; return \"default\";"
run_step play-with-reload control-play-mode --action Play
run_step runs-in-background execute-dynamic-code --code "return UnityEngine.Application.runInBackground ? \"on\" : \"off\";"
# Why here: Unity runs the window layout that can open a Game view for this assignment too, although nothing is paused,
# but only until the first resume of a Play Mode session.
run_step release-absent-pause execute-dynamic-code --code "UnityEditor.EditorApplication.isPaused = false; return \"released\";"
run_step no-view-after-release game-view-mode
run_step stop-after-reload control-play-mode --action Stop
# Why after that reload: a position counts the logs of the whole Editor session, and only a real reload shows that the
# count goes on.
run_step write-log-after-reload execute-dynamic-code --code "UnityEngine.Debug.Log(\"log after the reload\"); return \"logged\";"
run_step get-logs-across-reload get-logs --search-text "log after the reload" --after "$(next_position get-logs-after-lost-log)"
run_step project-setting-after-play execute-dynamic-code --code "return UnityEditor.PlayerSettings.runInBackground ? \"on\" : \"off\";"
# Why set the options too: on Unity 6 turning them off and on again also disables the scene reload, and the Hot Reload
# harness for wired values needs that reload.
run_step restore-play-settings execute-dynamic-code --code "UnityEditor.EditorSettings.enterPlayModeOptionsEnabled = true; UnityEditor.EditorSettings.enterPlayModeOptions = UnityEditor.EnterPlayModeOptions.DisableDomainReload; UnityEditor.PlayerSettings.runInBackground = true; return \"restored\";"

run_step edit-mode-tests run-tests --test-mode EditMode --filter-type class --filter-value BatchEditorInputDevicesTests
run_step play-mode-tests run-tests --test-mode PlayMode --filter-type assembly --filter-value UnityCLILoop.Tests.PlayMode

# Left out: the two focus-return harnesses need a window to focus, and modal-window-close runs only on macOS.
run_harness key-state-after-pause-interruption KeyStateAfterPauseInterruption
run_harness pause-point-trigger KeyStateAfterPauseInterruption
run_harness resume-play-paused-arm KeyStateAfterPauseInterruption
run_harness physics-callback-existing-instance PhysicsCallbackExistingInstance
run_harness annotated-screenshot-mismatch AnnotatedScreenshotMismatch
run_harness hot-reload HotReload
run_harness hot-reload-added-member HotReloadAddedMember
run_harness hot-reload-signature-change HotReloadSignatureChange
run_harness hot-reload-wired-value-persistence HotReloadWiredValuePersistence
run_harness patched-method-pause-point-capture PatchedMethodPausePointCapture
# Why again: pause points and the harnesses resume Play Mode in other ways than the resume command.
run_step no-view-after-harnesses game-view-mode

# Why last: a cancelled test run stops halfway, which could disturb the steps after it.
run_step cancelled-tests run-tests --test-mode PlayMode --filter-type assembly --filter-value UnityCLILoop.Tests.PlayMode &
wait_for_running_tests
run_step cancel cancel
wait

# Why a subshell: DISPLAY must be gone only for this launch, so the Editor it starts finds no X display.
launch_without_display() {
    (
        unset DISPLAY
        run_uloop launch --restart --batch --log-file "$OUTPUT_DIR/unity-editor-no-display.log"
    )
}

UI_SCENE_PATH="Assets/Scenes/SimulateMouseDemoScene.unity"
# Why the camera too: Screen and the camera pixel size come from two sizes that uloop sets apart, and on Unity 6 an
# Editor without graphics left the camera 0 pixels wide.
SCREEN_AND_CAMERA_SIZE_CODE='UnityEngine.Camera camera = UnityEngine.Camera.main; return UnityEngine.Screen.width + "x" + UnityEngine.Screen.height + "/" + camera.pixelWidth + "x" + camera.pixelHeight;'

# Why from the log: Unity logs this error for every window it tries to create without a graphics device, and no tool
# response mentions it. A missing log prints nothing, which the check fails.
count_window_errors() {
    grep -c -F "No graphic device is available" "$OUTPUT_DIR/unity-editor-no-display.log" || true
}

# Why last and on Linux only: there an Editor with no X display exits at startup unless it runs without graphics, so
# launch starts it with -nographics. These steps restart it that way and check that tools still work and that a
# rendering capture says why it cannot draw. The Editor stays without graphics, which no earlier step could use.
if [ "$(uname -s)" = Linux ]; then
    save_output no-display-launch launch_without_display
    run_step no-display-compile compile
    run_step no-display-edit-mode-tests run-tests --test-mode EditMode --filter-type class --filter-value BatchEditorInputDevicesTests
    save_output no-display-open-scene open_scene "$CHECK_SCENE_PATH"
    run_step no-display-play control-play-mode --action Play
    run_step no-display-simulate-keyboard simulate-keyboard --action Press --key Space
    run_step no-display-simulate-mouse-input simulate-mouse-input --action Click --x 100 --y 100
    run_step no-display-screenshot screenshot --capture-mode rendering
    run_step no-display-stop control-play-mode --action Stop
    run_step no-display-open-view game-view-mode --to GameView
    # Why a uGUI scene: Unity 6 lays uGUI out for the screen, which was 0 pixels wide there, so clicks hit nothing.
    save_output no-display-open-ui-scene open_scene "$UI_SCENE_PATH"
    run_step no-display-play-ui control-play-mode --action Play
    run_step no-display-screen-size execute-dynamic-code --code "$SCREEN_AND_CAMERA_SIZE_CODE"
    run_step no-display-click-ui simulate-mouse-ui --action Click --x 100 --y 100
    run_step no-display-stop-ui control-play-mode --action Stop
    run_step no-display-set-size set-game-view-size --width 1000 --height 400
    run_step no-display-play-at-set-size control-play-mode --action Play
    run_step no-display-screen-size-at-set-size execute-dynamic-code --code "$SCREEN_AND_CAMERA_SIZE_CODE"
    run_step no-display-stop-at-set-size control-play-mode --action Stop
    run_step no-display-reset-size set-game-view-size --reset
    save_output no-display-window-errors count_window_errors
fi
