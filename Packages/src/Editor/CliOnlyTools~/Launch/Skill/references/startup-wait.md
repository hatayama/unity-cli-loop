# When launch keeps waiting

`uloop launch` waits up to 10 minutes for the Editor to finish startup and answer a command.

## A main thread that does not run

While it waits, launch asks the Editor every 5 seconds how long its main thread has been still. Once that is 30 seconds or more, it says so:

```
Unity's main thread has not run for 272s. A dialog, a long import, or startup code in the project or a package is holding it; uloop launch keeps waiting until its 10-minute timeout. Run uloop status in another shell for details.
```

- In a terminal the line replaces the waiting spinner; through a pipe it is printed at most once a minute.
- Nothing is printed while the Editor's server is not up yet, because there is nothing to ask.
- launch does not stop early on it: a first asset import can also hold the main thread for minutes. Decide yourself whether to keep waiting.
- `uloop status` reports `MainThreadBlocked` in the same situation, even though launch's own readiness probe holds the command slot.

## Before the uloop server is up

Until the package's C# loads, there is no server to ask. In that stretch launch reads the Editor log instead (the `-logFile` the Editor was started with, or the default log). When the log has not grown for 60 seconds, it says so with the last line:

```
The uloop server is not up yet, and Unity has not written to its Editor log for 95s (last line: "..."). Unity may be waiting before it loads C#, for example on a package registry it cannot reach; uloop launch keeps waiting until its 10-minute timeout.
```

`uloop status` reports the same as `ServerUnavailable` with `EditorLogSilentSeconds` and `EditorLogLastLine`.

## When the wait runs out

The error is `UNITY_STARTUP_TIMEOUT`. When the main thread was still for 30 seconds or more at that point, `Details.MainThreadStalledSeconds` gives the seconds; when the server never came up and the log was silent for 60 seconds or more, `Details.EditorLogSilentSeconds` and `Details.EditorLogLastLine` do. Either way the first next action names the `sample` command with the Editor's process ID. On macOS, `sample <pid> 5` prints every thread's native stack; C# methods appear as `???` in it, so it shows where Unity waits but not which package's code.

If Unity started with plain `-batchmode`, without uloop, stalls the same way, the cause is in the project or a package.
