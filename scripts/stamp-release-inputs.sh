#!/bin/sh
set -eu

# Stages a marker file under each release package root that the branch's change to shared release inputs reaches. It
# looks at the staged files together with the branch's earlier commits, so stage the change first. With --check it
# changes nothing and fails when markers are missing.
# ULOOP_RELEASE_TRIGGER_BASE names the branch this one will be merged into when that is not main.
ROOT_DIR=$(CDPATH= cd "$(dirname "$0")/.." && pwd)

cd "$ROOT_DIR/cli/release-automation"
go run ./cmd/mark-release-triggers --repository-root "$ROOT_DIR" --base "${ULOOP_RELEASE_TRIGGER_BASE:-origin/main}" "$@"
