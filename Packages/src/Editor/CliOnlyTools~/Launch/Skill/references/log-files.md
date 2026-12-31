# Which log an Editor writes

- Without `--log-file`, every Editor on the machine uses the same log: each start renames it to `Editor-prev.log`, even while its Editor runs, and deletes the older one. From Unity 6000.5 on, an Editor goes on in the project's own `Logs/Editor.log`.
- With `--log-file <path>`, a start overwrites that file and keeps no previous copy, so read it first after a crash.
- The step other commands print after an abnormal exit, which names this Editor's log, only looks at the default log: it does not know the path of `--log-file`, and can name an older log of the same project.
