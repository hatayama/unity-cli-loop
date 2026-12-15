#!/bin/sh
set -eu
# Prints the path of this checkout's development uloop binary for the current platform, and exits 2 when the
# platform has none or the binary is not built. The regression harnesses use it so that they run the code under
# review instead of the uloop installed on the machine.
#
# Usage: ULOOP_BIN=$(sh scripts/resolve-dev-uloop.sh)

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
DIST_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)/dist

case "$(uname -s):$(uname -m)" in
    Darwin:arm64) ULOOP_BIN="$DIST_DIR/darwin-arm64/uloop" ;;
    Darwin:*) ULOOP_BIN="$DIST_DIR/darwin-amd64/uloop" ;;
    Linux:x86_64) ULOOP_BIN="$DIST_DIR/linux-amd64/uloop" ;;
    MINGW*|MSYS*|CYGWIN*) ULOOP_BIN="$DIST_DIR/windows-amd64/uloop.exe" ;;
    *)
        printf '%s\n' "Unsupported platform: $(uname -s) $(uname -m)" >&2
        exit 2
        ;;
esac

if [ ! -x "$ULOOP_BIN" ]; then
    printf '%s\n' "uloop binary not found or not executable: $ULOOP_BIN" >&2
    printf '%s\n' "Build with scripts/build-go-cli.sh first." >&2
    exit 2
fi
printf '%s\n' "$ULOOP_BIN"
