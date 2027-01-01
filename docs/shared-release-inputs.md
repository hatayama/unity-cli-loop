# Shared release inputs and triggers

The dispatcher is released through release-please like the project runner and
the Unity package: `cli/dispatcher/dispatchercontract/dispatcher-contract.json`
`dispatcherVersion` and `cli/dispatcher/CHANGELOG.md` are stamped by
release-please release PRs. Never bump `dispatcherVersion` by hand (the one
exception is a version series realignment; see
`docs/version-series-realignment.md`).

release-please attributes a commit to a component only when the commit touches
that package root (`Packages/src/`, `cli/dispatcher/`, `cli/project-runner/`).
Shared release inputs living outside those roots therefore need explicit
trigger updates in the same PR:

- Common module sources (non-test `cli/common/**/*.go`, `cli/common/go.mod`, `cli/common/go.sum`) must be
  accompanied by changes under both `cli/project-runner/` and `cli/dispatcher/`.
- Installer scripts (`scripts/install.sh`, `scripts/install.ps1`) must be accompanied by a
  change under `cli/dispatcher/`, because installers ship as dispatcher release assets.
- The embedded tool catalog (`cli/common/tools/default-tools.json`) is the one
  non-Go shared input: structural changes count; description-only regenerations
  do not, because the CLI reloads descriptions from SKILL.md at run time and
  the embedded text is only a help-text fallback: outside a project, or inside
  one when SKILL.md has no entry for the item.

Stage the change, run `scripts/stamp-release-inputs.sh`, and commit without
naming files. The script stages a marker file under `release-triggers/` in each
package root that the branch's change reaches, and removes the markers of earlier
changes. A branch needs this once: run the script again only when the check asks
for it. When the pull request does not target `main`, set
`ULOOP_RELEASE_TRIGGER_BASE` to its target, for example `origin/v3-beta`, for the
script and for the commit.

The pre-commit hook refuses a commit whose markers are missing. It does not judge
merge commits, and `git revert` and `git cherry-pick` run no pre-commit hook;
there pull request CI is the check. It runs `check-release-triggers` and fails when a change reaches a package root
without a change there; the removal of a marker does not count as one. The script,
the hook and CI follow `releaseTriggerRules` in
`cli/release-automation/internal/automation/release_trigger_guard.go`.

Nothing reads a marker; only the commit that adds it counts. Each marker has a
random name, so branches that change shared inputs at the same time merge without
a conflict. Never edit one by hand.

## Trigger scoping stops at package granularity

Trigger rules resolve which components a shared input reaches by package, not by
symbol: within a shared-list package, every non-test Go change triggers both
components regardless of which one can actually execute the changed code. A
change reachable from only one component therefore still releases both — that is
expected behaviour, not accidental churn. Before proposing finer scoping to
remove the resulting no-op releases, read
`docs/adr/0003-release-trigger-scoping-granularity.md`: the gap is deliberate,
and both finer alternatives are recorded there with their reversal conditions.
