# When launch keeps waiting

`uloop launch` waits up to 10 minutes for the Editor to finish startup and answer a command.

## A main thread that does not run

While it waits, launch asks the Editor every 5 seconds how long its main thread has been still. Once that is 30 seconds or more, it says so:

```
Unity's main thread has not run for 272s. A dialog, a long import, or startup code in the project or a package is holding it; uloop launch keeps waiting until its 10-minute timeout. Run uloop status in another shell for details.
```

- In a terminal the line replaces the waiting spinner; through a pipe it is printed at most once a minute.
- Nothing is printed while the Editor's server is not up yet, because there is nothing to ask.
- launch does not stop early on it: a first import of a large project also holds the main thread for minutes. Decide yourself whether to keep waiting.
- `uloop status` reports `MainThreadBlocked` in the same situation, even though launch's own readiness probe holds the command slot.

## When the wait runs out

The error is `UNITY_STARTUP_TIMEOUT`. When the main thread was still for 30 seconds or more at that point, `Details.MainThreadStalledSeconds` gives the seconds and the last next action says how to find where it is stuck. On macOS, `sample <Unity process id> 5` prints every thread's native stack, and the main thread's frames name the C# method that holds it.

If Unity started with plain `-batchmode`, without uloop, stalls the same way, the cause is in the project or a package.
