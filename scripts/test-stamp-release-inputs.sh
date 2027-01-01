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
  staged=$(git -C "$WORKTREE" diff --cached --name-only --diff-filter=A)
  case "$staged" in
    cli/dispatcher/release-triggers/*) ;;
    *)
      echo "The script did not stage a dispatcher marker. Staged: $staged" >&2
      exit 1
      ;;
  esac
  case "$staged" in
    *cli/project-runner/*)
      echo "The script marked the project runner, which the installer does not reach. Staged: $staged" >&2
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

assert_hook_refuses() {
  before=$(git -C "$WORKTREE" write-tree)
  if (cd "$WORKTREE" && sh .husky/pre-commit >"$TMP_DIR/hook-output" 2>&1); then
    echo "The commit hook accepted a change without its marker: $1" >&2
    exit 1
  fi
  if ! grep -q 'run `scripts/stamp-release-inputs.sh`' "$TMP_DIR/hook-output"; then
    echo "The commit hook failed for another reason than the missing marker: $1" >&2
    cat "$TMP_DIR/hook-output" >&2
    exit 1
  fi
  if [ "$(git -C "$WORKTREE" write-tree)" != "$before" ]; then
    echo "The commit hook changed what is staged: $1" >&2
    exit 1
  fi
}

stage_installer_change
assert_hook_refuses "staged change"

# `git commit -a` and `git commit <file>` hand the hook an index of their own, and the usual one lacks the change.
cp "$(cd "$WORKTREE" && git rev-parse --git-path index)" "$TMP_DIR/index"
git -C "$WORKTREE" reset -q
GIT_INDEX_FILE="$TMP_DIR/index"
export GIT_INDEX_FILE
assert_hook_refuses "change in the index of the commit"
unset GIT_INDEX_FILE

stage_installer_change
merge_head=$(cd "$WORKTREE" && git rev-parse --git-path MERGE_HEAD)
git -C "$WORKTREE" rev-parse HEAD > "$merge_head"
if ! (cd "$WORKTREE" && sh .husky/pre-commit); then
  echo "The commit hook judged a merge, which holds the changes of the other side as well." >&2
  exit 1
fi
rm -f "$merge_head"

(cd "$TMP_DIR" && sh "$WORKTREE/scripts/stamp-release-inputs.sh")
assert_installer_change_is_marked
(cd "$WORKTREE" && sh .husky/pre-commit)

echo "stamp-release-inputs tests passed."
