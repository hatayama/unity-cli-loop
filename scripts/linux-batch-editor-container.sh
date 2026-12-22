#!/bin/sh
set -eu
# Runs inside the unityci/editor container of the Linux Batch Editor Tools workflow: starts a virtual display,
# activates the Unity license, puts the image's Editor where `uloop launch` looks for it, imports the project, and
# runs scripts/capture-batch-editor-tool-outputs.sh. On exit it quits the Editor and returns the license.
#
# Usage: sh scripts/linux-batch-editor-container.sh <output-dir>
#
# Environment: UNITY_LICENSE, UNITY_EMAIL and UNITY_PASSWORD (repository secrets), and UNITY_PATH, which the image
# sets. dist/linux-amd64/uloop must be built.
#
# Logs of commands that carry -username or -serial stay under /tmp, which is not uploaded: artifacts of a public
# repository are not masked the way the job log is.

if [ "$#" -ne 1 ] || [ -z "$1" ]; then
    printf '%s\n' "Usage: $0 <output-dir>" >&2
    exit 2
fi

OUTPUT_DIR="$1"
SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
PROJECT_PATH=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
ULOOP_BIN="$PROJECT_PATH/dist/linux-amd64/uloop"
BLANK_PROJECT=/tmp/BlankProject

# Why quit first: the running Editor holds the license, so it must be gone before the license is returned.
# Why open up the outputs: the container runs as root, and the workflow steps that check and upload them do not.
clean_up() {
    "$ULOOP_BIN" launch -q --project-path "$PROJECT_PATH" >/tmp/uloop-quit.log 2>&1 || true
    unity-editor -batchmode -nographics -quit -returnlicense \
        -logFile /tmp/unity-return-license.log \
        -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD" \
        -projectPath "$BLANK_PROJECT" >/dev/null 2>&1 || true
    chmod -R a+rX "$OUTPUT_DIR" "$PROJECT_PATH/.uloop" 2>/dev/null || true
}

test -x "$ULOOP_BIN"
mkdir -p "$BLANK_PROJECT/Assets"
trap clean_up EXIT

# Why a virtual display: the captures need a graphics device, which a Linux Editor creates through an X display.
# Without one, uloop launch would start the Editor with -nographics; the capture script's last steps unset DISPLAY to
# check exactly that. Started before the activation, the display is up long before the launch.
Xvfb :99 -screen 0 1280x1024x24 >/tmp/xvfb.log 2>&1 &
DISPLAY=:99
export DISPLAY

# Why a virtual sound device: the container has no sound card, and without a device Unity mixes audio hundreds of times
# faster than real time, so record-video --audio refuses to start. A PulseAudio null sink plays at real time into
# nothing. XDG_RUNTIME_DIR is where the Editor finds the server's socket, and PulseAudio needs it private to the user.
mkdir -p "$OUTPUT_DIR" /tmp/xdg-runtime
chmod 700 /tmp/xdg-runtime
XDG_RUNTIME_DIR=/tmp/xdg-runtime
export XDG_RUNTIME_DIR
{
    apt-get update -qq
    DEBIAN_FRONTEND=noninteractive apt-get install -y -qq pulseaudio pulseaudio-utils
    pulseaudio -D --exit-idle-time=-1
    pactl load-module module-null-sink sink_name=uloop_null
    pactl set-default-sink uloop_null
    pactl info
} >"$OUTPUT_DIR/pulseaudio.log" 2>&1

LICENSE_VALUE=$(printf '%s' "$UNITY_LICENSE" | tr '\n' ' ' | sed -n 's/.*<DeveloperData Value="\([^"]*\)"\/>.*/\1/p')
test -n "$LICENSE_VALUE"
printf '%s' "$LICENSE_VALUE" | base64 -d >/tmp/developer-data.bin
SERIAL=$(tail -c +5 /tmp/developer-data.bin | tr -d '\r\n')
test "${#SERIAL}" -eq 27
# Why mask it: the serial is not a repository secret, so the job log would show it if an activation log printed it.
printf '::add-mask::%s\n' "$SERIAL"
# Copied from the Unity Compile Check workflow, which gives the container a machine id before it activates a serial
# that starts with F.
case "$SERIAL" in
    F*)
        dbus-uuidgen >/etc/machine-id
        mkdir -p /var/lib/dbus
        ln -sf /etc/machine-id /var/lib/dbus/machine-id
        ;;
esac

ACTIVATED=false
for ATTEMPT in 1 2 3; do
    if unity-editor -batchmode -nographics -quit \
        -logFile /tmp/unity-activate.log \
        -serial "$SERIAL" \
        -username "$UNITY_EMAIL" \
        -password "$UNITY_PASSWORD" \
        -projectPath "$BLANK_PROJECT"; then
        ACTIVATED=true
        break
    fi
    printf '%s\n' "License activation attempt $ATTEMPT failed" >&2
    tail -n 40 /tmp/unity-activate.log >&2 || true
    sleep $((ATTEMPT * 5))
done
test "$ACTIVATED" = true

# Why link the image's Editor into the Unity Hub layout: on Linux, uloop launch looks for
# ~/Unity/Hub/Editor/<version>/Editor/Unity, the version taken from ProjectVersion.txt.
test -n "${UNITY_PATH:-}"
test -x "$UNITY_PATH/Editor/Unity"
UNITY_VERSION=$(sed -n 's/^m_EditorVersion: //p' "$PROJECT_PATH/ProjectSettings/ProjectVersion.txt" | tr -d '\r')
test -n "$UNITY_VERSION"
HUB_EDITOR_DIR="$HOME/Unity/Hub/Editor/$UNITY_VERSION"
mkdir -p "$HUB_EDITOR_DIR"
ln -sfn "$UNITY_PATH/Editor" "$HUB_EDITOR_DIR/Editor"
test -x "$HUB_EDITOR_DIR/Editor/Unity"

# Why import before launching: a fresh checkout has no Library, and importing the whole project can take longer than
# uloop launch waits for the Editor to become ready.
# Why the time limits: a hung Editor would otherwise run into the step timeout, which stops the container without
# running clean_up, so the license would stay activated. timeout stops the command's whole process group.
timeout 1200 unity-editor -batchmode -quit \
    -logFile "$OUTPUT_DIR/unity-import.log" \
    -projectPath "$PROJECT_PATH"

timeout 1800 sh "$SCRIPT_DIR/capture-batch-editor-tool-outputs.sh" "$ULOOP_BIN" "$OUTPUT_DIR"
