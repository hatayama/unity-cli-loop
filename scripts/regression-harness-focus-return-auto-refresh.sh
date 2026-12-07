#!/bin/sh
set -e
# Regression harness for focus-return Auto Refresh: a .cs file written while
# the Editor is unfocused must import and compile after focus returns. The Auto
# Refresh hold removed for issue #2575 used to leave the .cs unimported until an
# explicit compile. A second pass then edits the open scene and checks that
# uloop compile imports and reloads it without the native dialog. The first pass
# leaves the scene alone: focus return does not resolve external scene changes,
# so Unity's own reload dialog would answer such an edit.
# See docs/regression-harness.md.
#
# Usage: sh scripts/regression-harness-focus-return-auto-refresh.sh [--project-path <path>]
#
# Prerequisites:
#   - Unity Editor must already be running for this project and unfocused
#   - dist/<platform>/uloop must be built (this checkout's development binary)
#   - jq must be installed
#   - Auto Refresh must be enabled
#   - the harness scene must be clean in git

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
# Why no Linux arm: scripts/build-go-cli.sh only emits darwin-arm64, darwin-amd64, and
# windows-amd64 — advertising dist/linux-* would be an unreachable fiction.
case "$(uname -s)" in
    Darwin)
        case "$(uname -m)" in
            arm64) ULOOP_BIN="$REPO_ROOT/dist/darwin-arm64/uloop" ;;
            *) ULOOP_BIN="$REPO_ROOT/dist/darwin-amd64/uloop" ;;
        esac
        ;;
    MINGW*|MSYS*|CYGWIN*)
        ULOOP_BIN="$REPO_ROOT/dist/windows-amd64/uloop.exe"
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

if [ -n "$PROJECT_PATH" ]; then
    PROJECT_ROOT=$(CDPATH= cd -- "$PROJECT_PATH" && pwd)
else
    PROJECT_ROOT="$REPO_ROOT"
fi

SCENE_REL="Assets/RegressionHarness/FocusReturnAutoRefresh/FocusReturnAutoRefresh.unity"
PROBE_REL="Assets/RegressionHarness/FocusReturnAutoRefresh/FocusReturnProbe.cs"
CODE_FILE="$(mktemp)"
RESULT_FILE="$(mktemp)"

run_uloop() {
    "$ULOOP_BIN" "$@" --project-path "$PROJECT_ROOT"
}

log() {
    printf "\033[36m[focus-return-auto-refresh]\033[0m %s\n" "$1"
}

cleanup_temps() {
    rm -f "$CODE_FILE" "$RESULT_FILE"
}
trap cleanup_temps EXIT

cleanup() {
    # INT/TERM/HUP handlers also trigger EXIT; skip a second restore pass.
    if [ "$CLEANED_UP" = "1" ]; then
        return
    fi
    CLEANED_UP="1"
    # Close the harness scene before restoring the file. A focused Editor that
    # still has MarkerCompiled loaded will raise Unity's native reload dialog
    # when git checkout writes Marker back and compile refreshes assets.
    cat > "$CODE_FILE" <<'EOF'
using UnityEditor.SceneManagement;
EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
return "closed";
EOF
    run_uloop execute-dynamic-code --code-file "$CODE_FILE" > /dev/null 2>&1 || true
    rm -f "$PROJECT_ROOT/$PROBE_REL" "$PROJECT_ROOT/${PROBE_REL}.meta"
    git -C "$PROJECT_ROOT" checkout -- "$SCENE_REL"
    run_uloop compile > /dev/null 2>&1 || true
    rm -f "$CODE_FILE" "$RESULT_FILE"
}

if ! command -v jq >/dev/null 2>&1; then
    log "FAIL: jq is required."
    exit 1
fi

SCENE_DIRTY="$(git -C "$PROJECT_ROOT" status --porcelain -- "$SCENE_REL")"
if [ -n "$SCENE_DIRTY" ]; then
    log "FAIL: $SCENE_REL has uncommitted changes. Commit or restore it before running."
    exit 1
fi

if [ -e "$PROJECT_ROOT/$PROBE_REL" ]; then
    log "FAIL: $PROBE_REL already exists. Remove the leftover probe from a previous run, then rerun."
    exit 1
fi

# A previous run whose cleanup compile failed leaves FocusReturnProbe loaded,
# and the success check below would then pass without this run's .cs compiling.
cat > "$CODE_FILE" <<'EOF'
return (System.Type.GetType("FocusReturnProbe, Assembly-CSharp") != null).ToString();
EOF
if ! run_uloop execute-dynamic-code --code-file "$CODE_FILE" > "$RESULT_FILE"; then
    log "FAIL: could not check whether FocusReturnProbe is still loaded."
    cat "$RESULT_FILE"
    exit 1
fi
STALE_PROBE="$(jq -r '.Result // empty' "$RESULT_FILE")"
if [ "$STALE_PROBE" != "False" ]; then
    log "FAIL: FocusReturnProbe from a previous run is still loaded. Run uloop compile so it unloads, then rerun."
    exit 1
fi

cat > "$CODE_FILE" <<'EOF'
return UnityEditor.EditorApplication.isFocused.ToString();
EOF
if ! run_uloop execute-dynamic-code --code-file "$CODE_FILE" > "$RESULT_FILE"; then
    log "FAIL: could not read EditorApplication.isFocused."
    cat "$RESULT_FILE"
    exit 1
