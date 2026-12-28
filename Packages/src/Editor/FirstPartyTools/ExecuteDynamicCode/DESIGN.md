# execute-dynamic-code design notes

This directory owns the user-facing `execute-dynamic-code` tool contract.
The public contract must stay stable even when the internal compiler strategy changes.

## Fast path intent

- The preferred compilation path is Unity-bundled Roslyn.
- `SharedRoslynCompilerWorkerHost` keeps a warm compiler process so structural cache misses stay fast.
- The shared worker is an optimization only. It must not own response shaping or tool-specific policy.
- `DynamicCodeStartupPrewarmer` requests one delayed idle execution at editor startup so the first visible user request does not pay the compiler startup cost.
- Startup prewarm is best-effort. A foreground request may preempt it, and the foreground warmup fallback must remain correct.

## Fallback intent

- Preferred order is: shared Roslyn worker -> one-shot Roslyn -> AssemblyBuilder fallback.
- Fallback changes performance, not semantics.
- Any fallback from the ideal fast path is a maintainer-visible error condition and must be logged through `DynamicCompilationHealthMonitor`.

## Shape of a snippet

- `SourceShaper` splits a snippet into using directives, statements, and type declarations. Statements become the body of the generated method; declared types go beside the generated class, because a class with extension methods cannot be nested.
- Statements and types are written as two texts that both keep every fragment on its line in the snippet. Each text starts with `#line 1`, so the compiler and the stack traces need no line table.
- Preprocessor directives go into both texts, so an `#if` and its `#endif` stay a pair in each.
- A using directive under an `#if` moves to the top of the file together with its conditions.
- Literals are hoisted out of the statements only. The text of the types is part of the cache key as written.
- A source with types and no statements is a full class and is compiled unchanged.

## Invariants

- Compiled assemblies are loaded only after the selected backend reports a successful build.
- `Assembly.Load` stays isolated behind the loader service so backend code does not own load mechanics.
- Tool entry points and use cases depend on runtime-facing facades, not compiler backend details.
- Worker state is disposable. Domain reload or worker protocol failure must be handled by rebuilding state, not by preserving it.
- The compile backend may change, but `ExecuteDynamicCodeResponse` shape and user-facing behavior must remain stable.
