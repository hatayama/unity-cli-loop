# Glossary

Ubiquitous language for Unity CLI Loop. Code identifiers, docs, commit messages, and reviews
should use these terms with the meanings defined here.

## Naming policy

Public package, assembly, and extension API identifiers are never renamed as part of
terminology cleanup (see the repository guidelines). When an internal identifier conflicts
with this glossary, prefer renaming the internal identifier; when a public identifier
conflicts, keep the identifier and document the mismatch here instead.

## Known Naming Debt (Public API, Kept by Policy)

The following public identifiers are kept by policy even though their names do not fully
match the current glossary:

- `UnityCliLoopConstants.COMMAND_NAME_AWAIT_PAUSE_POINT` and
  `UnityCliLoopConstants.COMMAND_NAME_PAUSE_POINT_STATUS` are used as tool catalog names,
  not internal bridge commands.
- The skill target types `SkillsTarget`, `SkillSetupTargetInfo`, and
  `ToolSkillSynchronizer.SkillTargetInfo` describe related concepts at different layers,
  but they remain public package identifiers.
- Several first-party tool UseCases implement `IUnityCliLoop*Service` interfaces. The names
  are preserved because renaming public identifiers is outside terminology cleanup; removing
  the pass-through interfaces would be a separate structural refactor.
- `HotReloadResponse.ActivePatchTotal` counts patched methods and added members only. Types a
  reload introduced are live changes but are reported separately in
  `ActiveIntroducedTypeTotal`, because callers read `ActivePatchTotal` against `PatchedTotal`.
  The `--status` heading and the "still active" refusal suffix count both kinds.

## Terms

### Tool

A unit of Unity-side functionality exposed to the CLI, implemented as an
`IUnityCliLoopTool` and registered in the tool registry. Each tool maps to one CLI command
an agent can run (for example `compile`, `get-logs`, `run-tests`). Tool names use
`UnityCliLoopConstants.TOOL_NAME_*` constants.
A custom tool is written as a class, or as one static method that `MethodTool` stands for in
the registry. Both are tools, and the same rules apply to them.

### Internal bridge command

A CLI-only request handled inside the Unity package that must not appear in the
extension-facing tool registry (for example `get-version`, `get-compile-status`).
Routed by `InternalBridgeCommandRouter`; names use `UnityCliLoopConstants.COMMAND_NAME_*`
constants. The exceptions are `get-editor-status` and `cancel-running-tool`:
`UnityCliLoopExecutionRouter` answers them before switching to the Editor main thread, without
going through `InternalBridgeCommandRouter`, because `uloop status` and `uloop cancel` must
answer while that thread is blocked.
Anything an end user or third-party extension should call is a tool, not an internal bridge
command.

### Native command

A command the Go CLI implements itself, without going through a Unity tool (`launch`,
`compile-check`, `skills` and the rest). `clicore.NativeCommands` is the single list of them and
records for each whether the dispatcher answers it (dispatcher-owned) or the project runner does
(runner-owned). The Unity package repeats the names in `CliReservedNames`, to refuse a tool that
could never be reached; a Go test keeps the two equal.

### Server

The local IPC endpoint hosted inside the Unity Editor by the package
(`UnityCliLoopBridgeServer`) — a Unix domain socket on macOS/Linux, a named pipe on
Windows, never TCP (`BridgeTransportEndpoint`). It accepts short-lived sessions from the
CLI, dispatches JSON-RPC requests to tools and internal bridge commands, and reports
editor readiness.

### CLI

The `uloop` command-line interface as a whole — the user-facing entry point that talks to
the server over local IPC. Physically it consists of two Go binaries: the dispatcher and
the project runner.

### Dispatcher

The globally installed `uloop` binary. It resolves the target Unity project, ensures the
pinned project runner release is installed (downloading it when needed), keeps itself
up to date with a periodic self-update to the newest release plus the pin's
`minimumDispatcherVersion` floor, and delegates command execution
to the project runner. Released via release-please from `cli/dispatcher/`.

### Project runner

