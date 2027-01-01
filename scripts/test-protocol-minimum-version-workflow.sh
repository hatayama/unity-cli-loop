#!/bin/sh
set -eu

ROOT_DIR=$(CDPATH= cd "$(dirname "$0")/.." && pwd)
BUILD_WORKFLOW="$ROOT_DIR/.github/workflows/build-and-test.yml"

assert_contains() {
  file=$1
  expected=$2
  if ! grep -F -- "$expected" "$file" >/dev/null 2>&1; then
    echo "Expected $file to contain: $expected" >&2
    exit 1
  fi
}

test_pull_request_guard_fails_on_minimum_version_omission() {
  assert_contains "$BUILD_WORKFLOW" "      - name: Check protocol minimum version bump"
  assert_contains "$BUILD_WORKFLOW" "        if: github.event_name == 'pull_request' && !(startsWith(github.head_ref, 'release-please--branches--') && (github.event.pull_request.user.login == 'github-actions[bot]' || github.event.pull_request.user.login == 'release-please[bot]'))"
  assert_contains "$BUILD_WORKFLOW" "          GH_TOKEN: \${{ github.token }}"
  assert_contains "$BUILD_WORKFLOW" '        run: go run ./cmd/check-protocol-minimum-version --base "origin/${{ github.base_ref }}" --head HEAD'
}

test_release_pr_guard_fails_on_stale_dispatcher_minimum() {
  assert_contains "$BUILD_WORKFLOW" "      - name: Check dispatcher minimum version"
  assert_contains "$BUILD_WORKFLOW" "        if: github.event_name == 'pull_request' || github.event_name == 'workflow_dispatch'"
  assert_contains "$BUILD_WORKFLOW" "        run: go run ./cmd/check-dispatcher-minimum-version"
}

test_pull_request_guard_fails_on_minimum_version_omission
test_release_pr_guard_fails_on_stale_dispatcher_minimum
