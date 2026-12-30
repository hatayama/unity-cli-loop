# run-tests --affected

Runs the tests that the changed files can affect and leaves out the others. Use it after an edit when the whole suite takes too long to run every time.

```bash
uloop run-tests --affected                        # what differs from the last commit
uloop run-tests --affected --since origin/main    # what differs since the branch began
uloop run-tests --affected --list-only            # only list the tests
```

It runs EditMode and PlayMode tests, one mode after the other, with one answer (`references/both-modes.md`). `--test-mode EditMode` or `--test-mode PlayMode` limits it to one.

The selection is read from the code, so it can miss a test whose link to the change no code shows (see Limits). Run the whole suite before you merge or release.

## What it compares

Every file that differs from `HEAD`: edited, deleted, and new ones, staged or not, without the files that git ignores. With `--since <branch, tag, or commit>`, every file that differs from the commit where the current branch left that revision, so the commits of the branch count as well.

An edit counts until it is committed, also when its tests passed already. The project has to be in a git repository. Files outside that repository, such as a local package in one of its own, are not compared.

## What it selects

`uloop` compiles first and asks the Editor which script belongs to which assembly. It then selects whole test classes:

- **Scripts** are compared type by type. A type counts as changed when its code, its `using` directives, or the `#if` and `#define` lines it depends on differ. Comments, line breaks, `#region` names, and a move to another file do not count. A test class is selected when it changed or uses a changed type, directly or through other types: by name, as a base, as an attribute, through an extension method, through a string with the full name of the type, or by a search such as `TypeCache.GetTypesDerivedFrom`.
- **Scenes and assets**: A changed file below `Assets` or `Packages` that is not a script selects the classes that open or search for scenes or assets, whichever these are. A component, ScriptableObject, or UI element selects those that open scenes or assets that can hold scripts when it, or what it uses, changed, and also when scenes no longer find it, such as after it was removed, or moved to a script whose `.meta` file has another GUID.
- **Files that code names**: A string with the name or path of a changed file selects the classes that use the code around it, wherever the file is.
- **Assemblies**: A changed `.asmdef`, `global using`, or assembly attribute other than `InternalsVisibleTo` counts as a change to every type in the assembly.

A change to one of these can affect any test, so the whole suite runs:

- `ProjectSettings`, `Packages/manifest.json`, `Packages/packages-lock.json`, and the `package.json` of an embedded or local package
- An `.asmref`, `.rsp`, or `.additionalfile`, and a `.dll`, `.so`, `.dylib`, or `.bundle` plugin
- An `.asmdef` that is gone or that the Editor does not compile, and a removed script of an assembly that is gone too
- A submodule, a repository inside the repository, or a link, when it is below `Assets` or `Packages` or has a package of the project in it, because git does not say what changed there

Tests marked `[Explicit]` are not selected, and those of a selected class count as skipped, as in a run without a filter.

## Response

The answer has the fields of every run, and `Affected`, which says what was selected, also when the run failed after that:

- `ComparedWith` (string): `HEAD`, or the commit that `--since` led to
- `ChangedFiles` (number): Files that differ, those outside the project included
- `Selected` (string, optional): For example `12 of 340 EditMode tests and 3 of 25 PlayMode tests`
- `AlsoAffected` (string, optional): The tests that the change can affect in a mode that did not run, for example `3 PlayMode tests; run again with --test-mode PlayMode`
- `NoTestReaches` (string[], optional): Up to 10 changed scripts that no test of either mode uses, so nothing tested them. Scripts that the Editor does not compile count as well: those for another platform, and new ones after `--skip-compile`. `NoTestReachesCount` has the number of scripts when there are more.
- `WholeSuiteReason` (string, optional): Why every test was selected, such as the file that changed

`Selected`, `AlsoAffected`, and `NoTestReaches` are missing with a `WholeSuiteReason`, and when a run of the PlayMode tests only (`--test-mode PlayMode`) had its result recovered after a Domain Reload (`--respect-enter-play-mode-settings`). When the compile failed or Unity refused the run, for example in Play Mode, no test ran, and they or the whole `Affected` are missing.

`Status` is `NothingAffected`, with `Success: true` and `TestCount: 0`, when the change can affect no test of the modes that the command covers. When no file differs at all, nothing is compiled either, and `Message` says so.

## Limits

A test can depend on a change in ways that no code shows, and is then not selected:

- A type found by a name that is put together at run time, or by a string that is only one word
- A file found by listing a folder
- Code that Unity or another script calls through an event, or that runs when the Editor starts, such as `[InitializeOnLoad]` classes, and changes what the test sees