fi
IS_FOCUSED="$(jq -r '.Result // empty' "$RESULT_FILE")"
if [ "$IS_FOCUSED" = "True" ]; then
    log "Click another application (for example this terminal) so that the Unity Editor loses focus, then rerun."
    exit 1
fi

log "Opening the harness scene..."
cat > "$CODE_FILE" <<'EOF'
using UnityEditor.SceneManagement;
UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/RegressionHarness/FocusReturnAutoRefresh/FocusReturnAutoRefresh.unity");
return "opened";
EOF
run_uloop execute-dynamic-code --code-file "$CODE_FILE" > /dev/null

cat > "$CODE_FILE" <<'EOF'
return UnityEditor.EditorApplication.isFocused.ToString();
EOF
if ! run_uloop execute-dynamic-code --code-file "$CODE_FILE" > "$RESULT_FILE"; then
    log "FAIL: could not recheck EditorApplication.isFocused before writing external changes."
    cat "$RESULT_FILE"
    exit 1
fi
IS_FOCUSED="$(jq -r '.Result // empty' "$RESULT_FILE")"
if [ "$IS_FOCUSED" = "True" ]; then
    log "FAIL: Unity regained focus before the external edits. Click another application so that the Editor loses focus, then rerun."
    exit 1
fi

# EXIT alone misses Ctrl-C / kill during the 180s poll and would leave Assets dirty.
trap cleanup EXIT
trap 'cleanup; exit 130' INT
trap 'cleanup; exit 143' TERM
trap 'cleanup; exit 129' HUP

log "Writing an external .cs change while unfocused..."
printf '%s\n' 'public class FocusReturnProbe { }' > "$PROJECT_ROOT/$PROBE_REL"

log "Returning focus to the Unity Editor..."
run_uloop focus-window > /dev/null

FOCUS_START="$(date +%s)"
FOCUSED=""
while :; do
    NOW="$(date +%s)"
    if [ $((NOW - FOCUS_START)) -ge 10 ]; then
        break
    fi
    cat > "$CODE_FILE" <<'EOF'
return UnityEditor.EditorApplication.isFocused.ToString();
EOF
    if run_uloop execute-dynamic-code --code-file "$CODE_FILE" > "$RESULT_FILE"; then
        FOCUSED="$(jq -r '.Result // empty' "$RESULT_FILE")"
        if [ "$FOCUSED" = "True" ]; then
            break
        fi
    fi
    sleep 1
done
if [ "$FOCUSED" != "True" ]; then
    log "FAIL: Editor did not become focused within 10 seconds after focus-window."
    exit 1
fi

log "Waiting for import and compile..."
cat > "$CODE_FILE" <<'EOF'
using UnityEditor;
string guid = AssetDatabase.AssetPathToGUID("Assets/RegressionHarness/FocusReturnAutoRefresh/FocusReturnProbe.cs");
bool typeLoaded = System.Type.GetType("FocusReturnProbe, Assembly-CSharp") != null;
return "guidNonEmpty=" + (!string.IsNullOrEmpty(guid)).ToString()
    + " typeLoaded=" + typeLoaded.ToString();
EOF

WAIT_START="$(date +%s)"
LAST_STATE=""
while :; do
    NOW="$(date +%s)"
    if [ $((NOW - WAIT_START)) -ge 180 ]; then
        break
    fi
    if run_uloop execute-dynamic-code --code-file "$CODE_FILE" > "$RESULT_FILE"; then
        LAST_STATE="$(jq -r '.Result // empty' "$RESULT_FILE")"
        if [ "$LAST_STATE" = "guidNonEmpty=True typeLoaded=True" ]; then
            log "PASS: external .cs imported and compiled after focus returned."
            log "Editing the open scene and compiling..."
            SCENE_TMP="$PROJECT_ROOT/${SCENE_REL}.tmp"
            sed 's/m_Name: Marker$/m_Name: MarkerCompiled/' "$PROJECT_ROOT/$SCENE_REL" > "$SCENE_TMP"
            mv "$SCENE_TMP" "$PROJECT_ROOT/$SCENE_REL"
            if ! run_uloop compile --timeout-seconds 120 > /dev/null; then
                log "FAIL: compile did not return; Unity may be blocked by a modal dialog"
                exit 1
            fi
            cat > "$CODE_FILE" <<'EOF'
using UnityEngine;
using UnityEngine.SceneManagement;
bool markerRenamed = GameObject.Find("MarkerCompiled") != null;
bool sceneClean = SceneManager.GetActiveScene().isDirty == false;
return "markerCompiled=" + markerRenamed.ToString() + " sceneClean=" + sceneClean.ToString();
EOF
            if ! run_uloop execute-dynamic-code --code-file "$CODE_FILE" > "$RESULT_FILE"; then
                log "FAIL: could not verify the compile-path scene reload."
                cat "$RESULT_FILE"
                exit 1
            fi
            COMPILE_STATE="$(jq -r '.Result // empty' "$RESULT_FILE")"
            if [ "$COMPILE_STATE" != "markerCompiled=True sceneClean=True" ]; then
                log "FAIL: focused compile did not reload the external scene change. State: $COMPILE_STATE"
                exit 1
            fi
            log "PASS: external scene change was imported and reloaded by uloop compile without a modal dialog"
            exit 0
        fi
    fi
    sleep 3
done

log "Timed out: the external .cs was not imported. Either Auto Refresh did not run on focus return (also the case when Auto Refresh is off in Preferences), or Unity is blocked by a modal dialog. Check the Editor window."
if [ -n "$LAST_STATE" ]; then
    log "Last state: $LAST_STATE"
fi
exit 1
