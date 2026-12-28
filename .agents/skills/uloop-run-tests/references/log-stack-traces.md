# run-tests and log stack traces

Each stack trace grows the Editor's native memory and `Editor.log`, and only an Editor restart frees that memory, so `run-tests` turns them off by default.

Unity log stack traces are off during a run and go back to the project's settings when it finishes, so logs from the run have none in `get-logs --include-stack-trace`. Test results do not change, except for a test that reads a log's stack trace: pass `--log-stack-traces`, or have that test set `Application.SetStackTraceLogType` itself. A failure raised only by a logged error or exception has no `File` or `Line`; `Message` then names the rerun command that keeps the project's settings, which adds them unless the project has stack traces off for that log type. A Domain Reload puts the settings back, so a `--respect-enter-play-mode-settings` run that goes through one keeps its stack traces.
