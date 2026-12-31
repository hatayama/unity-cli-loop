# When the Editor is not installed

`uloop launch --install-editor` installs the Unity version the project needs when it is missing, and then launches. It works on macOS. `uloop create-project` takes the same option; when no Editor is installed at all and no `--editor-version` is given, it installs the newest version with long-term support.

- Nothing is downloaded when the Editor is installed already, or when the project is open and `--restart` is not given.
- The download is about 5 GB, and the installed Editor about 10 GB. The command stops before the download when the disk has no room for both.
- It needs neither Unity Hub nor the official Unity CLI, and no password when the user may write to `/Applications/Unity/Hub/Editor`, or to the folder chosen in Unity Hub's settings.
- It checks that the package is undamaged and signed by Unity. The Editor appears in its folder only when it is complete.
- Only the Editor is installed. Modules such as iOS or Android Build Support can be added in Unity Hub afterwards.
- A license is not part of it: the user signs in with Unity Hub once per machine.

## It takes minutes

Progress goes to stdout, or to the terminal when there is one. If your shell ends commands after a time limit, run it in the background. A command that was stopped during the installation, or that lost its connection, leaves the download in a hidden folder beside the Editors (`Details.DownloadFolder`): **run the same command again, and it goes on from there**. If you gave `create-project` no version, add `--editor-version` with the version the error names: a newer one may be out by then. When a command was stopped after the installation, `Message` says that Unity was installed, and the same command does only the rest.

## Errors

| Error | What it means |
|---|---|
| `UNITY_EDITOR_NOT_INSTALLED` | The option was not given, this is not macOS, or the version is not a whole one such as `6000.0.1f1`. `NextActions` says what to do |
| `UNITY_EDITOR_INSTALL_FAILED` | `Message` says what failed and `NextActions` what to do. No running Editor was stopped, and no Editor was installed, unless `Message` says that only the cleanup failed. `Retryable: true` means that the same command can work a moment later |