The per-project CLI binary that implements the actual commands and speaks the IPC protocol
with the Unity package. Its release is selected by the pin's `projectRunnerVersion`, so a
project always runs the runner generation its package was built against. Released via
release-please from `cli/project-runner/`.

### Pin

`Packages/src/project-runner-pin.json` (mirrored byte-identically to
`.uloop/project-runner-pin.json`), the single source for cross-component version
requirements: `projectRunnerVersion` (stamped by release-please) and
`minimumDispatcherVersion` (the manually maintained dispatcher floor). The pin evolves
additively only — existing fields are never deleted or renamed.

### Version hold

The setting `uloop update --to-version <version>` records in the user's config directory
(`dispatcher-version-hold.json`) to keep the dispatcher on that release: while it exists,
the dispatcher's periodic self-update does not run. Plain `uloop update` removes it. It is
unrelated to the project runner [pin](#pin) — never call it a pin.

### Protocol version

The integer IPC contract generation declared on both sides: `protocolVersion` in
`cli/common/clicontract/contract.json` and `CliConstants.REQUIRED_CLI_PROTOCOL_VERSION`
in the package. The runtime gate requires exact equality; both are bumped together only
when the wire format breaks compatibility.

### Skill

A generated instruction document that teaches an AI agent how to use a `uloop` command.
Skill sources live in the package; the copies under `.agents/` and `.claude/` are
generated and must not be edited directly.

A skill is also the single source of truth for the tool and parameter descriptions the CLI
prints. `--help` and `uloop list` read the parameter table out of the installed package's
skill at render time, and the embedded catalog (`cli/common/tools/default-tools.json`) is
generated from those same tables. Descriptions are therefore edited in the skill and nowhere
else.

### Comparable skill file

A file inside a skill directory that takes part in the installed-vs-source comparison deciding
whether a skill is `installed` or `outdated`. Files in subdirectories (`references/`, scripts,
and so on) are always comparable because the skill ships them. At the skill directory root only
Markdown files (`.md`, case-insensitive) are comparable; other tools may place their own metadata
files there and those must not make an up-to-date skill report as outdated. `.meta`, `.DS_Store`,
and `.gitkeep` are excluded everywhere (Go: `shouldSkipSkillFile`, Editor:
`SkillSetupFileExclusion`). `SKILL.md` is always compared.

The rule lives in `SkillInstallLayout.IsComparableSkillFile` (Editor) and in
`isComparableSkillFile` in `cli/dispatcher/internal/dispatcher/skills_display.go` (CLI target
mode). Dir mode (`--output-dir`) walks only source-owned entries and is governed by
`docs/adr/0004-dir-mode-evidence-gated-ownership.md` instead.

Both implementations are verified against `tests/contracts/skill_status_contract.json`; change
the contract first when the rule changes.

### Skill target

A destination agent environment into which skills are installed (for example Claude Code,
Codex CLI). Each target defines where its skill copies live and which folder layout it uses.

### Skill install root

The directory whose agent directories (`.claude/skills`, `.agents/skills`, ...) receive
project-local skills: the Unity project root (`unity`, the default) or the root of the Git
repository that contains it (`git`, the nearest ancestor of the Unity project root, inclusive,
holding a `.git` directory or file). The Editor saves the choice in
`.uloop/settings.skills.json`, which a team can commit to share it; `uloop skills` follows it
and `--root` overrides it for one invocation. Only the destination moves — skill sources and tool settings always come from the
Unity project root. Distinct from the *project root*, which always means the Unity project.

### UseCase

An Application-layer orchestration class that coordinates one tool execution flow across
domain services and infrastructure ports. UseCases contain no UI and no direct Unity
editor state access; they are the only layer that sequences multi-step tool work.

### Game view mode

Which view the Game tab shows: the Game view or the Device Simulator, the choice the Game /
Simulator dropdown in the Game view toolbar makes. The first-party tool `game-view-mode` reports
the current mode, or replaces the tab in place with the other one the same way the dropdown does. When it switches to the Simulator it rotates the simulated device to
match the Game view's orientation as far as Player Settings allow, and `--device` shows a named
device there, implying the Simulator mode when no target is given. It never changes the play state;
`control-play-mode` does that.

### Pause point

A registry entry (`UloopPausePointRegistry`) that freezes PlayMode when a specific code path
is reached, then reports execution state through `await-pause-point`/`pause-point-status`.
A pause point is enabled either by a hand-written `UloopPausePoint.Pause(id)` marker call, or
as a source pause point resolved from a `--file`/`--line` location with no source edit.

### Source pause point

A pause point enabled by `enable-pause-point --file <path> --line <N>` instead of a marker
`Id`. `SourcePausePointResolver` maps the file and line to a patch location over the
method's portable PDB, and `SourcePausePointPatcher` injects the capture call at that
instruction via a Harmony transpiler — no source edit or recompile is required. Source
pause points are removed automatically on `clear-pause-point`/`ClearAll` and are dropped by a
script compile or domain reload unless enabled with `--persist`, which re-arms them after the
reload.

### Line basis

The `LineBasis` field of a successful source pause point enable, naming the coordinates
`--line` was resolved in. `EditedFile` means the line was read as a line of the file on disk
(mapped onto the verified source snapshot, or inside a hot-reload patched body), so
`ResolvedLine` matches the editor. `LastCompiledSource` means the file had no verified source
snapshot, so `--line` was used as a compiled line number and may not match the editor. See
`docs/adr/0008-pause-point-line-is-edited-file-line.md`.

### Captured variable

One local, parameter, or `this` instance field snapshotted at the moment execution reaches
a pause point, represented by `UloopCapturedVariable` internally and exposed as
`CapturedVariables` in tool and status responses. Its `Scope` is `Local`, `Parameter`, or
`InstanceField`; `UnityEngine.Object` values additionally carry `UnityObjectKind`,
`UnityObjectPath`, and `UnityObjectInstanceId`. The snapshot is taken before the resolved
line executes, and `CapturedVariablesTruncated` reports whether the length or count cap
clipped any evidence.

### Watch expression

One C# expression registered with `enable-watch` and evaluated once per paused frame, whose
bounded value history is read back with `get-watch-values`. Watch expressions are stored in
Editor session state and are restored — recompiled and re-registered — after a domain reload,
including the reload a `uloop compile` or a Play entry with Domain Reload enabled
causes; they are lost when the Editor process exits. Value history does not cross a
reload: a restored watch starts from a new baseline.

### Track

One `record-video --track` spec (`<path>:<Type>.<member>...`) and the values it reads from
a scene object on every captured frame of a recording. Unlike a watch expression, a track is
not C#: the type and member chain are resolved from metadata before the recording starts, and
only fields and a fixed allowlist of engine properties are read, so no project code runs. Its
values are drawn in a band below the game image in the video and reported per frame
(`Values`, `ValueIssues`) and per recording (`Tracks`).

### Slow frame

A frame of Play Mode whose game work on the main thread took longer than `profile --slow-frame-ms`. The work is
the time of Unity's `PlayerLoop` without waits for the frame rate limit or the display, so neither the Editor nor
an idle game makes a frame slow. `profile` groups slow frames by their **cause**: the path of calls that take most of
the frame, without the engine's names for the stages of a frame.

### Compile check

The dispatcher-owned native command `compile-check`. It compiles the project's C# offline by
replaying the response files of the last Unity build through the C# compiler bundled with the
Editor install. It never launches or contacts the Editor, and nothing it produces is loaded by
Unity. When the project moved in a way the last build cannot describe, it refuses with
`COMPILE_CHECK_UNITY_BUILD_REQUIRED` rather than guess. It is a hidden command: routable by
name, but left out of `--help`, `uloop list`, shell completion and skill installs until its place
beside `uloop compile` is settled. See `docs/compile-check.md` and
`docs/adr/0018-compile-check-is-its-own-command-and-is-shown.md`.

### Hot reload

The first-party tool `hot-reload` that replaces method bodies in a running Unity Editor
from edited project source files without a domain reload. It transforms each editable
method into a static shim, compiles that shim against publicized references, loads the
shim assembly, and transplants the shim IL into the original method via a Harmony
transpiler (`io.github.hatayama.uloop.hot-reload`). Patches are static Editor state and
disappear on domain reload by design; a later `uloop compile` converges to the same
source behavior. Hot reload targets Play entry without a domain reload; with Domain Reload
enabled on Play entry it only announces the loss and brings changes back on a re-apply. See
`docs/adr/0009-hot-reload-targets-play-mode-without-domain-reload.md`.

### Reload on save

The mode of hot reload in which scripts saved in Play Mode go live without a command. Off by
default, switched for one user of one project with `uloop hot-reload --on-save` or in the settings
window. While it is on, a command waits until the edits saved before it are live. See
`docs/adr/0030-saved-edits-go-live-by-comparison-and-commands-wait-for-them.md`.

### Saved edit

A change of a script that is on disk but not in the last compile. It is live once hot reload has
applied it. `SavedEdits` in a tool response says which scripts went live since the last response
and which have edits that are not live.

### Source snapshot

A per-assembly byte-exact copy of project source files under
`Library/UloopHotReload/SourceSnapshot/<assemblyName>-<mvid>/`, captured after domain
reload. Hot reload adopts a snapshot as the edited-method baseline only when its bytes
match the corresponding portable-PDB document checksum for that source file; otherwise
the file falls back to patching every editable method.

### Metadata name

The ECMA-335 spelling of a type as Cecil and the transform worker emit it: namespace and
type joined with `.`, nested types joined with `/` (`Example.Outer/Inner`). Introduced-type
descriptors, worker method keys, and added-field keys carry this form.

### Reflection name

The CLR spelling that `Type.FullName` returns and `Assembly.GetType` accepts: nested types
joined with `+` (`Example.Outer+Inner`). Anything compared against a live `Type`, or shown
to an agent as a `FullName` to look up, must be converted to this form at the boundary
where the metadata name leaves the worker.

### Shim

A generated static method that mirrors an edited user method body for hot reload. For an
instance method, the shim is a static method whose first parameter is the original
instance (`__uloopInstance`) so IL argument slots match the original method and the body can be
transplanted without rewriting call/load slots. Prefix wrappers are not generated.

### Shim registration

The per-file record hot reload publishes after a successful apply so pause points can
resolve against the patched code: the shim assembly and portable-PDB bytes plus, for
each patched method, its shim `MethodBase`, source line range, and whether the patch is
a delegation (held by the file's `HotReloadFileGeneration`, exposed through
`HotReloadPausePointCoordination`). A file's registration is replaced by the next
hot-reload generation, and a method's entry is removed when its patch is reverted;
consumers treat a missing entry as "cannot re-target", never as an error.

### Re-target

Moving an armed source pause point's instrumentation to follow a hot-reload patch
transition without changing the marker's identity or registry state. On apply, the
marker's requested file and line are re-resolved against the new shim registration and
the capture call is re-injected into the patched body; on revert, the same request is
re-resolved against the compiled assembly. A marker that re-targets onto a patched body
reports `RetargetedToHotReloadPatch: true`; one that cannot be re-targeted is suppressed
(`SuppressedByHotReload: true`, with a reason) until a later transition or
`uloop compile` makes its line resolvable again.

### Publicized reference

A Cecil-rewritten copy of a project assembly under `Library/UloopHotReload/PublicizedRefs/fmt2/`
in which every type and member is public — except field-like event backing fields, which stay
non-public so shim compilation does not see both the event and its same-named backing field
(CS0229). A project assembly other than the edited one that grants the edited assembly no
internals is copied under `Library/UloopHotReload/PublicizedExternalRefs/fmt1/` instead, where its
top-level internal types and its private, internal and private protected members stay as they
are, so shim compilation sees no more of it than the edited assembly's own compile did, apart from
protected members and nested types. Hot reload uses these copies only as compile-time
references for shim compilation so private/internal member access type-checks; they are
never loaded into the Editor domain as the runtime identity of the target types.
