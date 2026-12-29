# Affected Tests Are Found in the Code, Class by Class

Date: 2026-12-29

## Decision

`uloop run-tests --affected` finds the tests to run from git and the source code. The project runner compares each
changed script with its earlier version, type by type, reads from the scripts which types use which, and follows these
uses from the changed types to the test classes. The Editor adds what only it knows, which assembly a script belongs to
and which classes assets can hold, and runs the classes it is given.

Where the code does not show what a change does, the selection takes more tests, not fewer: a changed project setting
runs the whole suite, and a changed asset runs every test class that opens assets.

## Context

Running every test after every edit takes too long in a project with many tests. A caller then names the tests that
seem right, and misses those elsewhere that use the same code.

The answer is needed while the Editor stays open, right after the edit, and for code and tests that have never run.

## Rejected Alternatives

- **Whole test assemblies, by assembly references.** It cannot miss a use in the code, but one assembly often holds
  most of the tests, so an edit of any script it references runs nearly all of them.
- **What earlier runs executed.** It is exact for the code that ran, but it needs a complete run with coverage first,
  loses its value with every edit, and knows nothing about new code and new tests.
- **The compiled assemblies.** The value of a constant is copied into the code that uses it, so that use is not visible
  there, and the earlier version to compare with is gone after the compile.
- **The C# compiler's own model of the code.** It knows exactly which type a name means, but it has to analyze every
  assembly that could use the change, and a tool for that would have to ship for every platform. Matching names by
  namespace, alias, and assembly reference needs neither.

## Consequences

- Types with the same name that the code around a use can both see both count, so a run can include tests that the
  change does not affect.
- A test that depends on the change in a way that no code shows is missed. `references/affected-tests.md` of the skill
  lists these cases, and tells callers to run the whole suite before a merge or a release.
- New C# syntax for declaring or naming types has to be taught to the scanner in
  `cli/project-runner/internal/affectedtests`. That package knows neither the Editor connection nor the command line.
- The Editor names classes, not tests, to the Test Framework, because a run that names thousands of tests takes minutes
  to start.

## Reversal Condition

Reopen this when Unity's Test Framework can tell which tests a change affects, or when callers often meet a missed test
whose link to the change the code cannot show.
