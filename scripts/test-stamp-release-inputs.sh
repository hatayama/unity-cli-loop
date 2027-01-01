#!/bin/sh
set -eu

# Checks that the commit hook and the script reach the marker command with the right arguments. What the command does
# is tested in cli/release-automation/internal/automation/release_trigger_marker_test.go.
ROOT_DIR=$(CDPATH= cd "$(dirname "$0")/.." && pwd)
TMP_DIR=$(mktemp -d)
WORKTREE="$TMP_DIR/checkout"

cleanup() {
  git -C "$ROOT_DIR" worktree remove --force "$WORKTREE" >/dev/null 2>&1 || true
  rm -rf "$TMP_DIR"
}

trap cleanup EXIT INT HUP TERM

assert_installer_change_is_marked() {
  label=$1
  staged=$(git -C "$WORKTREE" diff --cached --name-only --diff-filter=A)
  case "$staged" in
    cli/dispatcher/release-triggers/*) ;;
    *)
      echo "$label did not stage a dispatcher marker. Staged: $staged" >&2
      exit 1
      ;;
  esac
  case "$staged" in
    *cli/project-runner/*)
      echo "$label marked the project runner, which the installer does not reach. Staged: $staged" >&2
      exit 1
      ;;
  esac
}

stage_installer_change() {
  git -C "$WORKTREE" reset -q --hard
  # Why copied: the script and the hook under test are those of this checkout, committed or not. The marker command
  # is the committed one.
  cp "$ROOT_DIR/scripts/stamp-release-inputs.sh" "$WORKTREE/scripts/"
  cp "$ROOT_DIR/.husky/pre-commit" "$WORKTREE/.husky/"
  echo "# changed by a test" >> "$WORKTREE/scripts/install.sh"
  git -C "$WORKTREE" add scripts/install.sh
}

git -C "$ROOT_DIR" worktree add -q --detach "$WORKTREE" HEAD
ULOOP_RELEASE_TRIGGER_BASE=$(git -C "$WORKTREE" rev-parse HEAD)
export ULOOP_RELEASE_TRIGGER_BASE

stage_installer_change
(cd "$TMP_DIR" && sh "$WORKTREE/scripts/stamp-release-inputs.sh")
assert_installer_change_is_marked "The script"

stage_installer_change
(cd "$WORKTREE" && sh .husky/pre-commit)
assert_installer_change_is_marked "The commit hook"

echo "stamp-release-inputs tests passed."
