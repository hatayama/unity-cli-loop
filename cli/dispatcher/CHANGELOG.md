# Changelog

## [3.29.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.28.0...dispatcher-v3.29.0) (2027-01-02)


### Features

* capture what any camera of the scene sees with screenshot --camera ([#3916](https://github.com/hatayama/unity-cli-loop/issues/3916)) ([77a9018](https://github.com/hatayama/unity-cli-loop/commit/77a9018dd52f20236102621ff07d4ea5c39902ae))
* create a Unity project that is ready for uloop with one command ([#3928](https://github.com/hatayama/unity-cli-loop/issues/3928)) ([80e5ec1](https://github.com/hatayama/unity-cli-loop/commit/80e5ec1bb201328b14d8dc0367ebd052c86410d2))
* run the EditMode and PlayMode tests with one run-tests command ([#3915](https://github.com/hatayama/unity-cli-loop/issues/3915)) ([e16b299](https://github.com/hatayama/unity-cli-loop/commit/e16b299ef90257b2763674d9a18711332e8be351))


### Bug Fixes

* launch stops waiting for an Editor that answers but cannot run C# ([#3930](https://github.com/hatayama/unity-cli-loop/issues/3930)) ([3f61c2a](https://github.com/hatayama/unity-cli-loop/commit/3f61c2a146c0c2858beb61a5cda3cc788c3065a2))

## [3.28.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.27.0...dispatcher-v3.28.0) (2026-12-29)


### Features

* execute-dynamic-code --undoable puts the scenes back when the code fails ([#3894](https://github.com/hatayama/unity-cli-loop/issues/3894)) ([c20ec90](https://github.com/hatayama/unity-cli-loop/commit/c20ec90e523c9b47cdc2192ee26cee8a8e835f7d))
* launch says how to install the Unity version a project needs ([#3895](https://github.com/hatayama/unity-cli-loop/issues/3895)) ([6d08272](https://github.com/hatayama/unity-cli-loop/commit/6d082728b6ccc765cf4fe248fe69af46389b6090))
* launch says what keeps uloop from loading ([#3902](https://github.com/hatayama/unity-cli-loop/issues/3902)) ([af55c81](https://github.com/hatayama/unity-cli-loop/commit/af55c81e7535fd0cdb059a88a3b15263e54d9d12))
* read only the logs that came after an earlier get-logs answer ([#3896](https://github.com/hatayama/unity-cli-loop/issues/3896)) ([d2803da](https://github.com/hatayama/unity-cli-loop/commit/d2803da90e76ad9003601b06126e01653afad9e0))
* run-tests can run only the tests a change can affect ([#3910](https://github.com/hatayama/unity-cli-loop/issues/3910)) ([da9d4d8](https://github.com/hatayama/unity-cli-loop/commit/da9d4d8c34eb52e5eaf9381487afd5de0db4492a))
* write a custom tool as one static method ([#3897](https://github.com/hatayama/unity-cli-loop/issues/3897)) ([e275731](https://github.com/hatayama/unity-cli-loop/commit/e27573179eabb54e8801931532761d9d544f313d))


### Bug Fixes

* launch names the log of an Editor that ended before it was ready ([#3901](https://github.com/hatayama/unity-cli-loop/issues/3901)) ([ca08173](https://github.com/hatayama/unity-cli-loop/commit/ca0817386f469ab4c01129e1d085b8435755d9ba))

## [3.27.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.26.0...dispatcher-v3.27.0) (2026-12-28)


### Features

* a command waits for the running one instead of being refused ([#3889](https://github.com/hatayama/unity-cli-loop/issues/3889)) ([f13c1c4](https://github.com/hatayama/unity-cli-loop/commit/f13c1c4ebff8c5857f35155996fc408f67fd0bce))
* get-hierarchy and find-game-objects can read inside a prefab asset ([#3883](https://github.com/hatayama/unity-cli-loop/issues/3883)) ([57f63ae](https://github.com/hatayama/unity-cli-loop/commit/57f63aeb7ec7cbcd4bef5c2b1b68a255ac047912))
* pause-point answers name a file for the history and keep counts-only answers short ([#3867](https://github.com/hatayama/unity-cli-loop/issues/3867)) ([63215c1](https://github.com/hatayama/unity-cli-loop/commit/63215c1b6204483cfd0f88a1ed8203d1c926eadb))
* profile measures what makes Play Mode slow, down to the source line ([#3893](https://github.com/hatayama/unity-cli-loop/issues/3893)) ([5339b77](https://github.com/hatayama/unity-cli-loop/commit/5339b772516374887c454ba145bfb21fdc0d4618))
* run-tests can select a category and list the tests without running them ([#3884](https://github.com/hatayama/unity-cli-loop/issues/3884)) ([554c285](https://github.com/hatayama/unity-cli-loop/commit/554c28528d97777110d00394254870bc9388095a))


### Bug Fixes

* commands that did nothing no longer report success ([#3876](https://github.com/hatayama/unity-cli-loop/issues/3876)) ([5b0a27a](https://github.com/hatayama/unity-cli-loop/commit/5b0a27aec21ec4d91f9dd4991c254073fe7fe947))
* commands work on a batch Editor that another tool opened, and launch never stops it ([#3880](https://github.com/hatayama/unity-cli-loop/issues/3880)) ([d9f3869](https://github.com/hatayama/unity-cli-loop/commit/d9f386965df94ed71d8820452c7ad007e9eda204))

## [3.26.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.25.0...dispatcher-v3.26.0) (2026-12-26)


### Features

* game-view-mode closes the view with --to None and reports the render size and dpi ([#3856](https://github.com/hatayama/unity-cli-loop/issues/3856)) ([9c74c15](https://github.com/hatayama/unity-cli-loop/commit/9c74c154e39f27a8f2400ad79c7d89356645114a))
* launch and status report a silent Editor log before the uloop server is up ([#3851](https://github.com/hatayama/unity-cli-loop/issues/3851)) ([5e09b95](https://github.com/hatayama/unity-cli-loop/commit/5e09b9517c856339059df20c8ddc129953a6bd71))
* launch and status report the compile error count ([#3855](https://github.com/hatayama/unity-cli-loop/issues/3855)) ([5d3ba78](https://github.com/hatayama/unity-cli-loop/commit/5d3ba78e59fa7ff8f39dc9d795400b72ca866dfa))
* pause points pick an object by name and can answer with counts only, and cancel says whether the command ended ([#3866](https://github.com/hatayama/unity-cli-loop/issues/3866)) ([a932305](https://github.com/hatayama/unity-cli-loop/commit/a9323059b7508cfa91bb8ff45c82a7efaa9e0e04))
* record-video keeps odd sizes unscaled and records a lead before the trigger ([#3854](https://github.com/hatayama/unity-cli-loop/issues/3854)) ([f508885](https://github.com/hatayama/unity-cli-loop/commit/f5088855f6c1959fa2f7c4788429ec01a68d55ff))


### Bug Fixes

* launch stops the Editor itself, not a copy it forked, and does not wait for an exited one ([#3863](https://github.com/hatayama/unity-cli-loop/issues/3863)) ([52e0c55](https://github.com/hatayama/unity-cli-loop/commit/52e0c554c9cfcfcceed7d9f8e65a6f4a23517066))
* launch waits for the Editor's process id to be gone when it stops the Editor ([#3857](https://github.com/hatayama/unity-cli-loop/issues/3857)) ([dc5827b](https://github.com/hatayama/unity-cli-loop/commit/dc5827b4c0ba121a15dad6b12e3ffe4b532492c2))
* read the tool catalog only when it changes during a readiness wait ([#3853](https://github.com/hatayama/unity-cli-loop/issues/3853)) ([94fa8b5](https://github.com/hatayama/unity-cli-loop/commit/94fa8b52745d791e99f1ba0465e34b8a7ab3d38f))

## [3.25.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.24.0...dispatcher-v3.25.0) (2026-12-25)


### Features

* launch says how long the main thread has been still while it waits ([#3844](https://github.com/hatayama/unity-cli-loop/issues/3844)) ([5b48556](https://github.com/hatayama/unity-cli-loop/commit/5b485565c127f89d218967fb81575451791da238))
* screenshot runs a trigger, waits a delay, and takes a chosen file name ([#3845](https://github.com/hatayama/unity-cli-loop/issues/3845)) ([80932a0](https://github.com/hatayama/unity-cli-loop/commit/80932a0f63bd69aa8420be66636dc0b27244e144))

## [3.24.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.23.0...dispatcher-v3.24.0) (2026-12-21)


### Features

* record-video --track draws runtime values below the video and reports them per frame ([#3838](https://github.com/hatayama/unity-cli-loop/issues/3838)) ([383939d](https://github.com/hatayama/unity-cli-loop/commit/383939d14638d0a5ed2572c62aa9fc0db7297db2))

## [3.23.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.22.0...dispatcher-v3.23.0) (2026-12-18)


### Features

* record-video records the Play Mode audio with --audio ([#3828](https://github.com/hatayama/unity-cli-loop/issues/3828)) ([29e3d6c](https://github.com/hatayama/unity-cli-loop/commit/29e3d6c4f36a13071d93ae75cb808f24d245e723))

## [3.22.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.21.3...dispatcher-v3.22.0) (2026-12-17)


### Features

* A Linux batch Editor starts without an X display ([#3819](https://github.com/hatayama/unity-cli-loop/issues/3819)) ([86963f1](https://github.com/hatayama/unity-cli-loop/commit/86963f13e9d557ffb5e79377300d27ea525f1aa3))

## [3.21.3](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.21.2...dispatcher-v3.21.3) (2026-12-15)


### Bug Fixes

* Ctrl+C lets a uloop command clean up, so an interrupted recording stops ([#3802](https://github.com/hatayama/unity-cli-loop/issues/3802)) ([8f1b919](https://github.com/hatayama/unity-cli-loop/commit/8f1b91924b89c92baab80a8cbcc8f3fe8b450069))
* Recording a clip brings Unity to the front only when frames would be missed, and gives the front back ([#3799](https://github.com/hatayama/unity-cli-loop/issues/3799)) ([50623c9](https://github.com/hatayama/unity-cli-loop/commit/50623c9087cb3640fe78a3e3c6989eb5114b83b6))
* The app you were using comes back to the front after uloop wakes Unity on macOS ([#3801](https://github.com/hatayama/unity-cli-loop/issues/3801)) ([969096d](https://github.com/hatayama/unity-cli-loop/commit/969096d3c976b3feefa5fdf0ef3553621dca2014))

## [3.21.2](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.21.1...dispatcher-v3.21.2) (2026-12-14)


### Bug Fixes

* Busy errors and uloop status tell callers to stop Play Mode while Unity holds a compile ([#3767](https://github.com/hatayama/unity-cli-loop/issues/3767)) ([668fd46](https://github.com/hatayama/unity-cli-loop/commit/668fd46f608af756522a93439ba0fae8c52c7e15))

## [3.21.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.21.0...dispatcher-v3.21.1) (2026-12-14)


### Bug Fixes

* Fix the batch Editor capture crash on Windows, startup with compile errors, and window advice ([#3754](https://github.com/hatayama/unity-cli-loop/issues/3754)) ([4503091](https://github.com/hatayama/unity-cli-loop/commit/450309157656098431a452e035ac9ddf66cb9824))

## [3.21.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.20.2...dispatcher-v3.21.0) (2026-12-12)


### Features

* Add --batch to uloop launch and windowless Game view capture ([#3749](https://github.com/hatayama/unity-cli-loop/issues/3749)) ([582d485](https://github.com/hatayama/unity-cli-loop/commit/582d48521114a1944b28c8633a83ff236c255bf2))

## [3.20.2](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.20.1...dispatcher-v3.20.2) (2026-12-11)


### Bug Fixes

* uloop binaries are built with Go 1.27.5 and golang.org/x/net v0.64.0, fixing encoding/json and IDNA vulnerabilities ([#3740](https://github.com/hatayama/unity-cli-loop/issues/3740)) ([eee4fdd](https://github.com/hatayama/unity-cli-loop/commit/eee4fdd65e87fffc9f64681110138734cb11cc76))

## [3.20.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.20.0...dispatcher-v3.20.1) (2026-12-05)


### Bug Fixes

* Leave the shell profile alone when uloop is already on PATH ([#3704](https://github.com/hatayama/unity-cli-loop/issues/3704)) ([8394759](https://github.com/hatayama/unity-cli-loop/commit/83947592f67e185a7fd0982ddf06653625f25777))

## [3.20.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.19.0...dispatcher-v3.20.0) (2026-12-05)


### Features

* Cut the tokens uloop output costs agents ([#3699](https://github.com/hatayama/unity-cli-loop/issues/3699)) ([6f79bb1](https://github.com/hatayama/unity-cli-loop/commit/6f79bb1a876f839740d21aa59284921e81c08627))

## [3.19.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.18.4...dispatcher-v3.19.0) (2026-12-04)


### Features

* close dialogs whose buttons uloop cannot read, on macOS and Windows ([#3681](https://github.com/hatayama/unity-cli-loop/issues/3681)) ([1fccb31](https://github.com/hatayama/unity-cli-loop/commit/1fccb31c7f05f4d2d84ace3384569d962dc56462))

## [3.18.4](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.18.3...dispatcher-v3.18.4) (2026-12-03)


### Bug Fixes

* uloop skills install, --help and list find skills of packages installed from a local tarball ([#3672](https://github.com/hatayama/unity-cli-loop/issues/3672)) ([b9551d3](https://github.com/hatayama/unity-cli-loop/commit/b9551d3cbc0797ceae5705e3c2fea27e4411eefc))

## [3.18.3](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.18.2...dispatcher-v3.18.3) (2026-12-02)


### Bug Fixes

* A dialog that holds a running command is now reported within seconds ([#3667](https://github.com/hatayama/unity-cli-loop/issues/3667)) ([81d259b](https://github.com/hatayama/unity-cli-loop/commit/81d259b0fb67888804dceffad34b000d4da0c797))

## [3.18.2](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.18.1...dispatcher-v3.18.2) (2026-11-24)


### Performance Improvements

* uloop launch presses Ignore on the Safe Mode prompt sooner ([#3634](https://github.com/hatayama/unity-cli-loop/issues/3634)) ([e591437](https://github.com/hatayama/unity-cli-loop/commit/e5914379b8381fee8a92eb3eebb5ee99e6ec41a8))

## [3.18.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.18.0...dispatcher-v3.18.1) (2026-11-17)


### Bug Fixes

* A mistyped command outside a Unity project is reported as unknown, with the closest command suggested ([#3561](https://github.com/hatayama/unity-cli-loop/issues/3561)) ([5c302a5](https://github.com/hatayama/unity-cli-loop/commit/5c302a56dd8403c7fef98d8552e082ac8b4fea52))

## [3.18.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.17.0...dispatcher-v3.18.0) (2026-11-17)


### Features

* The CLI now keeps itself up to date on every command, and can be held at a chosen version ([#3557](https://github.com/hatayama/unity-cli-loop/issues/3557)) ([b2d948d](https://github.com/hatayama/unity-cli-loop/commit/b2d948d29a662cd6cf3fb94df691b3d97bd8d5bc))
* uloop launch works on projects whose Unity package is older than the CLI's IPC protocol ([#3558](https://github.com/hatayama/unity-cli-loop/issues/3558)) ([41750fd](https://github.com/hatayama/unity-cli-loop/commit/41750fd9ea1ec0a3e51461c66d2e489992c8b3ec))

## [3.17.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.16.1...dispatcher-v3.17.0) (2026-11-16)


### Features

* uloop launch presses Ignore on Unity's "Enter Safe Mode?" prompt ([#3551](https://github.com/hatayama/unity-cli-loop/issues/3551)) ([be86be7](https://github.com/hatayama/unity-cli-loop/commit/be86be7fdf79cff73204ec4484e10844dfc530eb))


### Bug Fixes

* Tool commands now find the Unity project from a repository root that keeps it in a subdirectory ([#3552](https://github.com/hatayama/unity-cli-loop/issues/3552)) ([9cf84f2](https://github.com/hatayama/unity-cli-loop/commit/9cf84f2eed51587872c776b1e9d4a0ade669c6df))

## [3.16.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.16.0...dispatcher-v3.16.1) (2026-11-15)


### Bug Fixes

* on Windows, a message box from another thread no longer blocks commands, and a dialog hidden by minimizing Unity is still found ([#3498](https://github.com/hatayama/unity-cli-loop/issues/3498)) ([aafca78](https://github.com/hatayama/unity-cli-loop/commit/aafca78269e3e1460fc9880e263ea95172b0f69e))
* uloop launch marks the Editors it starts with -launchedByUloop instead of passing -ignorecompilererrors ([#3503](https://github.com/hatayama/unity-cli-loop/issues/3503)) ([691d33f](https://github.com/hatayama/unity-cli-loop/commit/691d33f18bee6220e232fb33b2db20257148156c))

## [3.16.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.15.1...dispatcher-v3.16.0) (2026-11-13)


### Features

* uloop status reports the dialog that blocks Unity, and uloop press-dialog-button presses one of its buttons ([#3470](https://github.com/hatayama/unity-cli-loop/issues/3470)) ([1a6e99a](https://github.com/hatayama/unity-cli-loop/commit/1a6e99a4b0158571f92298c09baaab55a837095b))

## [3.15.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.15.0...dispatcher-v3.15.1) (2026-11-12)


### Bug Fixes

* execute-dynamic-code no longer tells you to retry a snippet that reloaded scripts before Unity could answer ([#3491](https://github.com/hatayama/unity-cli-loop/issues/3491)) ([20868bf](https://github.com/hatayama/unity-cli-loop/commit/20868bf64960665914f3e663359a909110a0c71d))
* uloop launch -q no longer reports success while an Editor it cannot identify keeps running ([#3475](https://github.com/hatayama/unity-cli-loop/issues/3475)) ([236389b](https://github.com/hatayama/unity-cli-loop/commit/236389b60723092200f5c4f5252478f401b52cea))
* uloop launch no longer opens a second Unity Editor on a project that is already open ([#3464](https://github.com/hatayama/unity-cli-loop/issues/3464)) ([ed9d1af](https://github.com/hatayama/unity-cli-loop/commit/ed9d1af1bc572d8a6d9bb4f6202e720eddf8080d))
* uloop launch on Windows reports a project another Editor has open as already open, instead of an internal error ([#3488](https://github.com/hatayama/unity-cli-loop/issues/3488)) ([9130ac6](https://github.com/hatayama/unity-cli-loop/commit/9130ac69949085783402849d499df9d901a236b8))
* uloop no longer mistakes Unity Hub's helper for an Editor on Windows, and counts an Editor it cannot read as one it cannot identify ([#3478](https://github.com/hatayama/unity-cli-loop/issues/3478)) ([017603b](https://github.com/hatayama/unity-cli-loop/commit/017603bdc868d71525899a3fac57bfce9db6b3e2))

## [3.15.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.14.2...dispatcher-v3.15.0) (2026-11-09)


### Features

* uloop keeps trusting its own releases after the GitHub repository is renamed ([#3457](https://github.com/hatayama/unity-cli-loop/issues/3457)) ([c92f3a2](https://github.com/hatayama/unity-cli-loop/commit/c92f3a2d94a6e5ce794cfe79e4fe3d5c786aa220))

## [3.14.2](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.14.1...dispatcher-v3.14.2) (2026-11-08)


### Bug Fixes

* uloop compile recovers when Unity accepts a compile but never starts it in the background ([#3453](https://github.com/hatayama/unity-cli-loop/issues/3453)) ([cafc564](https://github.com/hatayama/unity-cli-loop/commit/cafc5640c5604efc7963b0b2e303d72469ff3eba))

## [3.14.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.14.0...dispatcher-v3.14.1) (2026-11-07)


### Bug Fixes

* CLI binaries ship with Go 1.27.3 and sigstore-go 1.4.0, and now require macOS 13 or later ([#3447](https://github.com/hatayama/unity-cli-loop/issues/3447)) ([6ee816a](https://github.com/hatayama/unity-cli-loop/commit/6ee816a5c88c535a17a03871fccd27a8be1a8036))

## [3.14.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.13.3...dispatcher-v3.14.0) (2026-11-06)


### Features

* uloop launch can give each Editor its own log file ([#3438](https://github.com/hatayama/unity-cli-loop/issues/3438)) ([5273f3f](https://github.com/hatayama/unity-cli-loop/commit/5273f3f2a6d6b8d9a1e98325cea81c6c37b8bbfc))


### Bug Fixes

* A project path containing "-batchmode" no longer makes uloop lose the running Editor and open a second one ([#3442](https://github.com/hatayama/unity-cli-loop/issues/3442)) ([27177f2](https://github.com/hatayama/unity-cli-loop/commit/27177f2301c62eee9ede3c950625005999bc8e6e))

## [3.13.3](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.13.2...dispatcher-v3.13.3) (2026-11-05)


### Bug Fixes

* Repeated test runs no longer grow Unity's memory through log stack traces ([#3429](https://github.com/hatayama/unity-cli-loop/issues/3429)) ([527ade6](https://github.com/hatayama/unity-cli-loop/commit/527ade679a4cba766a7845a1c7eba2a51a65c4ca))

## [3.13.2](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.13.1...dispatcher-v3.13.2) (2026-10-29)


### Bug Fixes

* Agents now see the Unity main-thread stall notice even when stderr is not a terminal ([#3416](https://github.com/hatayama/unity-cli-loop/issues/3416)) ([eba0ea4](https://github.com/hatayama/unity-cli-loop/commit/eba0ea4804a7be92890891a22f659e4a487ed625))
* Commands sent while a dialog blocks the Unity Editor now fail fast with MAIN_THREAD_BLOCKED instead of waiting silently ([#3417](https://github.com/hatayama/unity-cli-loop/issues/3417)) ([1dfaeae](https://github.com/hatayama/unity-cli-loop/commit/1dfaeae5ca35a765ff3ffa4e586173d2326eb794))
* set-game-view-size no longer reports success under the Device Simulator, and --reset removes the size entry it leaves behind ([#3412](https://github.com/hatayama/unity-cli-loop/issues/3412)) ([4ecde68](https://github.com/hatayama/unity-cli-loop/commit/4ecde684f5c2b17f50f8e45b5476c48c4112e085))

## [3.13.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.13.0...dispatcher-v3.13.1) (2026-10-27)


### Bug Fixes

* The uloop-status skill now covers cancelling a stuck command, replacing the separate uloop-cancel skill ([#3404](https://github.com/hatayama/unity-cli-loop/issues/3404)) ([7cb3517](https://github.com/hatayama/unity-cli-loop/commit/7cb3517ed7726d01bf017d521566153205ca6ec5))

## [3.13.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.12.0...dispatcher-v3.13.0) (2026-10-27)


### Features

* uloop launch --restart and --quit let Unity quit itself so it keeps the window layout ([#3403](https://github.com/hatayama/unity-cli-loop/issues/3403)) ([57108db](https://github.com/hatayama/unity-cli-loop/commit/57108dbaee73cc00703132451a65e792795bec62))


### Bug Fixes

* uloop no longer advertises verify-project in help, command lists, or installed skills ([#3406](https://github.com/hatayama/unity-cli-loop/issues/3406)) ([76ce3f2](https://github.com/hatayama/unity-cli-loop/commit/76ce3f2e30b1064a708be8d1709f4b452de3c31c))
* uloop says the Unity Editor is not running instead of telling agents to wait and retry ([#3400](https://github.com/hatayama/unity-cli-loop/issues/3400)) ([fb876df](https://github.com/hatayama/unity-cli-loop/commit/fb876dfd50fef92b82f4a731a4ee4216d20e79c0))

## [3.12.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.11.0...dispatcher-v3.12.0) (2026-10-27)


### Features

* Choose whether skills install at the Unity project root or the Git repository root ([#3395](https://github.com/hatayama/unity-cli-loop/issues/3395)) ([a16951e](https://github.com/hatayama/unity-cli-loop/commit/a16951ebb371e5231d5d22d15d06320efec3ad7b))

## [3.11.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.10.0...dispatcher-v3.11.0) (2026-10-22)


### Features

* screenshot can render a prefab asset by path without opening it ([#3383](https://github.com/hatayama/unity-cli-loop/issues/3383)) ([5556f24](https://github.com/hatayama/unity-cli-loop/commit/5556f24031ba4f63028dbfa4ce233b503ff1d2a2))

## [3.10.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.9.0...dispatcher-v3.10.0) (2026-10-21)


### Features

* compile-check answers a method-body edit in a large assembly in seconds instead of a full recompile ([#3318](https://github.com/hatayama/unity-cli-loop/issues/3318)) ([e917059](https://github.com/hatayama/unity-cli-loop/commit/e917059fde46431a24a9f4c7d84ca3e686160307))
* compile-check closes its miss-side gaps and is shown as an ordinary command ([#3364](https://github.com/hatayama/unity-cli-loop/issues/3364)) ([dfc73da](https://github.com/hatayama/unity-cli-loop/commit/dfc73dae8c898318baa34b32a370ffca7c7344cc))
* game-view-mode shows or switches the Game view tab to the Device Simulator and matches its orientation ([#3369](https://github.com/hatayama/unity-cli-loop/issues/3369)) ([24b46f1](https://github.com/hatayama/unity-cli-loop/commit/24b46f1ac4eb6be7b7776608d438461a1a7fa5bd))
* pick the simulated device by name with game-view-mode --device ([#3370](https://github.com/hatayama/unity-cli-loop/issues/3370)) ([28f020b](https://github.com/hatayama/unity-cli-loop/commit/28f020b4598b6ab2ae9599cec9eca53f9424fcad))
* record-video returns frame sheets and change numbers an agent can read, around one action in one command ([#3377](https://github.com/hatayama/unity-cli-loop/issues/3377)) ([a8c665b](https://github.com/hatayama/unity-cli-loop/commit/a8c665b47006922a14e743b0846b26b2ae1c3138))


### Reverts

* hide compile-check again until its place beside compile is settled ([#3368](https://github.com/hatayama/unity-cli-loop/issues/3368)) ([87e69cd](https://github.com/hatayama/unity-cli-loop/commit/87e69cd0508d9ac14cb13c2544376b60fa037b64))

## [3.9.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.8.2...dispatcher-v3.9.0) (2026-10-13)


### Features

* uloop cancel stops the tool the Editor is running, and the waiting CLI gets TOOL_CANCELLED ([#3303](https://github.com/hatayama/unity-cli-loop/issues/3303)) ([cd65bb5](https://github.com/hatayama/unity-cli-loop/commit/cd65bb5b78aed5d57bc4687ce573cd007266ee59))

## [3.8.2](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.8.1...dispatcher-v3.8.2) (2026-10-10)


### Bug Fixes

* CLI binaries ship with the patched Go 1.26.9 runtime and golang.org/x/net 0.60.0 ([#3261](https://github.com/hatayama/unity-cli-loop/issues/3261)) ([c676543](https://github.com/hatayama/unity-cli-loop/commit/c676543c11fdb61f21bf1c0b2bfb6231473651b1))

## [3.8.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.8.0...dispatcher-v3.8.1) (2026-10-07)


### Bug Fixes

* IL2CPP player builds no longer crash intermittently in an Editor started by uloop launch on macOS ([#3210](https://github.com/hatayama/unity-cli-loop/issues/3210)) ([4532114](https://github.com/hatayama/unity-cli-loop/commit/4532114f87f224a649a71a1d1cd68e20563ccb42))

## [3.8.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.7.0...dispatcher-v3.8.0) (2026-10-07)


### Features

* Hot reload now applies edits on partial types and in global-using assemblies, and the response says whether an edit is live ([#3198](https://github.com/hatayama/unity-cli-loop/issues/3198)) ([fed634a](https://github.com/hatayama/unity-cli-loop/commit/fed634ac769f999ee53f6453491e9dd7e95214c5))

## [3.7.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.6.3...dispatcher-v3.7.0) (2026-10-06)


### Features

* Rerun only the tests that failed in the last run with run-tests --rerun-failed ([#3161](https://github.com/hatayama/unity-cli-loop/issues/3161)) ([5671841](https://github.com/hatayama/unity-cli-loop/commit/56718411a3a3d8a8f217b2a7b274745f9c0a6d3f))
* uloop status reports whether Unity can take a command now, without side effects ([#3163](https://github.com/hatayama/unity-cli-loop/issues/3163)) ([dbfd8b5](https://github.com/hatayama/unity-cli-loop/commit/dbfd8b538d7d0ac23b703b5793fb3fd3184ea2d9))
* uloop verify-project finds .meta, GUID, conflict-marker, and manifest problems without starting Unity ([#3162](https://github.com/hatayama/unity-cli-loop/issues/3162)) ([bc15f81](https://github.com/hatayama/unity-cli-loop/commit/bc15f81f07a360a0248d84bc34d1445b76263ea4))

## [3.6.3](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.6.2...dispatcher-v3.6.3) (2026-09-30)


### Bug Fixes

* CLI Play no longer rewrites unsaved Scene files; --unsaved-changes chooses keep, save, or fail ([#3048](https://github.com/hatayama/unity-cli-loop/issues/3048)) ([e85f53d](https://github.com/hatayama/unity-cli-loop/commit/e85f53d30809f3cbe55a9e918a568bc9fd322bcd))

## [3.6.2](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.6.1...dispatcher-v3.6.2) (2026-09-30)


### Bug Fixes

* Timed-out Unity process lookups on Windows now report a timeout instead of a bare exit status ([#3029](https://github.com/hatayama/unity-cli-loop/issues/3029)) ([1be51a3](https://github.com/hatayama/unity-cli-loop/commit/1be51a3eb1f6bda7a1cfc524728f02f30a85bb8c))

## [3.6.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.6.0...dispatcher-v3.6.1) (2026-09-25)


### Bug Fixes

* Busy errors explain that uloop runs one command at a time and how to recover ([#2945](https://github.com/hatayama/unity-cli-loop/issues/2945)) ([e706b3f](https://github.com/hatayama/unity-cli-loop/commit/e706b3f92f6c054ed9b1b440837bc9fad2262f15))
* Busy errors no longer report a command as running while it only waits for a stalled Unity main thread ([#2948](https://github.com/hatayama/unity-cli-loop/issues/2948)) ([0acc1a7](https://github.com/hatayama/unity-cli-loop/commit/0acc1a7d652dd64ad5fc9346346852f5160758a5))
* Concurrent compile-check runs on one project wait for each other instead of corrupting each other's results ([#2946](https://github.com/hatayama/unity-cli-loop/issues/2946)) ([6e2d1c5](https://github.com/hatayama/unity-cli-loop/commit/6e2d1c5ba3df51929963a0c5c6e963e716ba3213))
* Syncing skills with --output-dir now skips tools the project disabled ([#2997](https://github.com/hatayama/unity-cli-loop/issues/2997)) ([2e428f4](https://github.com/hatayama/unity-cli-loop/commit/2e428f4c2f47c07d321c50eba9d20652b6bcf280))

## [3.6.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.5.1...dispatcher-v3.6.0) (2026-09-23)


### Features

* hot-reload says whether the CLI should compile the edits it could not apply, chosen by --compile-on-skip ([#2819](https://github.com/hatayama/unity-cli-loop/issues/2819)) ([edf54a3](https://github.com/hatayama/unity-cli-loop/commit/edf54a34a1440c5a130477f406248033ea977d88))
* uloop finds and launches the Unity Editor on Linux ([#2854](https://github.com/hatayama/unity-cli-loop/issues/2854)) ([ba61348](https://github.com/hatayama/unity-cli-loop/commit/ba613489bbe2f65b0807859562e8720a75f4300c))
* uloop installs, updates, and downloads its project runner on Linux ([#2855](https://github.com/hatayama/unity-cli-loop/issues/2855)) ([828e141](https://github.com/hatayama/unity-cli-loop/commit/828e14144ef0b100a7c7e099370bd824c2a2d103))


### Bug Fixes

* A busy error while the Editor is paused says the running command cannot finish and how to recover ([#2860](https://github.com/hatayama/unity-cli-loop/issues/2860)) ([63e4ac5](https://github.com/hatayama/unity-cli-loop/commit/63e4ac58b8b18ce1f83ea00ba8c57e9a8159ec51))
* **cli:** launch --restart tolerates Temp files still held after Unity exits ([#2766](https://github.com/hatayama/unity-cli-loop/issues/2766)) ([4e1fd86](https://github.com/hatayama/unity-cli-loop/commit/4e1fd86bbfa96986df104384c2e0e53a593a206b))
* Hot reload reports what a run actually did and skips added methods it cannot verify ([#2830](https://github.com/hatayama/unity-cli-loop/issues/2830)) ([c90d226](https://github.com/hatayama/unity-cli-loop/commit/c90d2265a7f5f1bdafe958c24e4bf26aa44f69f4))

## [3.5.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.5.0...dispatcher-v3.5.1) (2026-09-10)


### Bug Fixes

* installed skills no longer stay Outdated when a tool is turned off ([#2757](https://github.com/hatayama/unity-cli-loop/issues/2757)) ([f24fe70](https://github.com/hatayama/unity-cli-loop/commit/f24fe70b180c7647e2ac80e92af777b98c4ce362))

## [3.5.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.4.0...dispatcher-v3.5.0) (2026-09-08)


### Features

* enable-pause-point --persist re-arms the pause point after a domain reload ([#2681](https://github.com/hatayama/unity-cli-loop/issues/2681)) ([9c0f195](https://github.com/hatayama/unity-cli-loop/commit/9c0f195354785295e2d1e1d8887d0ad37c6c4414))
* record-video can now record any Editor window, not just the Game View ([#2680](https://github.com/hatayama/unity-cli-loop/issues/2680)) ([902cb03](https://github.com/hatayama/unity-cli-loop/commit/902cb034ca57ceea7c18fc794cc09bd005471a05))


### Bug Fixes

* skills list no longer reports installed skills as outdated when other tools leave files beside SKILL.md ([#2664](https://github.com/hatayama/unity-cli-loop/issues/2664)) ([dcffdb7](https://github.com/hatayama/unity-cli-loop/commit/dcffdb787d18532d12385a17985ff29fed955a37))

## [3.4.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.3.1...dispatcher-v3.4.0) (2026-09-07)


### Features

* Record the Game View to video while Play Mode runs ([#2487](https://github.com/hatayama/unity-cli-loop/issues/2487)) ([7cadda9](https://github.com/hatayama/unity-cli-loop/commit/7cadda9d1fb451d0fcafe33d8f32929049937d16))
* uloop now uses your GitHub CLI login for GitHub API calls ([#2656](https://github.com/hatayama/unity-cli-loop/issues/2656)) ([7634898](https://github.com/hatayama/unity-cli-loop/commit/76348988f4b82a61b0225384e890c5023f5ec9a0))


### Bug Fixes

* find-game-objects and replay-input now document their option values in lowercase like the other single-word options ([#2659](https://github.com/hatayama/unity-cli-loop/issues/2659)) ([07fd55c](https://github.com/hatayama/unity-cli-loop/commit/07fd55cbd484ee7235160c246078ca166622c6f3))
* uloop update now explains how to recover from a GitHub API rate limit ([#2655](https://github.com/hatayama/unity-cli-loop/issues/2655)) ([a112f15](https://github.com/hatayama/unity-cli-loop/commit/a112f15e85b9150e58b34147300fb16b4fdeb19a))

## [3.3.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.3.0...dispatcher-v3.3.1) (2026-09-06)


### Bug Fixes

* uloop --help and uloop list now read skill descriptions from packages referenced by a relative file: path ([#2644](https://github.com/hatayama/unity-cli-loop/issues/2644)) ([5787362](https://github.com/hatayama/unity-cli-loop/commit/57873627bda7250f711a23757255c52109843f72))

## [3.3.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.2.2...dispatcher-v3.3.0) (2026-09-04)


### Features

* Bring the Unity Editor to the front faster on macOS ([#2569](https://github.com/hatayama/unity-cli-loop/issues/2569)) ([8dc9f74](https://github.com/hatayama/unity-cli-loop/commit/8dc9f74e9203f2e61ae3eeb2e5f7980851a7c16e))
* enable-pause-point can capture values right after the line runs with --snapshot-timing post-line ([#2543](https://github.com/hatayama/unity-cli-loop/issues/2543)) ([54aab03](https://github.com/hatayama/unity-cli-loop/commit/54aab031ccbc1fb980f77a10edad499f018c05d2))
* run-tests can filter by test class name ([#2536](https://github.com/hatayama/unity-cli-loop/issues/2536)) ([de91193](https://github.com/hatayama/unity-cli-loop/commit/de911932f26894f34bc9a26f1b6cc79e5c4a1a89))
* run-tests can keep the project's Enter Play Mode settings and survive the Domain Reload with --respect-enter-play-mode-settings ([#2529](https://github.com/hatayama/unity-cli-loop/issues/2529)) ([bec8e63](https://github.com/hatayama/unity-cli-loop/commit/bec8e63d7c41288178c8be56af8c2156f9eb1af7))
* Unity comes to the front faster on Windows ([#2568](https://github.com/hatayama/unity-cli-loop/issues/2568)) ([499c72e](https://github.com/hatayama/unity-cli-loop/commit/499c72ef21ff09ac1e8eba2b4d838e2b5fee0074))


### Bug Fixes

* First-run runner download now explains GitHub API rate limits and how to recover ([#2533](https://github.com/hatayama/unity-cli-loop/issues/2533)) ([fe3e1f3](https://github.com/hatayama/unity-cli-loop/commit/fe3e1f3d2fc180722480059018cc26068c567a8f))
* **hot-reload:** report stale patches and stop silent patch loss on run-tests ([#2588](https://github.com/hatayama/unity-cli-loop/issues/2588)) ([76b5af7](https://github.com/hatayama/unity-cli-loop/commit/76b5af777ac1891f906806907d44aaceecfb02a8))
* **pause-point:** accept --file/--line on clear-pause-point ([#2585](https://github.com/hatayama/unity-cli-loop/issues/2585)) ([e32591c](https://github.com/hatayama/unity-cli-loop/commit/e32591cfad069704c8f1d63dd74baf16fddbe0eb))

## [3.2.2](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.2.1...dispatcher-v3.2.2) (2026-09-02)


### Bug Fixes

* embed VERSIONINFO into Windows CLI binaries and document Defender false positives ([#2512](https://github.com/hatayama/unity-cli-loop/issues/2512)) ([01c219b](https://github.com/hatayama/unity-cli-loop/commit/01c219bcb16380ec4ff0d8216be394221cf0221b))
* **release-automation:** skip CLI stamps for description-only catalog changes ([#2502](https://github.com/hatayama/unity-cli-loop/issues/2502)) ([4c7b2c7](https://github.com/hatayama/unity-cli-loop/commit/4c7b2c7f11e86cb882135bb54429bd56bc5c3233))

## [3.2.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.2.0...dispatcher-v3.2.1) (2026-09-02)


### Bug Fixes

* Skill instructions now match what the tools actually guarantee ([#2498](https://github.com/hatayama/unity-cli-loop/issues/2498)) ([e839eef](https://github.com/hatayama/unity-cli-loop/commit/e839eefe29900eb370d8522fb2979c9e0db36127))

## [3.2.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.1.0...dispatcher-v3.2.0) (2026-09-02)


### Features

* **dispatcher:** refuse self-update for winget-managed installs ([e789c54](https://github.com/hatayama/unity-cli-loop/commit/e789c544fea774136b85cdaa6b496bbb6c4e03ab))

## [3.1.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.1...dispatcher-v3.1.0) (2026-08-31)


### Features

* run-tests can now keep, fail on, or discard unsaved editor changes ([#2478](https://github.com/hatayama/unity-cli-loop/issues/2478)) ([758fb12](https://github.com/hatayama/unity-cli-loop/commit/758fb12bc0c9ea7f199f59bcbfa6002485d6b41b))

## [3.0.1](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0...dispatcher-v3.0.1) (2026-08-31)


### Bug Fixes

* show the dispatcher version for interactive uloop -v inside V2 and V3 projects ([#2467](https://github.com/hatayama/unity-cli-loop/issues/2467)) ([9c79487](https://github.com/hatayama/unity-cli-loop/commit/9c79487224624bf52011867c5f57fbb9130fb283))

## [3.0.0](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.37...dispatcher-v3.0.0) (2026-08-31)


### Miscellaneous Chores

* force release 3.0.0 ([6233aa5](https://github.com/hatayama/unity-cli-loop/commit/6233aa514a2fb63103ae5780a42602de30becd28))

## [3.0.0-beta.37](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.36...dispatcher-v3.0.0-beta.37) (2026-08-28)


### Bug Fixes

* package install now finds the Unity project from the repository root ([#2448](https://github.com/hatayama/unity-cli-loop/issues/2448)) ([84e38db](https://github.com/hatayama/unity-cli-loop/commit/84e38dbc726110fbc37167b5dabd41608b59df7e))

## [3.0.0-beta.36](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.35...dispatcher-v3.0.0-beta.36) (2026-08-28)


### Features

* add set-code-optimization command and recommend permanent Debug for pause-point ([#2442](https://github.com/hatayama/unity-cli-loop/issues/2442)) ([3c54031](https://github.com/hatayama/unity-cli-loop/commit/3c540310a4e5a6a51ecccc5e04a47c6951a3352a))

## [3.0.0-beta.35](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.34...dispatcher-v3.0.0-beta.35) (2026-08-27)


### Bug Fixes

* skip dispatcher update download when already at the target version ([#2438](https://github.com/hatayama/unity-cli-loop/issues/2438)) ([cec5d09](https://github.com/hatayama/unity-cli-loop/commit/cec5d09584a51bcddcc4211d877508cc40b8ba29))

## [3.0.0-beta.34](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.33...dispatcher-v3.0.0-beta.34) (2026-08-27)


### Features

* retire the record-input CLI tool in favor of the Recordings window ([#2430](https://github.com/hatayama/unity-cli-loop/issues/2430)) ([54afc07](https://github.com/hatayama/unity-cli-loop/commit/54afc07bff66933dfcd23607e60317ce4c1419a5))

## [3.0.0-beta.33](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.32...dispatcher-v3.0.0-beta.33) (2026-08-25)


### ⚠ BREAKING CHANGES

* align CLI option names across first-party tools ([#2422](https://github.com/hatayama/unity-cli-loop/issues/2422))

### Features

* accept --file and --line on pause-point-status and await-pause-point ([#2411](https://github.com/hatayama/unity-cli-loop/issues/2411)) ([f650e36](https://github.com/hatayama/unity-cli-loop/commit/f650e36a6bcbd2880dba6ee385c59181895e756f))
* add a compact command-name listing to uloop list ([13f5d06](https://github.com/hatayama/unity-cli-loop/commit/13f5d06bba57bfb7f1afdb430dab4e2e7fd384d4))
* add a max-caller-frames option to enable-pause-point ([779c32b](https://github.com/hatayama/unity-cli-loop/commit/779c32b5af581bdca603be069f245711e4d4760d))
* add uloop hot-reload for live C# patching without domain reload ([#2254](https://github.com/hatayama/unity-cli-loop/issues/2254)) ([20e97f6](https://github.com/hatayama/unity-cli-loop/commit/20e97f69c6fd6f64095934a4eebdc18115329e6a))
* align CLI option names across first-party tools ([#2422](https://github.com/hatayama/unity-cli-loop/issues/2422)) ([2e4daff](https://github.com/hatayama/unity-cli-loop/commit/2e4daff6536a7febe88841d9c6104b2fbf8923ff))
* compile pending script changes before running tests ([5ab6770](https://github.com/hatayama/unity-cli-loop/commit/5ab6770185af6444b9074424fd88bb667cf8f67b))
* default hot-reload --files to sources changed since the last compile ([1c75e85](https://github.com/hatayama/unity-cli-loop/commit/1c75e85ade883553f691c91d116ed9501bb91835))
* default screenshot capture mode to rendering during Play Mode ([#2379](https://github.com/hatayama/unity-cli-loop/issues/2379)) ([393c11f](https://github.com/hatayama/unity-cli-loop/commit/393c11fa00e8cce3bb6e8058b0a06da56ec34233))
* focus a freshly launched Unity while waiting for readiness ([#2344](https://github.com/hatayama/unity-cli-loop/issues/2344)) ([a931e0d](https://github.com/hatayama/unity-cli-loop/commit/a931e0d3f8f98dcee1a40525a8fec3633c2760fb))
* gate pause-point hits with the hit-when condition ([#2405](https://github.com/hatayama/unity-cli-loop/issues/2405)) ([f5f4e33](https://github.com/hatayama/unity-cli-loop/commit/f5f4e3391e3a131b92d12288fbfe633b4a3c4914))
* include the running tool's elapsed time in single-flight busy rejections ([c5709bd](https://github.com/hatayama/unity-cli-loop/commit/c5709bd769e384249e2d0d4ea1235ad110e30b22))
* install skills into any directory with the new --output-dir option ([#2332](https://github.com/hatayama/unity-cli-loop/issues/2332)) ([f3c8051](https://github.com/hatayama/unity-cli-loop/commit/f3c8051de70e90c57ab03305649c44ca28c56d37))
* list all markers when pause-point-status omits --id ([#2413](https://github.com/hatayama/unity-cli-loop/issues/2413)) ([aee4288](https://github.com/hatayama/unity-cli-loop/commit/aee4288a2415efa148e335572442307402cb19e6))
* Remove the leftover uloop completion command ([50aa929](https://github.com/hatayama/unity-cli-loop/commit/50aa92925f963450e0becf6c113366b12ab2a42c))
* report interim compile-wait diagnostics so a stalled compile is visible before the timeout ([6d9c416](https://github.com/hatayama/unity-cli-loop/commit/6d9c4164f0797123084011054715fbc031a54dbb))


### Bug Fixes

* --trigger now rejects a leading uloop and shows the command to retry ([#2388](https://github.com/hatayama/unity-cli-loop/issues/2388)) ([9cefd73](https://github.com/hatayama/unity-cli-loop/commit/9cefd733403d6d5d74cde0cdbac511c1e80561bc))
* align clear-pause-point messages with ClearedCount for auto-disarmed and expired markers ([319159b](https://github.com/hatayama/unity-cli-loop/commit/319159bb6cffef137eef8c91eb97435a84b1fff2))
* describe CLI-only options in await-pause-point and pause-point-status help ([#2299](https://github.com/hatayama/unity-cli-loop/issues/2299)) ([7b237bd](https://github.com/hatayama/unity-cli-loop/commit/7b237bd2130c734733abbf3f920f6250a3885663))
* force TLS 1.2 and basic parsing for PowerShell installer downloads ([ea9e052](https://github.com/hatayama/unity-cli-loop/commit/ea9e0529a8b8565eac344a72582a1770c2c59d4e))
* Git Bash can install uloop from a zip without unzip ([cbcdc62](https://github.com/hatayama/unity-cli-loop/commit/cbcdc62b7fc1c1134522fb7f31cbb8c0c8863b9d))
* Windows uloop update can replace a running uloop.exe ([6857430](https://github.com/hatayama/unity-cli-loop/commit/6857430d1c33ab7e46c778eae318afdf2de53576))

## [3.0.0-beta.32](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.31...dispatcher-v3.0.0-beta.32) (2026-08-12)


### Features

* distribute uloop via a Homebrew tap ([#2157](https://github.com/hatayama/unity-cli-loop/issues/2157)) ([f882ea0](https://github.com/hatayama/unity-cli-loop/commit/f882ea0a9bc79cad97ae48dd4ea0ddc6e1a98dce))

## [3.0.0-beta.31] (2026-08-11)


## [3.0.0-beta.30](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.29...dispatcher-v3.0.0-beta.30) (2026-07-30)


### Bug Fixes

* terminal install works with curl alone by trusting the repository pin ([#2081](https://github.com/hatayama/unity-cli-loop/issues/2081)) ([58ec443](https://github.com/hatayama/unity-cli-loop/commit/58ec44303d69e1aa3e620f3c27b293218f4b5cc3))

## [3.0.0-beta.29](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.28...dispatcher-v3.0.0-beta.29) (2026-07-29)


### Features

* install the Unity package from the terminal with uloop package install ([#2078](https://github.com/hatayama/unity-cli-loop/issues/2078)) ([5e62a86](https://github.com/hatayama/unity-cli-loop/commit/5e62a86d880d05f15eb246ed5adbfa7ad5db74f7))

## [3.0.0-beta.28](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.27...dispatcher-v3.0.0-beta.28) (2026-07-29)


### Features

* check 3D physics hits with simulate-mouse-input --dry-run ([#2072](https://github.com/hatayama/unity-cli-loop/issues/2072)) ([24225f6](https://github.com/hatayama/unity-cli-loop/commit/24225f65af305fdb486ac80b36d3c0d01bb30d01))

## [3.0.0-beta.27](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.26...dispatcher-v3.0.0-beta.27) (2026-07-29)


### Features

* address pause point round 13-14 leftover improvements ([#2065](https://github.com/hatayama/unity-cli-loop/issues/2065)) ([ce21b4f](https://github.com/hatayama/unity-cli-loop/commit/ce21b4f5d1d3693cb9837288da15f4b43102fabe))

## [3.0.0-beta.26](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.25...dispatcher-v3.0.0-beta.26) (2026-07-29)


### Features

* address pause point round 13-14 verification feedback ([#2059](https://github.com/hatayama/unity-cli-loop/issues/2059)) ([62db173](https://github.com/hatayama/unity-cli-loop/commit/62db17327b467ab44250d1ca59f8b136129251ae))

## [3.0.0-beta.25](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.24...dispatcher-v3.0.0-beta.25) (2026-07-28)


### Features

* configurable compile wait timeout and working timeout recovery ([#2036](https://github.com/hatayama/unity-cli-loop/issues/2036)) ([fc867c3](https://github.com/hatayama/unity-cli-loop/commit/fc867c3914f979dbc8f31f26be4c5753f66e1c36))

## [3.0.0-beta.24](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.23...dispatcher-v3.0.0-beta.24) (2026-07-27)


### Bug Fixes

* V2 delegation notice now names the V2 CLI version that ran ([#2027](https://github.com/hatayama/unity-cli-loop/issues/2027)) ([5ed982d](https://github.com/hatayama/unity-cli-loop/commit/5ed982d6d523714355f33b7fe8856f773079afeb))

## [3.0.0-beta.23](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.22...dispatcher-v3.0.0-beta.23) (2026-07-27)


### Features

* Improve uloop CLI discoverability after E2E verification rounds ([#2023](https://github.com/hatayama/unity-cli-loop/issues/2023)) ([fcad6e7](https://github.com/hatayama/unity-cli-loop/commit/fcad6e7e7ff279ea160828caa938f9105d4a6c30))


### Bug Fixes

* Rename the global uloop launcher to dispatcher in user-facing text ([#1994](https://github.com/hatayama/unity-cli-loop/issues/1994)) ([3fdd062](https://github.com/hatayama/unity-cli-loop/commit/3fdd062d5821b746f2db142d7430a29a5a8ba9a0))
* Wait for V2 server readiness in uloop launch ([#2024](https://github.com/hatayama/unity-cli-loop/issues/2024)) ([0f076fc](https://github.com/hatayama/unity-cli-loop/commit/0f076fc20c9ede308cd6a9c3fb22302c58f85ef2))

## [3.0.0-beta.22](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.21...dispatcher-v3.0.0-beta.22) (2026-07-24)


### Bug Fixes

* Improve skills setup panel empty state and refresh scoping ([#1983](https://github.com/hatayama/unity-cli-loop/issues/1983)) ([caeb079](https://github.com/hatayama/unity-cli-loop/commit/caeb0799d78331162e1cae5c0572c8fc2ed6aa81))
* Tighten v3 migration skill guidance and align wizard prompt ([#1981](https://github.com/hatayama/unity-cli-loop/issues/1981)) ([7c8a4a2](https://github.com/hatayama/unity-cli-loop/commit/7c8a4a20a7cda853a9ddfdf966fa24c4ccfc5609))

## [3.0.0-beta.21](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.20...dispatcher-v3.0.0-beta.21) (2026-07-24)


### Features

* pause-point round 10 feedback improvements ([8b66c6a](https://github.com/hatayama/unity-cli-loop/commit/8b66c6a7e7066e82820b144b85a9b2d89ff071ed))


### Bug Fixes

* Windows CLI install robustness and uninstall message wording ([#1970](https://github.com/hatayama/unity-cli-loop/issues/1970)) ([40a12ad](https://github.com/hatayama/unity-cli-loop/commit/40a12add4b445293ee7a4820ae26c860068a2dac))

## [3.0.0-beta.20](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.0-beta.19...dispatcher-v3.0.0-beta.20) (2026-07-22)


### Features

* Round-8 pause-point usability improvements ([#1944](https://github.com/hatayama/unity-cli-loop/issues/1944)) ([1940cca](https://github.com/hatayama/unity-cli-loop/commit/1940cca1dea33377300cb06a13cb65ba9be85db9))

## [3.0.0-beta.19](https://github.com/hatayama/unity-cli-loop/releases/tag/dispatcher-v3.0.0-beta.19) (2026-07-21)

Version realignment: the dispatcher rejoins the 3.0.0-beta line. The 3.1.0-beta series existed only because an unintended dispatcher-v3.0.0 bootstrap release made release-please treat 3.0.0 as shipped. No functional changes.

## [3.1.0-beta.19](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.1.0-beta.18...dispatcher-v3.1.0-beta.19) (2026-07-20)


### Features

* dispatcher env override to use a locally built project runner ([#1863](https://github.com/hatayama/unity-cli-loop/issues/1863)) ([e6ec679](https://github.com/hatayama/unity-cli-loop/commit/e6ec67921fde80b5a8bdc5c3915618489d7f4615))


### Bug Fixes

* Launch no longer overclaims a crash for a stale UnityLockfile ([#1867](https://github.com/hatayama/unity-cli-loop/issues/1867)) ([7622db7](https://github.com/hatayama/unity-cli-loop/commit/7622db77b952243c1ca387ffca06af0fcf25217d))

## [3.1.0-beta.18](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.1.0-beta.17...dispatcher-v3.1.0-beta.18) (2026-07-20)


### Bug Fixes

* Runner-owned command flags and help no longer require a dispatcher release ([#1862](https://github.com/hatayama/unity-cli-loop/issues/1862)) ([96e75f8](https://github.com/hatayama/unity-cli-loop/commit/96e75f8a19c23e4c3d587e91efa3e52574716060))

## [3.1.0-beta.17](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.1.0-beta.16...dispatcher-v3.1.0-beta.17) (2026-07-19)


### Bug Fixes

* pause-pointの応答から重複情報を削減し、変数値だけを後から選んで取得できるように改善 ([#1857](https://github.com/hatayama/unity-cli-loop/issues/1857)) ([d507274](https://github.com/hatayama/unity-cli-loop/commit/d507274f14f61236aee30c3886139aa48c1a46d1))

## [3.1.0-beta.16](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.1.0-beta.15...dispatcher-v3.1.0-beta.16) (2026-07-19)


### Bug Fixes

* Detect V2 Unity projects with file:/embedded package references or ambiguous git cache generations ([#1847](https://github.com/hatayama/unity-cli-loop/issues/1847)) ([85509a8](https://github.com/hatayama/unity-cli-loop/commit/85509a8d5b50cf5354e0506332f5f335d012cfa4))

## [3.1.0-beta.15](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.1.0-beta.14...dispatcher-v3.1.0-beta.15) (2026-07-18)


### Bug Fixes

* align tool exit codes with response success ([#1824](https://github.com/hatayama/unity-cli-loop/issues/1824)) ([1cc123b](https://github.com/hatayama/unity-cli-loop/commit/1cc123b8d450b137ef489d55af0d13f9f587c16f))
* Launch V2 Unity projects without hanging ([#1826](https://github.com/hatayama/unity-cli-loop/issues/1826)) ([4ace5b4](https://github.com/hatayama/unity-cli-loop/commit/4ace5b49f3cbc7fa92ff7c3871f5064091c4b5cc))

## [3.1.0-beta.14](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.1.0-beta.13...dispatcher-v3.1.0-beta.14) (2026-07-17)


### Features

* Delegate V2 projects through the V3 dispatcher ([#1807](https://github.com/hatayama/unity-cli-loop/issues/1807)) ([3882b19](https://github.com/hatayama/unity-cli-loop/commit/3882b1913184dcbce0f94f6e5b6cf806b7405eb1))


### Bug Fixes

* make Windows v3 workflows reliable ([#1818](https://github.com/hatayama/unity-cli-loop/issues/1818)) ([21eae0a](https://github.com/hatayama/unity-cli-loop/commit/21eae0a96af05355cbf57eb3ab98dd7388fc7b2a))
* Project commands now work from paths containing glob characters ([#1810](https://github.com/hatayama/unity-cli-loop/issues/1810)) ([c56843a](https://github.com/hatayama/unity-cli-loop/commit/c56843a11e7e794d27c378dbaddeac90bf87be75))
* V2 delegation now recognizes SCP Git dependencies with path queries ([#1811](https://github.com/hatayama/unity-cli-loop/issues/1811)) ([b42f918](https://github.com/hatayama/unity-cli-loop/commit/b42f91857c51556102a35514da89c305d3feb1bf))

## [3.1.0-beta.13](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.1-beta.13...dispatcher-v3.1.0-beta.13) (2026-07-15)


### Features

* add pause-point watch expressions ([#1733](https://github.com/hatayama/unity-cli-loop/issues/1733)) ([875835f](https://github.com/hatayama/unity-cli-loop/commit/875835fc71deb70ccdc0bea0d67582a0d42a2f80))
* Improve CLI guidance for tool enums, busy errors, and dynamic-code diagnostics ([7318b9d](https://github.com/hatayama/unity-cli-loop/commit/7318b9d1dcead7b52241e88adab7538b47a5f95a))
* Pause point wait command is now await-pause-point ([#1698](https://github.com/hatayama/unity-cli-loop/issues/1698)) ([f1d0a9d](https://github.com/hatayama/unity-cli-loop/commit/f1d0a9d1c6c72a8699a2468e68a05262a50642dc))


### Bug Fixes

* bound Go external OS commands and propagate Ctrl+C cancellation ([#1738](https://github.com/hatayama/unity-cli-loop/issues/1738)) ([ddb0581](https://github.com/hatayama/unity-cli-loop/commit/ddb058124507d0207d371bcf988ef6449b0c0b66))
* compile-consistency — external scene hold, compile wait/TTL align, API Update guidance ([#1760](https://github.com/hatayama/unity-cli-loop/issues/1760)) ([247cb0c](https://github.com/hatayama/unity-cli-loop/commit/247cb0c62a6a87fd56dba0126334fb5061d4d081))
* Harden CLI distribution and Unity IPC security ([#1794](https://github.com/hatayama/unity-cli-loop/issues/1794)) ([b5ca16b](https://github.com/hatayama/unity-cli-loop/commit/b5ca16b34fc8359466183c0cac30f2d77e862212))
* Harden IPC contracts, empty RPC errors, and Settings async UI ([#1778](https://github.com/hatayama/unity-cli-loop/issues/1778)) ([0dffc75](https://github.com/hatayama/unity-cli-loop/commit/0dffc753bec575a29252430a59540ad3e0812848))
* Harden V2-to-V3 third-party migration for safe apply and reliable scans ([#1710](https://github.com/hatayama/unity-cli-loop/issues/1710)) ([b4fbb0d](https://github.com/hatayama/unity-cli-loop/commit/b4fbb0db6b8837e4036637e11684bc08da427935))

## [3.0.1-beta.13](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.1-beta.12...dispatcher-v3.0.1-beta.13) (2026-07-11)


### Bug Fixes

* Avoid misclassifying copied project error text ([0e821cc](https://github.com/hatayama/unity-cli-loop/commit/0e821cc94b12a03a0131ca64f76da2385432b23e))
* Busy responses now use the standard error envelope ([0aa2e7e](https://github.com/hatayama/unity-cli-loop/commit/0aa2e7e3355cb5e808c460cd3707a5f2ec0e7525))
* Dispatcher requires the project runner pin instead of parsing CliConstants ([#1501](https://github.com/hatayama/unity-cli-loop/issues/1501)) ([2012eb8](https://github.com/hatayama/unity-cli-loop/commit/2012eb882cf5bef0de72a49d2cda08f12586daf3))
* **dispatcher:** Verify dispatcher archive attestation before installer runs ([#1673](https://github.com/hatayama/unity-cli-loop/issues/1673)) ([1a49534](https://github.com/hatayama/unity-cli-loop/commit/1a4953464d7fa335ed73c2b71ef1e88485769ff6))
* **dispatcher:** Verify installer attestation before running self-update ([#1671](https://github.com/hatayama/unity-cli-loop/issues/1671)) ([109bc9f](https://github.com/hatayama/unity-cli-loop/commit/109bc9f2202b9adea817276624a6f5be77133c34))
* **dispatcher:** Verify project runner archive attestation before extraction ([#1672](https://github.com/hatayama/unity-cli-loop/issues/1672)) ([fa3313d](https://github.com/hatayama/unity-cli-loop/commit/fa3313d64ba98455015afc12acd6b407b4c52681))
* **install:** Validate ULOOP_VERSION shape before use ([#1675](https://github.com/hatayama/unity-cli-loop/issues/1675)) ([c09b683](https://github.com/hatayama/unity-cli-loop/commit/c09b683bd10c25626a72d7cac14db235f744aa1c))
* Local skill packages no longer include stale cached skills ([#1615](https://github.com/hatayama/unity-cli-loop/issues/1615)) ([9388b91](https://github.com/hatayama/unity-cli-loop/commit/9388b91801ea4ed76aa5c1251861a0efb9210d6c))
* Native uninstall now removes stale shell PATH setup ([#1498](https://github.com/hatayama/unity-cli-loop/issues/1498)) ([3450a1e](https://github.com/hatayama/unity-cli-loop/commit/3450a1ebe22d5a65f0c75d5ef1cd2a761ec3e5d5))
* Prefer synced tool definitions for help and completion ([603d178](https://github.com/hatayama/unity-cli-loop/commit/603d1783b0f67116d2f14091a02016d5e343d9f6))
* Read minimum version requirements from the project runner pin ([#1506](https://github.com/hatayama/unity-cli-loop/issues/1506)) ([18bf780](https://github.com/hatayama/unity-cli-loop/commit/18bf780dc31f6105902c383186e97c4aec7c8772))
* Reject malformed dispatcher minimum versions consistently ([aa8a2fc](https://github.com/hatayama/unity-cli-loop/commit/aa8a2fc0dd2bff438dbc1c58ed7216333342aa81))
* Remove the dispatcher contract integer generation ([#1504](https://github.com/hatayama/unity-cli-loop/issues/1504)) ([d2ddbce](https://github.com/hatayama/unity-cli-loop/commit/d2ddbce87d9bd68b53a1e202e9ce43996b61acf6))
* Retry incomplete project runner downloads ([3c8cea0](https://github.com/hatayama/unity-cli-loop/commit/3c8cea0e80c514e7f72684d11b13dbb38ffc600b))
* Shared IPC clients assign request IDs safely ([b7d6acc](https://github.com/hatayama/unity-cli-loop/commit/b7d6acc161083a3bd62ce9e66ba0d4f00937f05f))
* Shrink the project runner pin schema to two fields ([#1503](https://github.com/hatayama/unity-cli-loop/issues/1503)) ([adceaed](https://github.com/hatayama/unity-cli-loop/commit/adceaedd78a8b7f608f5c2179e1ee799fdecb136))
* Verify dispatcher self-update installers ([0d132e2](https://github.com/hatayama/unity-cli-loop/commit/0d132e2b6cb10691cbd7ed9299b11bc4da8d03b1))

## [3.0.1-beta.12](https://github.com/hatayama/unity-cli-loop/compare/dispatcher-v3.0.1-beta.11...dispatcher-v3.0.1-beta.12) (2026-07-03)


### Bug Fixes

* Correct misleading dispatcher error and help messages ([#1464](https://github.com/hatayama/unity-cli-loop/issues/1464)) ([439835f](https://github.com/hatayama/unity-cli-loop/commit/439835f716efe48d7fed2376e6f4eff0f1bdeba7))

## [3.0.1-beta.11](https://github.com/hatayama/unity-cli-loop/releases/tag/dispatcher-v3.0.1-beta.11) (2026-07-03)

Initial changelog entry. Earlier dispatcher releases predate Release Please management; see the GitHub releases page for their notes.
