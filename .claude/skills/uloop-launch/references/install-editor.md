# When the Editor is not installed

`uloop launch --install-editor` installs the Unity version the project needs when it is missing, and then launches. It works on macOS and Windows. `uloop create-project` takes the same option; when no Editor is installed at all and no `--editor-version` is given, it installs the newest version with long-term support, or finishes an installation that was begun on Windows.

- Nothing is downloaded when the Editor is installed already, or when the project is open and `--restart` is not given.
- The download is about 4 to 5 GB, and the installed Editor about 8 to 10 GB. The command stops before the download when the disk has no room for both.
- It needs neither Unity Hub nor the official Unity CLI.
- It checks that the package is undamaged and signed by Unity. A package with a revoked certificate is refused; on Windows that goes unnoticed when the certificate's issuer cannot be reached. An Editor that is not complete is never started.
- Only the Editor is installed, without modules such as iOS or Android Build Support.
- A license is not part of it: the user signs in with Unity Hub once per machine.

| | macOS | Windows |
|---|---|---|
| Permission | None, when the user may write to `/Applications/Unity/Hub/Editor` or to the folder chosen in Unity Hub's settings | **When the download is ready, Windows usually asks whether Unity's installer may make changes. Only a person at the machine can confirm it** |
| Modules | Can be added in Unity Hub afterwards | Can be added in Unity Hub only when the user may write to the folder of the Editors, which is not so for the default one. For a project that needs modules, ask the user to install the Editor with Unity Hub |

**On Windows, tell the user before you start** that the dialog will come and that it should name Unity as the publisher. If nobody confirms it within about two minutes, the command fails and the download stays, so the next try gets to the dialog soon.

## It takes minutes

Progress goes to stdout, or to the terminal when there is one. If your shell ends commands after a time limit, run it in the background. A command that was stopped during the installation, or that lost its connection, usually leaves the download (`Details.Download`): **run the same command again, and it goes on from there**. If you gave `create-project` no version, add `--editor-version` with the version the error names: a newer one may be out by then. When a command was stopped after the installation, `Message` says that Unity was installed, and the same command does only the rest.

On Windows, Unity's installer goes on when the command is stopped while it works. `Message` says so, and there is no `Details.Download`, because nothing has to be downloaded again. Wait a few minutes, then run the same command again.

When there is something to know about the new Editor, such as that Unity Hub cannot add modules to it, a line after `Installed Unity <version>` says so. Pass it on to the user.

## Errors

| Error | What it means |
|---|---|
| `UNITY_EDITOR_NOT_INSTALLED` | The option was not given, this is neither macOS nor Windows, or the version is not a whole one such as `6000.0.1f1`. `Message` says when the Editor is there but not completely installed. `NextActions` says what to do |
| `UNITY_EDITOR_INSTALL_FAILED` | `Message` says what failed and `NextActions` what to do. No running Editor was stopped, and no complete Editor was installed, unless `Message` says that only the cleanup failed. `Retryable: true` means that the same command can work a moment later |
