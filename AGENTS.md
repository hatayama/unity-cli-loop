## Architecture Overview

This project provides a **CLI tool (`uloop`)** that communicates with Unity Editor over local IPC
(a Unix domain socket on macOS/Linux, a named pipe on Windows — not TCP).
AI agents interact with Unity through `uloop` CLI commands (e.g., `uloop get-logs`, `uloop compile`).
The Unity Editor side hosts a local project IPC server that accepts short-lived CLI command sessions.

## Repository Map

Directory-level responsibilities. Kept deliberately coarse — check the directory itself for file-level detail.

- `Packages/src/` — the Unity package (C#). Each first-party tool lives in `Editor/FirstPartyTools/<Tool>/` with its implementation and agent skill (`Skill/SKILL.md`, optional `Skill/references/`).
- `Packages/src/Editor/CliOnlyTools~/<Tool>/Skill/` — skills for CLI-only commands (launch, pause-point, etc.) that have no Unity tool class. Tilde-suffixed folders are ignored by Unity, so files there need no `.meta`; files under `FirstPartyTools` do (run `uloop compile` to let Unity generate them).
- `Assets/` — the development/test Unity project, including custom-command samples under `Assets/Editor/CustomCommandSamples/`.
- `Assets/RegressionHarness/<TrapName>/` — permanent manual repro scenes for verification-round "traps" (pause-point, simulate-keyboard, physics callbacks, etc.), paired with a driver script under `scripts/regression-harness-<trap-name>.sh`. See `docs/regression-harness.md`.
- `cli/dispatcher/` — the globally installed `uloop` entry command (also owns `uloop skills install` and skill syncing).
- `cli/project-runner/` — the per-project CLI runner that talks to the Unity-side IPC server.
- `cli/common/` — Go modules shared by dispatcher and project runner. Tool parameter schemas live in `cli/common/tools/default-tools.json`; skill discovery in `cli/common/skillscan/`.
- `cli/release-automation/` — Go logic backing GitHub Actions release/CI workflows.
- `tools/UnityCliLoop.DeadCodeScanner/` — the C# dead-code scanner described below.
- `docs/` — reference docs for the rules in this file. `docs/adr/` holds architecture decision records: read the relevant one before reopening a settled design question, and note its stated reversal condition rather than relitigating from scratch.
- `dist/` — locally built development binaries (`dist/darwin-arm64/uloop`, etc.); never committed.
- `.claude/`, `.agents/` — generated skill copies; never edit directly (see Generated Skill Files).
- `.uloop/` — runtime state and command outputs (screenshots, test results, hierarchy dumps).

Do not rename public package, assembly, or extension API identifiers as part of cleanup-only changes.

Use the terms in `docs/glossary.md` with the meanings defined there — in code identifiers, docs,
commit messages, and reviews alike. Tool, internal bridge command, server, dispatcher, project
runner, pin, protocol version, skill, and pause point all have exact meanings there. When an
internal identifier conflicts with the glossary, rename the identifier; when a public one does,
keep it and record the mismatch in the glossary instead.

Enum-valued CLI parameters keep the casing of the C# enum member behind them. Members that
name a Unity concept keep Unity's spelling (`EditMode`, `KeyDown`, `GameView`); an enum whose
members are all single-word CLI-own values uses lowercase members (`start`, `low`, `exact`);
an enum with any multi-word or Unity-derived member keeps PascalCase throughout. Go-only
options use lowercase kebab-case. Rules and rationale: `docs/adr/0006-enum-value-casing.md`.

Comments in the code, commit messages, PR titles, and PR descriptions must all be written in English.

Every test method must have a short comment that states what behavior the test verifies.

## CLI / Unity Package Compatibility

Runtime compatibility between the Unity package and the native CLI is gated on an integer
protocol version. `protocolVersion` in `cli/common/clicontract/contract.json` and
`CliConstants.REQUIRED_CLI_PROTOCOL_VERSION` must always stay equal — never bump one alone,
and bump them (together, in the same PR) only when the IPC wire format becomes incompatible
between generations; ordinary features and fixes must not bump it. Release version fields
(`projectRunnerVersion`, `dispatcherVersion`, changelogs) are stamped by release-please only —
never edit them by hand in a feature PR (sole exception: the documented version-series
realignment; see `docs/version-series-realignment.md`). Bump criteria and release sequencing:
`docs/protocol-version.md`.

## Project Runner Pin

`Packages/src/project-runner-pin.json` (mirrored byte-identically to
`.uloop/project-runner-pin.json`) is the single source for cross-component version
requirements. `minimumDispatcherVersion` is the only manually maintained field — raise it only
when the package genuinely needs a newly published dispatcher. All other fields are stamped by
automation; never edit them by hand. The pin evolves additively only — never delete or rename
an existing field. Field reference and rationale: `docs/project-runner-pin.md`.

## Generated Skill Files

Do not directly edit skill files under the project-root `.agents/` or `.claude/` directories.
These files are generated copies. Update the source skill definitions instead, then regenerate the copies.

- Sources: `Packages/src/Editor/FirstPartyTools/<Tool>/Skill/SKILL.md` and `Packages/src/Editor/CliOnlyTools~/<Tool>/Skill/SKILL.md` (plus each skill's `references/` files, which are copied along with it).
- Regenerate: `dist/darwin-arm64/uloop skills install --claude --agents` from the project root, substituting the binary for your platform (e.g. `dist/windows-amd64/uloop.exe` on Windows, `dist/linux-amd64/uloop` on Linux). Only `.claude/` and `.agents/` are tracked in git; other targets are local-only.

Every `SKILL.md` must stay at or under 8,000 bytes as a whole file (frontmatter included):
8,000 bytes is the strictest skill-injection cap in the Codex source, and released Codex
builds silently truncate large skill bodies when injecting them into the model prompt.
Move detail into `references/` files beside the skill instead of growing the body. CI fails
the pull request via the `check-skill-size` step in `build-and-test.yml`; after editing any
skill, run it locally from `cli/release-automation` with
`go run ./cmd/check-skill-size --root "$(git rev-parse --show-toplevel)"`.

## Generated Tool Catalog

`cli/common/tools/default-tools.json` is generated from the skill parameter tables — it is what
`--help` and `uloop list` print when no project cache is available, and its descriptions must never
be hand-edited. When you change a parameter table or a tool description in
`Packages/src/Editor/FirstPartyTools/<Tool>/Skill/SKILL.md` or
`Packages/src/Editor/CliOnlyTools~/<Tool>/Skill/SKILL.md`, run `scripts/sync-tool-docs.sh` and
include the regenerated catalog in the same commit. `go run ./cmd/sync-tool-docs --check` in
`cli/release-automation` reports drift without writing, and CI runs it.

Generation fails when a table and the schema disagree: a visible option with no row, or a row
matching no accepted option. Fix the table or the schema — do not work around the generator.

Enable the repository hooks once per clone with `git config core.hooksPath .husky`; the pre-commit
hook then regenerates the catalog for you when a skill file is staged.

## CI Automation Language

Write GitHub Actions and release automation logic in Go when it needs JSON parsing, workflow polling, state transitions, or non-trivial branching.
Shell scripts are acceptable only as thin wrappers or simple command sequences.

Remote actions in workflow files must be pinned to full 40-character commit SHAs — version tags
such as `actions/checkout@v6` are rejected by CI. Before adding or updating any `uses:` ref, read
`docs/github-actions-security.md` (SHA resolution for nested action paths, the `setup-go` cache
ban on pull-request workflows, and the Unity license guard on cache steps).

## Shared Release Inputs and Triggers

All three components release through release-please; `dispatcherVersion` and component
changelogs are stamped by release PRs — never bump them by hand (sole exception: the
documented version-series realignment; see `docs/version-series-realignment.md`). Changes to shared release
inputs outside the package roots (non-test `cli/common/**` sources, `scripts/install.sh`,
`scripts/install.ps1`, and structural changes to the embedded tool catalog `cli/common/tools/default-tools.json`) need matching trigger changes and a `scripts/stamp-release-inputs.sh`
run in the same PR; description-only catalog regenerations are exempt. CI (`check-release-triggers`) fails otherwise. Rules and rationale:
`docs/shared-release-inputs.md`.

release-please opens one release pull request per component; merge the dispatcher one first, then
the project runner one. The unity-package one stays draft and is merged only by automation once both
are published — never merge it by hand. Details:
`docs/dispatcher-pin-release-order.md`.

## Broken CLI Releases

When a native CLI release has a tag commit that differs from the `sourceRepositoryDigest` in its
asset attestations, the dispatcher refuses to download it. Roll forward to the next version —
never retag, rerun, or otherwise revive the broken one; a new run can only attest its own head
commit. Diagnosis commands, the narrow conditions under which rerunning *is* valid, and the
roll-forward procedure are documented in `docs/release-recovery-runbook.md`.

## Windows Compatibility Guardrails

Most day-to-day development happens on macOS, but this project must keep working on Windows.
Before changing scripts, skill files, generated-file synchronization, path handling, or text
parsing, read `docs/windows-compatibility.md` (encoding, line endings, path separators,
PowerShell validation). Add a regression test whenever a fix depends on encoding, line endings,
or separator normalization — a passing macOS test alone is not enough for these cases.
On Windows, an abrupt dispatcher exit or `UNITY_NOT_REACHABLE` can be Microsoft Defender
quarantining `uloop.exe` rather than an IPC problem; the verification and recovery
procedure is in `docs/windows-compatibility.md`.

## Package Manager Distribution

The Homebrew tap (`hatayama/homebrew-tap`) is updated by release automation —
never edit the tap formula by hand. Channel policy, secrets, and the planned
winget rollout live in `docs/package-manager-distribution.md`.

OpenUPM republishes the signed tarball each Unity package release carries. Only
`unity-package-release.yml` creates that release, and only after signing, because a
published release is immutable — never create or publish it by hand. Signing credentials,
the pinned UPM CLI checksum, and recovery steps live in `docs/unity-package-release.md`.

## Dead Code Scanner

Before deleting apparently unreferenced C# code, or before adding comments explaining why an
apparently unreferenced type must stay, run the scanner and interpret its output conservatively
as described in `docs/dead-code-scanner.md` (commands, and what `KeptByUnityOrReflection` /
`PublicCandidate` do and do not prove).

## Code Complexity

The repository-wide maximum cyclomatic complexity is 15, enforced by `cyclop` for Go and CA1502
for C#. The `Code Complexity` workflow fails the pull request when findings exceed that
threshold. When you touch a reported function, reduce its complexity before adding behavior.
Commands and the five places the threshold is declared: `docs/code-complexity.md`.

## File Length

The repository-wide maximum production file length is 500 SLOC, counted by the
file-length checker after dropping comments and blank lines. The `File Length
Report` job fails the pull request when findings exceed that limit.
When you touch a reported file, split it before adding behavior. Commands, the
exclusion list, and the two places the threshold is declared:
`docs/file-length.md`.

## Test Coverage

Go statement coverage per CLI module may not fall more than 0.1 point below the
figures in `coverage-baseline.json`; the Linux `build-cli` job fails the pull
request otherwise.
When your tests lift a module a point or more, the job summary suggests a new
figure; raise it in the same pull request. Never lower a figure without a reason
in the pull request description. C# coverage is measured nightly in the Unity
2022.3 EditMode leg and posted to the `coverage-trend` issue; it warns but never
gates. What is measured and how to run it locally: `docs/coverage.md`.

## Nested Type Name Forms

A nested type has three spellings, and a name that crosses a boundary between them silently
fails to match: Cecil / worker metadata names nest with `/` (`Outer/Inner`), CLR reflection
names (`Type.FullName`, `Assembly.GetType`) nest with `+` (`Outer+Inner`), and Roslyn display
strings and C# source nest with `.` (`Outer.Inner`). Every value that leaves the transform
worker or a Cecil reader is a metadata name; every value handed to reflection or compared
against `Type.FullName` must be the reflection form. Convert at the boundary where the value
changes world, never at the point of use, and never split or end-match a name on one
separator only — a matcher that sees `.` and `+` but not `/` never matches a nested type
that came from the worker. When you add a conversion, add a test with a nested type; a
top-level-only test passes with the conversion missing. Definitions: `docs/glossary.md`
("Metadata name", "Reflection name").

## Asmdef Reference Policy

Assembly definitions under `Packages/src` may only reference each other in the directions the
package architecture allows: no tool references another tool, shared tool utilities
(`FirstPartyTools.Common.*`) stay below `Application`, and no layer references an outer layer.
The `Check asmdef reference policy` step in `build-and-test.yml` and the pre-commit hook fail on
a forbidden reference. Prefer removing the reference (promote to Common, or invert it through a
`ToolContracts` port); only when that must wait, add the edge with a reason to
`tools/asmdef-policy-allowlist.json`. Categories, rules, and remedies: `docs/asmdef-policy.md`.

## Native Go CLI Validation

When running `uloop` commands for this project during CLI development, do not use the `uloop`
resolved from `PATH`. Run this checkout's built development binary (rebuilt after relevant CLI
source changes) so validation uses the code under review:

```bash
dist/darwin-arm64/uloop compile --project-path "$(git rev-parse --show-toplevel)"
```

Substitute the binary for your platform (e.g. `dist/windows-amd64/uloop.exe` on Windows, `dist/linux-amd64/uloop` on Linux).

When an AI agent runs these dev-binary commands through a sandboxed shell, Unity IPC over the
Unix socket is denied with EPERM even though plain `uloop ...` may appear to work: the sandbox
exclusion is matched against the command text, and which command shapes survive that matching
is not guessable from the outside. Read `docs/claude-code-sandbox.md` *before* running
dev-binary commands in that setting, not only once a "Unity not reachable" symptom appears. A
CLI predating the refusal report turns the same denial into an `i/o timeout`, which is what
made this cost a full investigation.

Before running a command with `--project-path`, confirm the path is the intended Unity project
for the current task — do not copy a sibling checkout path from another repository or session.

When changing Go source files under any Go module (`cli/common`, `cli/dispatcher`,
`cli/project-runner`, `cli/release-automation`), run `scripts/check-go-cli.sh` — the local
equivalent of Go CLI CI (format, vet, lint, tests, binary rebuild). Use `scripts/build-go-cli.sh`
to refresh `dist` binaries; they are git-ignored and must not be committed.

To validate an unreleased project runner from an external Unity project, set the
`ULOOP_PROJECT_RUNNER_PATH` environment variable to a locally built binary — it overrides the
pin-based resolution entirely (see `docs/project-runner-pin.md`). Inside this checkout the
variable is not what makes a run use your build: `dist/<platform>/uloop` already takes the
runner built beside it, and no response field says which runner served a command. Read "Which
runner actually ran" in that document before concluding that a runner-side change does or does
not work.

`uloop compile-check` compiles the project's C# offline by replaying the last Unity build's Bee
response files through the Editor-bundled Roslyn compiler; it never contacts the Editor and its
output is never loaded by Unity. What it can and cannot detect, and why it sometimes refuses to
run, are in `docs/compile-check.md`.

## Tool-Side Logs (VibeLogs)

Before calling a BUSY error, a hang, or an unexplained `uloop` result undiagnosable, read the
tool's own logs in the Unity project the command ran against:
`<project>/.uloop/outputs/VibeLogs/unity_vibe_YYYYMMDD.json` (Editor side) and
`cli_vibe_YYYYMMDD.json` (CLI side). They are written only when `ULOOP_DEBUG` is set, the file
date is UTC, and they survive git resets. A `*_start` entry with no matching `*_complete` is the
first thing to look for behind BUSY. Details: `docs/vibe-logs.md`.

## Unity Freeze Prevention

Unity EditMode tests can freeze the Editor. `uloop` is single-flight per Editor: a command sent
while another is still running waits for it to finish and then runs, so two `uloop run-tests` runs
never overlap in one Editor. One stderr line says what it waits for. After 10 minutes of waiting
(10 seconds when Play Mode is paused under the running command) it fails with a BUSY error; then
find out why the running command does not finish — do not retry in a loop. Rules:
`docs/adr/0027-a-command-waits-for-the-running-one.md`. Separate Unity projects run in
separate Editors and do not block each other. Before adding or modifying Unity EditMode
tests (especially anything touching async execution, cancellation, threads, or dynamic-code
runtime paths), read `docs/unity-editmode-test-guardrails.md` and follow its rules. If a new
test makes `uloop run-tests` stall, remove or disable it instead of retrying the suite. If
Unity freezes or stops responding to `uloop`, restart the Editor with `uloop launch -r`.
CI runs the full EditMode suite on a schedule (and on a manual `workflow_dispatch` of
`unity-editmode-tests.yml`); that scheduled run is the full-suite gate. Pull-request CI and local
pre-commit verification do not run the full suite — it takes far too long. Before a commit or
pull request, run only the tests that cover the code you changed, scoped with
`--filter-type class` / `--filter-value <TestClass>` (`regex` for a few classes, `assembly` for
one test assembly). Run the full unfiltered suite locally only when the change touches shared
test infrastructure or a reviewer explicitly asks for it.
