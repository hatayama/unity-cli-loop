# Changelog

## [3.48.0](https://github.com/hatayama/unity-cli-loop/compare/v3.47.0...v3.48.0) (2027-01-02)


### Features

* capture what any camera of the scene sees with screenshot --camera ([#3916](https://github.com/hatayama/unity-cli-loop/issues/3916)) ([77a9018](https://github.com/hatayama/unity-cli-loop/commit/77a9018dd52f20236102621ff07d4ea5c39902ae))
* create a Unity project that is ready for uloop with one command ([#3928](https://github.com/hatayama/unity-cli-loop/issues/3928)) ([80e5ec1](https://github.com/hatayama/unity-cli-loop/commit/80e5ec1bb201328b14d8dc0367ebd052c86410d2))
* run the EditMode and PlayMode tests with one run-tests command ([#3915](https://github.com/hatayama/unity-cli-loop/issues/3915)) ([e16b299](https://github.com/hatayama/unity-cli-loop/commit/e16b299ef90257b2763674d9a18711332e8be351))


### Bug Fixes

* a hot-reloaded edit of a short method shows in the running game ([#3922](https://github.com/hatayama/unity-cli-loop/issues/3922)) ([0c4fe72](https://github.com/hatayama/unity-cli-loop/commit/0c4fe72380ae8b7317524be6e27b76ebc82ccd22))
* a rendering screenshot shows the scene as it is outside Play Mode ([#3918](https://github.com/hatayama/unity-cli-loop/issues/3918)) ([6673c8a](https://github.com/hatayama/unity-cli-loop/commit/6673c8a61441adc9ba0c0e2232a0efb5177f01ae))
* hot reload applies += and -= on events other assemblies cannot reach ([#3941](https://github.com/hatayama/unity-cli-loop/issues/3941)) ([7a4d98c](https://github.com/hatayama/unity-cli-loop/commit/7a4d98c339a622e746535604d02870367bb59179))
* hot reload applies conditional calls, nested initializers and classes among directives ([#3945](https://github.com/hatayama/unity-cli-loop/issues/3945)) ([4cbc0e3](https://github.com/hatayama/unity-cli-loop/commit/4cbc0e39eecb51681bbffc8d1c90c8dbf20a1122))
* hot reload keeps the caller's name and refuses uses that would fail when they run ([#3943](https://github.com/hatayama/unity-cli-loop/issues/3943)) ([0cf55da](https://github.com/hatayama/unity-cli-loop/commit/0cf55dae6843b59ba9b465259a351f2c558cc3ee))
* hot reload refuses a use that would reach another member than the source means ([#3947](https://github.com/hatayama/unity-cli-loop/issues/3947)) ([1abdb99](https://github.com/hatayama/unity-cli-loop/commit/1abdb9905aa4329393a6ed627773e22eb844dab9))
* hot reload refuses an added member that only the compiler calls ([#3944](https://github.com/hatayama/unity-cli-loop/issues/3944)) ([48a914e](https://github.com/hatayama/unity-cli-loop/commit/48a914e1415b9f32bc83de60d45f34908869218b))
* hot reload refuses two more kinds of getter use it cannot run ([#3936](https://github.com/hatayama/unity-cli-loop/issues/3936)) ([e928739](https://github.com/hatayama/unity-cli-loop/commit/e928739da49a9d820df265ebd2726a1fc2ee5e27))
* hot reload works in a project with a long path on Windows ([#3924](https://github.com/hatayama/unity-cli-loop/issues/3924)) ([aa279c7](https://github.com/hatayama/unity-cli-loop/commit/aa279c70b0169f020fd1abaf25e8861d185592e7))
* launch stops waiting for an Editor that answers but cannot run C# ([#3930](https://github.com/hatayama/unity-cli-loop/issues/3930)) ([3f61c2a](https://github.com/hatayama/unity-cli-loop/commit/3f61c2a146c0c2858beb61a5cda3cc788c3065a2))
* run-tests finds the PlayMode tests on every run in Unity 6000.6 ([#3917](https://github.com/hatayama/unity-cli-loop/issues/3917)) ([b6cde7c](https://github.com/hatayama/unity-cli-loop/commit/b6cde7c7e8b06333228d05dcc9412ed74f1f8bd4))
* the package's windows open in a project with a long path on Windows ([#3926](https://github.com/hatayama/unity-cli-loop/issues/3926)) ([3c13a18](https://github.com/hatayama/unity-cli-loop/commit/3c13a180b715ab41b73a04f664765556949bba5d))
* the Recordings window's buttons keep their width while active ([#3927](https://github.com/hatayama/unity-cli-loop/issues/3927)) ([669b20d](https://github.com/hatayama/unity-cli-loop/commit/669b20df32a34b4c044e8f5feb7d3943e8fd75d8))


### Performance Improvements

* run-tests answers as soon as the tests and their cleanup are done ([#3914](https://github.com/hatayama/unity-cli-loop/issues/3914)) ([75a6a3a](https://github.com/hatayama/unity-cli-loop/commit/75a6a3afe42dba858ebec9c2528f86545eafa25d))

## [3.47.0](https://github.com/hatayama/unity-cli-loop/compare/v3.46.0...v3.47.0) (2026-12-29)


### Features

* compile says when nothing changed since it last failed ([#3911](https://github.com/hatayama/unity-cli-loop/issues/3911)) ([d464f67](https://github.com/hatayama/unity-cli-loop/commit/d464f6762989bc5a6aefd244c1cc2fb9d12d45c5))
* execute-dynamic-code --undoable puts the scenes back when the code fails ([#3894](https://github.com/hatayama/unity-cli-loop/issues/3894)) ([c20ec90](https://github.com/hatayama/unity-cli-loop/commit/c20ec90e523c9b47cdc2192ee26cee8a8e835f7d))
* launch says how to install the Unity version a project needs ([#3895](https://github.com/hatayama/unity-cli-loop/issues/3895)) ([6d08272](https://github.com/hatayama/unity-cli-loop/commit/6d082728b6ccc765cf4fe248fe69af46389b6090))
* launch says what keeps uloop from loading ([#3902](https://github.com/hatayama/unity-cli-loop/issues/3902)) ([af55c81](https://github.com/hatayama/unity-cli-loop/commit/af55c81e7535fd0cdb059a88a3b15263e54d9d12))
* read only the logs that came after an earlier get-logs answer ([#3896](https://github.com/hatayama/unity-cli-loop/issues/3896)) ([d2803da](https://github.com/hatayama/unity-cli-loop/commit/d2803da90e76ad9003601b06126e01653afad9e0))
* run-tests can run only the tests a change can affect ([#3910](https://github.com/hatayama/unity-cli-loop/issues/3910)) ([da9d4d8](https://github.com/hatayama/unity-cli-loop/commit/da9d4d8c34eb52e5eaf9381487afd5de0db4492a))
* write a custom tool as one static method ([#3897](https://github.com/hatayama/unity-cli-loop/issues/3897)) ([e275731](https://github.com/hatayama/unity-cli-loop/commit/e27573179eabb54e8801931532761d9d544f313d))


### Bug Fixes

* a custom tool that gives up on its own gets an answer ([#3904](https://github.com/hatayama/unity-cli-loop/issues/3904)) ([e2b5c87](https://github.com/hatayama/unity-cli-loop/commit/e2b5c873301efa93ca512f4a09da17f08ce1865a))
* find-game-objects refuses what it cannot search for ([#3907](https://github.com/hatayama/unity-cli-loop/issues/3907)) ([2072726](https://github.com/hatayama/unity-cli-loop/commit/20727265aff28370dff387602a0ca1cf4e305e81))
* find-game-objects says what it leaves out ([#3905](https://github.com/hatayama/unity-cli-loop/issues/3905)) ([2161ce4](https://github.com/hatayama/unity-cli-loop/commit/2161ce4ef75ccce5eb1f50360a56189e39b4fbf8))
* find-game-objects says when only inactive objects match ([#3909](https://github.com/hatayama/unity-cli-loop/issues/3909)) ([4f1054b](https://github.com/hatayama/unity-cli-loop/commit/4f1054bc910f651ae50862ee7d396425796f6c1f))
* get-hierarchy counts the scripts Unity cannot find ([#3908](https://github.com/hatayama/unity-cli-loop/issues/3908)) ([12fa36b](https://github.com/hatayama/unity-cli-loop/commit/12fa36ba58a09ba7e6332b854a069e531ab8debf))
* get-logs refuses search options without a search text ([#3906](https://github.com/hatayama/unity-cli-loop/issues/3906)) ([52a0e97](https://github.com/hatayama/unity-cli-loop/commit/52a0e978cb36c172181134a9298dd8b21f459ccc))
* launch names the log of an Editor that ended before it was ready ([#3901](https://github.com/hatayama/unity-cli-loop/issues/3901)) ([ca08173](https://github.com/hatayama/unity-cli-loop/commit/ca0817386f469ab4c01129e1d085b8435755d9ba))


### Performance Improvements

* get-logs reads only the log entries an answer needs ([#3903](https://github.com/hatayama/unity-cli-loop/issues/3903)) ([215c8da](https://github.com/hatayama/unity-cli-loop/commit/215c8da0e90c400c70d578ba979cf942c77e1d89))

## [3.46.0](https://github.com/hatayama/unity-cli-loop/compare/v3.45.0...v3.46.0) (2026-12-28)


### Features

* a command waits for the running one instead of being refused ([#3889](https://github.com/hatayama/unity-cli-loop/issues/3889)) ([f13c1c4](https://github.com/hatayama/unity-cli-loop/commit/f13c1c4ebff8c5857f35155996fc408f67fd0bce))
* compile loads packages that were edited on disk ([#3888](https://github.com/hatayama/unity-cli-loop/issues/3888)) ([faacda2](https://github.com/hatayama/unity-cli-loop/commit/faacda28666d93df2b873ffb6ed252a2fe23679f))
* execute-dynamic-code returns lists, dictionaries and objects as JSON ([#3885](https://github.com/hatayama/unity-cli-loop/issues/3885)) ([8d45ff9](https://github.com/hatayama/unity-cli-loop/commit/8d45ff94fff2af8afa765c5e6d41806791a47873))
* find-game-objects shows every Inspector field ([#3886](https://github.com/hatayama/unity-cli-loop/issues/3886)) ([2151c9b](https://github.com/hatayama/unity-cli-loop/commit/2151c9beb8efc912e111d8178607b2923ef606eb))
* get-hierarchy and find-game-objects can read inside a prefab asset ([#3883](https://github.com/hatayama/unity-cli-loop/issues/3883)) ([57f63ae](https://github.com/hatayama/unity-cli-loop/commit/57f63aeb7ec7cbcd4bef5c2b1b68a255ac047912))
* get-logs joins repeated logs and prints each stack trace once ([#3870](https://github.com/hatayama/unity-cli-loop/issues/3870)) ([4500f4a](https://github.com/hatayama/unity-cli-loop/commit/4500f4a5484f6dd1d58b7b9fb6d2e1e93b0a95ff))
* pause-point answers name a file for the history and keep counts-only answers short ([#3867](https://github.com/hatayama/unity-cli-loop/issues/3867)) ([63215c1](https://github.com/hatayama/unity-cli-loop/commit/63215c1b6204483cfd0f88a1ed8203d1c926eadb))
* profile measures what makes Play Mode slow, down to the source line ([#3893](https://github.com/hatayama/unity-cli-loop/issues/3893)) ([5339b77](https://github.com/hatayama/unity-cli-loop/commit/5339b772516374887c454ba145bfb21fdc0d4618))
* run-tests can select a category and list the tests without running them ([#3884](https://github.com/hatayama/unity-cli-loop/issues/3884)) ([554c285](https://github.com/hatayama/unity-cli-loop/commit/554c28528d97777110d00394254870bc9388095a))
* Snippets can declare classes, structs and other types next to their statements ([#3882](https://github.com/hatayama/unity-cli-loop/issues/3882)) ([99add58](https://github.com/hatayama/unity-cli-loop/commit/99add58e0b58f8cc54d4dd27414fe2e155cbdcb4))


### Bug Fixes

* a batch Editor keeps the set Game View size for its first camera ([#3869](https://github.com/hatayama/unity-cli-loop/issues/3869)) ([cc472c2](https://github.com/hatayama/unity-cli-loop/commit/cc472c26510edb3ccaabaca4228e8ec6747d6007))
* commands that did nothing no longer report success ([#3876](https://github.com/hatayama/unity-cli-loop/issues/3876)) ([5b0a27a](https://github.com/hatayama/unity-cli-loop/commit/5b0a27aec21ec4d91f9dd4991c254073fe7fe947))
* commands work on a batch Editor that another tool opened, and launch never stops it ([#3880](https://github.com/hatayama/unity-cli-loop/issues/3880)) ([d9f3869](https://github.com/hatayama/unity-cli-loop/commit/d9f386965df94ed71d8820452c7ad007e9eda204))
* compile --force-recompile returns the real result ([#3887](https://github.com/hatayama/unity-cli-loop/issues/3887)) ([35605b0](https://github.com/hatayama/unity-cli-loop/commit/35605b0f7eebd2b26c2bae6ec5a64dc7498e3f10))
* compile on Unity 2022.3.0 to 2022.3.22 and on 2023.1 ([#3868](https://github.com/hatayama/unity-cli-loop/issues/3868)) ([b4a842d](https://github.com/hatayama/unity-cli-loop/commit/b4a842dd3960275df6eadf6c951c47f953dae024))
* execute-dynamic-code accepts using declarations with an explicit type ([#3874](https://github.com/hatayama/unity-cli-loop/issues/3874)) ([c53b29a](https://github.com/hatayama/unity-cli-loop/commit/c53b29af757fa5035d436228f1ff6709e9bed536))
* game-view-mode --device accepts a device name without its size ([#3877](https://github.com/hatayama/unity-cli-loop/issues/3877)) ([4c023ad](https://github.com/hatayama/unity-cli-loop/commit/4c023ad573da36a3dea8dd13b68afe35416b7cee))
* get-logs refuses values it cannot use and says why ([#3875](https://github.com/hatayama/unity-cli-loop/issues/3875)) ([0949843](https://github.com/hatayama/unity-cli-loop/commit/0949843609b2fc17457476fdc8dae79f9ba98586))
* keep snippet text unchanged and let snippets see hot-reloaded methods ([#3892](https://github.com/hatayama/unity-cli-loop/issues/3892)) ([6460aa2](https://github.com/hatayama/unity-cli-loop/commit/6460aa2763efb6978de936f173a1295cb3b3a1d8))
* Key and mouse simulation now says why it cannot work with the old Input Manager ([#3881](https://github.com/hatayama/unity-cli-loop/issues/3881)) ([dcdd031](https://github.com/hatayama/unity-cli-loop/commit/dcdd031f49df49d8064f7f54f52a8518e2370c76))
* run-tests refuses what cannot run instead of waiting or running everything ([#3879](https://github.com/hatayama/unity-cli-loop/issues/3879)) ([8920559](https://github.com/hatayama/unity-cli-loop/commit/892055931fad45d46e830549748ad6485ee038c6))
* screenshot captures the window it names and renders the game in Edit Mode ([#3878](https://github.com/hatayama/unity-cli-loop/issues/3878)) ([4f3c9f8](https://github.com/hatayama/unity-cli-loop/commit/4f3c9f8283696894dcb389f6256016823a5ce5b1))

## [3.45.0](https://github.com/hatayama/unity-cli-loop/compare/v3.44.0...v3.45.0) (2026-12-27)


### Features

* game-view-mode closes the view with --to None and reports the render size and dpi ([#3856](https://github.com/hatayama/unity-cli-loop/issues/3856)) ([9c74c15](https://github.com/hatayama/unity-cli-loop/commit/9c74c154e39f27a8f2400ad79c7d89356645114a))
* launch and status report a silent Editor log before the uloop server is up ([#3851](https://github.com/hatayama/unity-cli-loop/issues/3851)) ([5e09b95](https://github.com/hatayama/unity-cli-loop/commit/5e09b9517c856339059df20c8ddc129953a6bd71))
* launch and status report the compile error count ([#3855](https://github.com/hatayama/unity-cli-loop/issues/3855)) ([5d3ba78](https://github.com/hatayama/unity-cli-loop/commit/5d3ba78e59fa7ff8f39dc9d795400b72ca866dfa))
* pause points pick an object by name and can answer with counts only, and cancel says whether the command ended ([#3866](https://github.com/hatayama/unity-cli-loop/issues/3866)) ([a932305](https://github.com/hatayama/unity-cli-loop/commit/a9323059b7508cfa91bb8ff45c82a7efaa9e0e04))
* record-video keeps odd sizes unscaled and records a lead before the trigger ([#3854](https://github.com/hatayama/unity-cli-loop/issues/3854)) ([f508885](https://github.com/hatayama/unity-cli-loop/commit/f5088855f6c1959fa2f7c4788429ec01a68d55ff))
* rendering screenshots report the game moment their image was read at ([#3852](https://github.com/hatayama/unity-cli-loop/issues/3852)) ([8373ea5](https://github.com/hatayama/unity-cli-loop/commit/8373ea581324095e96ed1f4ecd5c65aa8050a8e6))
* replay-input rejects invalid recordings and documents the recording format ([#3859](https://github.com/hatayama/unity-cli-loop/issues/3859)) ([e6167f2](https://github.com/hatayama/unity-cli-loop/commit/e6167f2b3293d294c4110dbaf8f7bbb1c108c0ad))


### Bug Fixes

* a batch Editor with nothing to do no longer keeps the CPU busy ([#3865](https://github.com/hatayama/unity-cli-loop/issues/3865)) ([345d741](https://github.com/hatayama/unity-cli-loop/commit/345d7415d2a4afd8c04ef21d909c4e2423c53188))
* refuse Debug switches in Play Mode that Unity would hold or stop for ([#3858](https://github.com/hatayama/unity-cli-loop/issues/3858)) ([a23cd05](https://github.com/hatayama/unity-cli-loop/commit/a23cd0598d70f7ff1ca881d8e1c9e4d3a82e4501))

## [3.44.0](https://github.com/hatayama/unity-cli-loop/compare/v3.43.0...v3.44.0) (2026-12-26)


### Features

* launch says how long the main thread has been still while it waits ([#3844](https://github.com/hatayama/unity-cli-loop/issues/3844)) ([5b48556](https://github.com/hatayama/unity-cli-loop/commit/5b485565c127f89d218967fb81575451791da238))
* screenshot runs a trigger, waits a delay, and takes a chosen file name ([#3845](https://github.com/hatayama/unity-cli-loop/issues/3845)) ([80932a0](https://github.com/hatayama/unity-cli-loop/commit/80932a0f63bd69aa8420be66636dc0b27244e144))


### Bug Fixes

* status reports MainThreadBlocked when the running command only waits for a stalled main thread ([#3843](https://github.com/hatayama/unity-cli-loop/issues/3843)) ([18b8809](https://github.com/hatayama/unity-cli-loop/commit/18b8809a149070386b3e241f2c1a35cdd62415be))

## [3.43.0](https://github.com/hatayama/unity-cli-loop/compare/v3.42.1...v3.43.0) (2026-12-21)


### Features

* record-video --track draws runtime values below the video and reports them per frame ([#3838](https://github.com/hatayama/unity-cli-loop/issues/3838)) ([383939d](https://github.com/hatayama/unity-cli-loop/commit/383939d14638d0a5ed2572c62aa9fc0db7297db2))

## [3.42.1](https://github.com/hatayama/unity-cli-loop/compare/v3.42.0...v3.42.1) (2026-12-19)


### Bug Fixes

* find-game-objects tells a missing object from a switched-off or hidden one ([#3835](https://github.com/hatayama/unity-cli-loop/issues/3835)) ([84d4c1d](https://github.com/hatayama/unity-cli-loop/commit/84d4c1d1e642827a52f9c98e6aec19435674e16f))

## [3.42.0](https://github.com/hatayama/unity-cli-loop/compare/v3.41.0...v3.42.0) (2026-12-19)


### Features

* simulate-mouse-ui says why a uGUI click did nothing ([#3832](https://github.com/hatayama/unity-cli-loop/issues/3832)) ([8f2bd1a](https://github.com/hatayama/unity-cli-loop/commit/8f2bd1a45215b6ddb3ad7373db71748e98f44c94))


### Bug Fixes

* Releasing a pause that is not there no longer opens a Game view in a batch Editor ([#3833](https://github.com/hatayama/unity-cli-loop/issues/3833)) ([4f47187](https://github.com/hatayama/unity-cli-loop/commit/4f471879d4379d11e141dd4079b6fa538b7d4a82))

## [3.41.0](https://github.com/hatayama/unity-cli-loop/compare/v3.40.2...v3.41.0) (2026-12-18)


### Features

* record-video records the Play Mode audio with --audio ([#3828](https://github.com/hatayama/unity-cli-loop/issues/3828)) ([29e3d6c](https://github.com/hatayama/unity-cli-loop/commit/29e3d6c4f36a13071d93ae75cb808f24d245e723))

## [3.40.2](https://github.com/hatayama/unity-cli-loop/compare/v3.40.1...v3.40.2) (2026-12-18)


### Bug Fixes

* A canceled key press always releases the key it pressed ([#3825](https://github.com/hatayama/unity-cli-loop/issues/3825)) ([6763b1c](https://github.com/hatayama/unity-cli-loop/commit/6763b1cea3178145a7c13e76bdcbe3f41ccc7317))
* Clicks on drag-only elements name the element, and annotated click points stay on screen ([#3826](https://github.com/hatayama/unity-cli-loop/issues/3826)) ([1958c8f](https://github.com/hatayama/unity-cli-loop/commit/1958c8f37862805b261b675e8a817432e1f04166))

## [3.40.1](https://github.com/hatayama/unity-cli-loop/compare/v3.40.0...v3.40.1) (2026-12-18)


### Bug Fixes

* Linux batch Editors without an X display lay out the Play Mode screen and open no windows ([#3823](https://github.com/hatayama/unity-cli-loop/issues/3823)) ([c29d52f](https://github.com/hatayama/unity-cli-loop/commit/c29d52ff8496771d3593ff307adcac0984fbe2b7))

## [3.40.0](https://github.com/hatayama/unity-cli-loop/compare/v3.39.16...v3.40.0) (2026-12-17)


### Features

* A Linux batch Editor starts without an X display ([#3819](https://github.com/hatayama/unity-cli-loop/issues/3819)) ([86963f1](https://github.com/hatayama/unity-cli-loop/commit/86963f13e9d557ffb5e79377300d27ea525f1aa3))

## [3.39.16](https://github.com/hatayama/unity-cli-loop/compare/v3.39.15...v3.39.16) (2026-12-17)


### Bug Fixes

* A Windows GUI Editor without a Game view captures and takes input at the windowless size ([#3815](https://github.com/hatayama/unity-cli-loop/issues/3815)) ([25d4d16](https://github.com/hatayama/unity-cli-loop/commit/25d4d165487c0c55c02da7e98c9ef93407d90cca))
* Annotated click points are no longer taken by the other UI system ([#3816](https://github.com/hatayama/unity-cli-loop/issues/3816)) ([26c8090](https://github.com/hatayama/unity-cli-loop/commit/26c809066ff8dd528061c465b134ce3040517257))
* Captures without a Game view no longer cause an error or a pause on the Built-in pipeline ([#3814](https://github.com/hatayama/unity-cli-loop/issues/3814)) ([b6dd91c](https://github.com/hatayama/unity-cli-loop/commit/b6dd91c50b2cd32e850216aff657dc11e6defffb))
* get-logs --log-type Error also lists errors that Unity itself writes ([#3813](https://github.com/hatayama/unity-cli-loop/issues/3813)) ([fea304b](https://github.com/hatayama/unity-cli-loop/commit/fea304b57be766f22e64dbc5782a90a6643fb27a))

## [3.39.15](https://github.com/hatayama/unity-cli-loop/compare/v3.39.14...v3.39.15) (2026-12-16)


### Bug Fixes

* set-game-view-size no longer opens a window in a batch Editor ([#3809](https://github.com/hatayama/unity-cli-loop/issues/3809)) ([bad5c7e](https://github.com/hatayama/unity-cli-loop/commit/bad5c7e2307dcd7a044e0e229492ad86112f4ac9))

## [3.39.14](https://github.com/hatayama/unity-cli-loop/compare/v3.39.13...v3.39.14) (2026-12-16)


### Bug Fixes

* Recording a clip brings Unity to the front only when frames would be missed, and gives the front back ([#3799](https://github.com/hatayama/unity-cli-loop/issues/3799)) ([50623c9](https://github.com/hatayama/unity-cli-loop/commit/50623c9087cb3640fe78a3e3c6989eb5114b83b6))
* Screenshots and recordings show the current game when another tab covers the Game tab ([#3806](https://github.com/hatayama/unity-cli-loop/issues/3806)) ([ff6ab36](https://github.com/hatayama/unity-cli-loop/commit/ff6ab36b150b6be1a9cd40522c4256092f20e2e8))

## [3.39.13](https://github.com/hatayama/unity-cli-loop/compare/v3.39.12...v3.39.13) (2026-12-15)


### Bug Fixes

* Play Mode started by uloop now keeps its speed behind other windows with Unity's default settings ([#3800](https://github.com/hatayama/unity-cli-loop/issues/3800)) ([942e8dd](https://github.com/hatayama/unity-cli-loop/commit/942e8ddabea4c9f90f09bd1de412e1c256a91b48))

## [3.39.12](https://github.com/hatayama/unity-cli-loop/compare/v3.39.11...v3.39.12) (2026-12-15)


### Bug Fixes

* Agents are no longer told to bring Unity to the front when nothing needs it ([#3797](https://github.com/hatayama/unity-cli-loop/issues/3797)) ([e58e653](https://github.com/hatayama/unity-cli-loop/commit/e58e65371b8207ec97a8e08ce9d7b2199a9eb99e))

## [3.39.11](https://github.com/hatayama/unity-cli-loop/compare/v3.39.10...v3.39.11) (2026-12-15)


### Bug Fixes

* set-code-optimization now waits until Unity has recompiled in Debug ([#3794](https://github.com/hatayama/unity-cli-loop/issues/3794)) ([f2fc56a](https://github.com/hatayama/unity-cli-loop/commit/f2fc56a6af3582ee28325e62ffdd3fdc87ecd6d2))

## [3.39.10](https://github.com/hatayama/unity-cli-loop/compare/v3.39.9...v3.39.10) (2026-12-15)


### Bug Fixes

* Resuming Play Mode no longer opens a Game view in a batch Editor ([#3790](https://github.com/hatayama/unity-cli-loop/issues/3790)) ([1e968e5](https://github.com/hatayama/unity-cli-loop/commit/1e968e5cf4297692953e67c3a9dfa13de9e91631))

## [3.39.9](https://github.com/hatayama/unity-cli-loop/compare/v3.39.8...v3.39.9) (2026-12-15)


### Bug Fixes

* Keyboard and mouse simulation works in a Windows batch Editor ([#3788](https://github.com/hatayama/unity-cli-loop/issues/3788)) ([16e9ef3](https://github.com/hatayama/unity-cli-loop/commit/16e9ef3ff61328b38d545eeb28a5c916517126a4))

## [3.39.8](https://github.com/hatayama/unity-cli-loop/compare/v3.39.7...v3.39.8) (2026-12-15)


### Bug Fixes

* Rendering screenshots and Game View recordings are no longer upside down on OpenGL ([#3785](https://github.com/hatayama/unity-cli-loop/issues/3785)) ([127cf13](https://github.com/hatayama/unity-cli-loop/commit/127cf138e2aa9e06c3953b8554c8ebfb08a2ab57))
* Screenshots and recordings without a Game view no longer show cyan placeholder shaders ([#3786](https://github.com/hatayama/unity-cli-loop/issues/3786)) ([e7cb793](https://github.com/hatayama/unity-cli-loop/commit/e7cb793f34d3a7d4ac92c8b4078c0e2a1a09e0c0))

## [3.39.7](https://github.com/hatayama/unity-cli-loop/compare/v3.39.6...v3.39.7) (2026-12-14)


### Bug Fixes

* Rendering screenshots and Game View recordings work in a macOS or Linux GUI Editor with no Game view ([#3782](https://github.com/hatayama/unity-cli-loop/issues/3782)) ([7f5e4aa](https://github.com/hatayama/unity-cli-loop/commit/7f5e4aaaba0e6906ad6efc5a84e899b849be0988))

## [3.39.6](https://github.com/hatayama/unity-cli-loop/compare/v3.39.5...v3.39.6) (2026-12-14)


### Bug Fixes

* A Windows batch Editor returns Screen to the windowless size after its Game window closes ([#3779](https://github.com/hatayama/unity-cli-loop/issues/3779)) ([16a9e61](https://github.com/hatayama/unity-cli-loop/commit/16a9e612f1a0922b63e77d47729429fa2aedfb8f))

## [3.39.5](https://github.com/hatayama/unity-cli-loop/compare/v3.39.4...v3.39.5) (2026-12-14)


### Bug Fixes

* Play Mode in a macOS or Linux GUI Editor with no Game view uses the windowless size instead of a closed Game view's size ([#3777](https://github.com/hatayama/unity-cli-loop/issues/3777)) ([bfba2f3](https://github.com/hatayama/unity-cli-loop/commit/bfba2f305ae898d627455378273bc70428f6c4d6))

## [3.39.4](https://github.com/hatayama/unity-cli-loop/compare/v3.39.3...v3.39.4) (2026-12-14)


### Bug Fixes

* Simulated mouse buttons and keys interrupted by a pause are released for gameplay when Play Mode resumes ([#3774](https://github.com/hatayama/unity-cli-loop/issues/3774)) ([a5fcf2c](https://github.com/hatayama/unity-cli-loop/commit/a5fcf2cbdece2a0eec8e6e71f470a09656194824))

## [3.39.3](https://github.com/hatayama/unity-cli-loop/compare/v3.39.2...v3.39.3) (2026-12-14)


### Bug Fixes

* A compile Unity holds until Play Mode ends no longer locks a batch Editor ([#3764](https://github.com/hatayama/unity-cli-loop/issues/3764)) ([2d51440](https://github.com/hatayama/unity-cli-loop/commit/2d51440e8a96465083b0a785dc9d825100ccda9a))
* Batch Editors say how to get a window when none is open to capture or record ([#3769](https://github.com/hatayama/unity-cli-loop/issues/3769)) ([a317e88](https://github.com/hatayama/unity-cli-loop/commit/a317e88ef6624c5317a34562d7dfed95e4af640e))
* Busy errors and uloop status tell callers to stop Play Mode while Unity holds a compile ([#3767](https://github.com/hatayama/unity-cli-loop/issues/3767)) ([668fd46](https://github.com/hatayama/unity-cli-loop/commit/668fd46f608af756522a93439ba0fae8c52c7e15))
* Closing the Game view in a macOS or Linux batch Editor puts Screen back to the windowless size ([#3768](https://github.com/hatayama/unity-cli-loop/issues/3768)) ([27772cf](https://github.com/hatayama/unity-cli-loop/commit/27772cf20d2a193b2d30193aadb1bae46ef5228b))
* set-game-view-size --reset closes the Game View it opened in a macOS or Linux batch Editor ([#3771](https://github.com/hatayama/unity-cli-loop/issues/3771)) ([2518798](https://github.com/hatayama/unity-cli-loop/commit/2518798e3f58f0e9087d3efd0b8382a157387de3))

## [3.39.2](https://github.com/hatayama/unity-cli-loop/compare/v3.39.1...v3.39.2) (2026-12-14)


### Bug Fixes

* Reset the camera render size after a Game window closes in macOS and Linux batch Editors ([#3760](https://github.com/hatayama/unity-cli-loop/issues/3760)) ([cdca3da](https://github.com/hatayama/unity-cli-loop/commit/cdca3da5f508a96eda4f93c47d0325321eacd709))

## [3.39.1](https://github.com/hatayama/unity-cli-loop/compare/v3.39.0...v3.39.1) (2026-12-14)


### Bug Fixes

* Fix the batch Editor capture crash on Windows, startup with compile errors, and window advice ([#3754](https://github.com/hatayama/unity-cli-loop/issues/3754)) ([4503091](https://github.com/hatayama/unity-cli-loop/commit/450309157656098431a452e035ac9ddf66cb9824))
* Reset the camera render size after a Game window closes in a Windows batch Editor ([#3758](https://github.com/hatayama/unity-cli-loop/issues/3758)) ([661e880](https://github.com/hatayama/unity-cli-loop/commit/661e8806429b8d39adc064ad9422dbdd4ea3eaef))

## [3.39.0](https://github.com/hatayama/unity-cli-loop/compare/v3.38.9...v3.39.0) (2026-12-12)


### Features

* Add --batch to uloop launch and windowless Game view capture ([#3749](https://github.com/hatayama/unity-cli-loop/issues/3749)) ([582d485](https://github.com/hatayama/unity-cli-loop/commit/582d48521114a1944b28c8633a83ff236c255bf2))

## [3.38.9](https://github.com/hatayama/unity-cli-loop/compare/v3.38.8...v3.38.9) (2026-12-11)


### Performance Improvements

* Hot reloads that skip a method naming a compiled type no longer take seconds ([#3746](https://github.com/hatayama/unity-cli-loop/issues/3746)) ([a8ae27b](https://github.com/hatayama/unity-cli-loop/commit/a8ae27b8c77e0551158c37a56c91ffd1cead1a47))

## [3.38.8](https://github.com/hatayama/unity-cli-loop/compare/v3.38.7...v3.38.8) (2026-12-11)


### Performance Improvements

* Hot reload spends about a third less time checking the edited assembly's other sources ([#3745](https://github.com/hatayama/unity-cli-loop/issues/3745)) ([58c7a3e](https://github.com/hatayama/unity-cli-loop/commit/58c7a3e2306185dd9730952ed1ad1d1c14c8c9d7))
* Pause points resolve faster in large assemblies by reading only the methods in the target file ([#3743](https://github.com/hatayama/unity-cli-loop/issues/3743)) ([ed7e7a8](https://github.com/hatayama/unity-cli-loop/commit/ed7e7a83be3cb2e37b8636287b342792e84c8092))

## [3.38.7](https://github.com/hatayama/unity-cli-loop/compare/v3.38.6...v3.38.7) (2026-12-11)


### Bug Fixes

* Package compiles cleanly on Unity 6.7 without an obsolete unsafe-code warning ([#3739](https://github.com/hatayama/unity-cli-loop/issues/3739)) ([dea675c](https://github.com/hatayama/unity-cli-loop/commit/dea675c906290ef29424e8644d1895bee1ddb090))

## [3.38.6](https://github.com/hatayama/unity-cli-loop/compare/v3.38.5...v3.38.6) (2026-12-10)


### Performance Improvements

* Hot reload prepares its shim compile faster by resolving each reference path once ([#3736](https://github.com/hatayama/unity-cli-loop/issues/3736)) ([73044ef](https://github.com/hatayama/unity-cli-loop/commit/73044ef9a6d23574a6360667528ede094711fe55))

## [3.38.5](https://github.com/hatayama/unity-cli-loop/compare/v3.38.4...v3.38.5) (2026-12-08)


### Bug Fixes

* Hot reload is faster and no longer uses gigabytes of memory after many reloads ([#3721](https://github.com/hatayama/unity-cli-loop/issues/3721)) ([5426f21](https://github.com/hatayama/unity-cli-loop/commit/5426f21af84f66b0d30f55b64816bcba691e512f))

## [3.38.4](https://github.com/hatayama/unity-cli-loop/compare/v3.38.3...v3.38.4) (2026-12-08)


### Bug Fixes

* Hot reload is faster in assemblies with many source files ([#3719](https://github.com/hatayama/unity-cli-loop/issues/3719)) ([607a18b](https://github.com/hatayama/unity-cli-loop/commit/607a18ba98c232cbbc3e58a3679ee9cb757f6c1f))

## [3.38.3](https://github.com/hatayama/unity-cli-loop/compare/v3.38.2...v3.38.3) (2026-12-08)


### Bug Fixes

* Hot reload responds faster and no longer freezes the Editor to re-read its own sources ([#3717](https://github.com/hatayama/unity-cli-loop/issues/3717)) ([07f22d8](https://github.com/hatayama/unity-cli-loop/commit/07f22d8b2949407aed9ee4963db76a6569d94345))

## [3.38.2](https://github.com/hatayama/unity-cli-loop/compare/v3.38.1...v3.38.2) (2026-12-07)


### Bug Fixes

* Failed internal checks now show up in the Unity Console ([#3710](https://github.com/hatayama/unity-cli-loop/issues/3710)) ([359a9b1](https://github.com/hatayama/unity-cli-loop/commit/359a9b173b077cc0f0623f7d16401ad57545cd06))

## [3.38.1](https://github.com/hatayama/unity-cli-loop/compare/v3.38.0...v3.38.1) (2026-12-05)


### Miscellaneous Chores

* Release the Unity package with dispatcher 3.20.1 pinned ([#3706](https://github.com/hatayama/unity-cli-loop/issues/3706)) ([046850b](https://github.com/hatayama/unity-cli-loop/commit/046850b0853f904fd7b144c46a92da4bb71de191))

## [3.38.0](https://github.com/hatayama/unity-cli-loop/compare/v3.37.1...v3.38.0) (2026-12-05)


### Features

* Cut the tokens uloop output costs agents ([#3699](https://github.com/hatayama/unity-cli-loop/issues/3699)) ([6f79bb1](https://github.com/hatayama/unity-cli-loop/commit/6f79bb1a876f839740d21aa59284921e81c08627))

## [3.37.1](https://github.com/hatayama/unity-cli-loop/compare/v3.37.0...v3.37.1) (2026-12-04)


### Bug Fixes

* Trim duplicated fields from execute-dynamic-code failure output ([#3690](https://github.com/hatayama/unity-cli-loop/issues/3690)) ([8f06542](https://github.com/hatayama/unity-cli-loop/commit/8f0654205596804ec97db0f2c0751948a5797d75))

## [3.37.0](https://github.com/hatayama/unity-cli-loop/compare/v3.36.13...v3.37.0) (2026-12-04)


### Features

* close dialogs whose buttons uloop cannot read, on macOS and Windows ([#3681](https://github.com/hatayama/unity-cli-loop/issues/3681)) ([1fccb31](https://github.com/hatayama/unity-cli-loop/commit/1fccb31c7f05f4d2d84ace3384569d962dc56462))

## [3.36.13](https://github.com/hatayama/unity-cli-loop/compare/v3.36.12...v3.36.13) (2026-12-03)


### Bug Fixes

* Tool Settings shows Show Details for built-in tools when the package is installed from a local tarball ([#3671](https://github.com/hatayama/unity-cli-loop/issues/3671)) ([c844a12](https://github.com/hatayama/unity-cli-loop/commit/c844a12c6e9a532d2a6ebbd3b8603ff5339be9c4))

## [3.36.12](https://github.com/hatayama/unity-cli-loop/compare/v3.36.11...v3.36.12) (2026-12-02)


### Bug Fixes

* A dialog that holds a running command is now reported within seconds ([#3667](https://github.com/hatayama/unity-cli-loop/issues/3667)) ([81d259b](https://github.com/hatayama/unity-cli-loop/commit/81d259b0fb67888804dceffad34b000d4da0c797))

## [3.36.11](https://github.com/hatayama/unity-cli-loop/compare/v3.36.10...v3.36.11) (2026-12-02)


### Bug Fixes

* Unity no longer opens a Save Scene prompt or rewrites open Scenes when the Editor regains focus ([#3665](https://github.com/hatayama/unity-cli-loop/issues/3665)) ([4cfd1cc](https://github.com/hatayama/unity-cli-loop/commit/4cfd1cc25422ce69318b437626edf3453f10657d))

## [3.36.10](https://github.com/hatayama/unity-cli-loop/compare/v3.36.9...v3.36.10) (2026-11-28)


### Bug Fixes

* Hot reload patches an internal extension call in a partial type's own statements when the extension class is in another file ([#3655](https://github.com/hatayama/unity-cli-loop/issues/3655)) ([bb07f6c](https://github.com/hatayama/unity-cli-loop/commit/bb07f6c1f1463c2b8d1558dff6ce0ec1936e6831))

## [3.36.9](https://github.com/hatayama/unity-cli-loop/compare/v3.36.8...v3.36.9) (2026-11-28)


### Bug Fixes

* Hot reload patches a derived type's call to a private protected base member again ([#3656](https://github.com/hatayama/unity-cli-loop/issues/3656)) ([964a01c](https://github.com/hatayama/unity-cli-loop/commit/964a01cf8928af1ba81af93764cb9535e042c41c))

## [3.36.8](https://github.com/hatayama/unity-cli-loop/compare/v3.36.7...v3.36.8) (2026-11-28)


### Bug Fixes

* Hot reload treats renaming a type parameter of a generic method as an edit instead of an added method ([#3644](https://github.com/hatayama/unity-cli-loop/issues/3644)) ([095614c](https://github.com/hatayama/unity-cli-loop/commit/095614c48dea5ac76e4d0538e47629d6405e9b4a))

## [3.36.7](https://github.com/hatayama/unity-cli-loop/compare/v3.36.6...v3.36.7) (2026-11-28)


### Bug Fixes

* Hot reload no longer reports an internal extension call as patched and then throws when a public extension of the same name exists ([#3643](https://github.com/hatayama/unity-cli-loop/issues/3643)) ([bd7c967](https://github.com/hatayama/unity-cli-loop/commit/bd7c967088d0fe44d69a3805f4c665b2e7c3f6c0))

## [3.36.6](https://github.com/hatayama/unity-cli-loop/compare/v3.36.5...v3.36.6) (2026-11-26)


### Performance Improvements

* uloop launch presses Ignore on the Safe Mode prompt sooner ([#3634](https://github.com/hatayama/unity-cli-loop/issues/3634)) ([e591437](https://github.com/hatayama/unity-cli-loop/commit/e5914379b8381fee8a92eb3eebb5ee99e6ec41a8))

## [3.36.5](https://github.com/hatayama/unity-cli-loop/compare/v3.36.4...v3.36.5) (2026-11-23)


### Bug Fixes

* Hot reload skips a body the patch would bind to a private overload of a type the reload was not given ([#3622](https://github.com/hatayama/unity-cli-loop/issues/3622)) ([8ad6bdf](https://github.com/hatayama/unity-cli-loop/commit/8ad6bdf8f24a703097e846b84b281c08231e96c0))

## [3.36.4](https://github.com/hatayama/unity-cli-loop/compare/v3.36.3...v3.36.4) (2026-11-23)


### Bug Fixes

* Hot reload patches types in a namespace with a keyword-named segment such as [@event](https://github.com/event) ([#3620](https://github.com/hatayama/unity-cli-loop/issues/3620)) ([8354255](https://github.com/hatayama/unity-cli-loop/commit/8354255a88de17602e0df3257f18dd620d034dd5))

## [3.36.3](https://github.com/hatayama/unity-cli-loop/compare/v3.36.2...v3.36.3) (2026-11-23)


### Bug Fixes

* Hot reload no longer skips or reports drift for explicit implementations of an internal interface from a file the reload was not given ([#3629](https://github.com/hatayama/unity-cli-loop/issues/3629)) ([4576bfb](https://github.com/hatayama/unity-cli-loop/commit/4576bfb425eb980d71a2ea1afd8e9f07aa65825c))

## [3.36.2](https://github.com/hatayama/unity-cli-loop/compare/v3.36.1...v3.36.2) (2026-11-23)


### Bug Fixes

* Hot reload applies lambda and async calls to an added extension method with a ref parameter ([#3626](https://github.com/hatayama/unity-cli-loop/issues/3626)) ([37f978d](https://github.com/hatayama/unity-cli-loop/commit/37f978de522ebd3eea2da6ff08b3e0a8aa8e3a5a))

## [3.36.1](https://github.com/hatayama/unity-cli-loop/compare/v3.36.0...v3.36.1) (2026-11-23)


### Bug Fixes

* Hot reload skips a method whose own statements call an added generic extension method instead of failing the whole file ([#3623](https://github.com/hatayama/unity-cli-loop/issues/3623)) ([42f59b0](https://github.com/hatayama/unity-cli-loop/commit/42f59b01a810f8d17bb136a89d793492cd8a03be))

## [3.36.0](https://github.com/hatayama/unity-cli-loop/compare/v3.35.5...v3.36.0) (2026-11-22)


### Features

* Compile reports the domain reload time and recommends a restart once reloads slow down ([#3619](https://github.com/hatayama/unity-cli-loop/issues/3619)) ([5f78f6a](https://github.com/hatayama/unity-cli-loop/commit/5f78f6aaff85c35ca455e47ee590b03d93f02a44))


### Performance Improvements

* Domain reloads write the tools cache off the main thread ([#3616](https://github.com/hatayama/unity-cli-loop/issues/3616)) ([79273f9](https://github.com/hatayama/unity-cli-loop/commit/79273f990dd5730e974d035f9ec4b7d3687170d3))

## [3.35.5](https://github.com/hatayama/unity-cli-loop/compare/v3.35.4...v3.35.5) (2026-11-22)


### Performance Improvements

* Domain reloads no longer install the Script Updating Consent patch ([#3613](https://github.com/hatayama/unity-cli-loop/issues/3613)) ([c3ff48c](https://github.com/hatayama/unity-cli-loop/commit/c3ff48c6b2bddbbc0a7d45c93b1471ccc3abfa94))

## [3.35.4](https://github.com/hatayama/unity-cli-loop/compare/v3.35.3...v3.35.4) (2026-11-22)


### Bug Fixes

* Compile skips the domain reload when no script changed ([#3611](https://github.com/hatayama/unity-cli-loop/issues/3611)) ([ea46977](https://github.com/hatayama/unity-cli-loop/commit/ea4697702e48e9aba87178736392893f073c6e52))

## [3.35.3](https://github.com/hatayama/unity-cli-loop/compare/v3.35.2...v3.35.3) (2026-11-21)


### Bug Fixes

* Hot reload applies calls to an added extension method written on a receiver like the static form ([#3609](https://github.com/hatayama/unity-cli-loop/issues/3609)) ([b756efb](https://github.com/hatayama/unity-cli-loop/commit/b756efb458b94e6d00ec4a53b1730db6cd2ba4f7))

## [3.35.2](https://github.com/hatayama/unity-cli-loop/compare/v3.35.1...v3.35.2) (2026-11-21)


### Bug Fixes

* Hot reload skips a body the patch would bind to a private member instead of the one Unity's compiler uses ([#3605](https://github.com/hatayama/unity-cli-loop/issues/3605)) ([78ef19a](https://github.com/hatayama/unity-cli-loop/commit/78ef19ac867b81e3b00603994235267bd1bc2511))

## [3.35.1](https://github.com/hatayama/unity-cli-loop/compare/v3.35.0...v3.35.1) (2026-11-21)


### Bug Fixes

* Hot reload skips lambda and async calls to an internal extension method of a file the reload was not given ([#3601](https://github.com/hatayama/unity-cli-loop/issues/3601)) ([a54c382](https://github.com/hatayama/unity-cli-loop/commit/a54c38233bb0c2b04f951139841ca9ed8f5c5ddc))

## [3.35.0](https://github.com/hatayama/unity-cli-loop/compare/v3.34.11...v3.35.0) (2026-11-21)


### Features

* Hot reload applies lambda and async calls to extension methods of an internal static class ([#3597](https://github.com/hatayama/unity-cli-loop/issues/3597)) ([6f1ec11](https://github.com/hatayama/unity-cli-loop/commit/6f1ec1133d4ab4451050f469607b83170639e9fc))

## [3.34.11](https://github.com/hatayama/unity-cli-loop/compare/v3.34.10...v3.34.11) (2026-11-20)


### Bug Fixes

* Hot reload names the internal generic extension the compiler calls when two constraints differ only in type arguments ([#3593](https://github.com/hatayama/unity-cli-loop/issues/3593)) ([ab538f2](https://github.com/hatayama/unity-cli-loop/commit/ab538f26de82f73e88712c3e9f6902cd8b6cdcf4))

## [3.34.10](https://github.com/hatayama/unity-cli-loop/compare/v3.34.9...v3.34.10) (2026-11-20)


### Bug Fixes

* Hot reload no longer reports drift or removed members when an edit only respells an explicit interface specifier ([#3590](https://github.com/hatayama/unity-cli-loop/issues/3590)) ([afad650](https://github.com/hatayama/unity-cli-loop/commit/afad650a572019ef541b18dcc27743ebbb5ed520))

## [3.34.9](https://github.com/hatayama/unity-cli-loop/compare/v3.34.8...v3.34.9) (2026-11-20)


### Bug Fixes

* Hot reload binds Memory and ReadOnlySpan uses as the compiler does when it checks delegate types, method groups, added members and retained types, instead of failing the file or patching a body that throws ([#3587](https://github.com/hatayama/unity-cli-loop/issues/3587)) ([9f072bb](https://github.com/hatayama/unity-cli-loop/commit/9f072bb81fb8a936912134f18407d7ea053d08fa))

## [3.34.8](https://github.com/hatayama/unity-cli-loop/compare/v3.34.7...v3.34.8) (2026-11-20)


### Bug Fixes

* Hot reload keeps property pattern member names as written and skips a body whose pattern names a private member or an added field instead of failing the whole file ([#3584](https://github.com/hatayama/unity-cli-loop/issues/3584)) ([6388af9](https://github.com/hatayama/unity-cli-loop/commit/6388af914629d7685be5cdca4aa4d02d8caf7ba6))

## [3.34.7](https://github.com/hatayama/unity-cli-loop/compare/v3.34.6...v3.34.7) (2026-11-20)


### Bug Fixes

* Hot reload skips a lambda or async body whose Index or Range access reaches an internal indexer of a file the reload was not given instead of failing at run time ([#3582](https://github.com/hatayama/unity-cli-loop/issues/3582)) ([67e141d](https://github.com/hatayama/unity-cli-loop/commit/67e141d3d7abed7f18c68b003d26f99694bd9dee))

## [3.34.6](https://github.com/hatayama/unity-cli-loop/compare/v3.34.5...v3.34.6) (2026-11-20)


### Bug Fixes

* Hot reload skips a lambda or async body that uses an internal getter, setter or init accessor of a property in a file the reload was not given instead of failing at run time ([#3579](https://github.com/hatayama/unity-cli-loop/issues/3579)) ([ceed5d5](https://github.com/hatayama/unity-cli-loop/commit/ceed5d5685a6b00999d6b1d12307e6a9ff76bd28))

## [3.34.5](https://github.com/hatayama/unity-cli-loop/compare/v3.34.4...v3.34.5) (2026-11-19)


### Bug Fixes

* Hot reload skips a lambda or async body whose interpolated string handler calls an internal member when the project declares the handler attribute in a file the reload was not given ([#3575](https://github.com/hatayama/unity-cli-loop/issues/3575)) ([b751192](https://github.com/hatayama/unity-cli-loop/commit/b751192fb20a7432c1c446eb914183ae1a66ef35))

## [3.34.4](https://github.com/hatayama/unity-cli-loop/compare/v3.34.3...v3.34.4) (2026-11-19)


### Bug Fixes

* Hot reload no longer reports Patched for a lambda or async body that passes a Span or Memory to an internal member and then fails at run time ([#3568](https://github.com/hatayama/unity-cli-loop/issues/3568)) ([051bb5c](https://github.com/hatayama/unity-cli-loop/commit/051bb5c2d6d45e7b565406cb6ab9a2e1eafa3f5a))

## [3.34.3](https://github.com/hatayama/unity-cli-loop/compare/v3.34.2...v3.34.3) (2026-11-19)


### Bug Fixes

* Hot reload skips a lambda or async body that reaches an internal member of an unpassed file through an interpolated string handler, index or range, await using or await foreach awaiter, or generic extension method ([#3566](https://github.com/hatayama/unity-cli-loop/issues/3566)) ([4d3fd0b](https://github.com/hatayama/unity-cli-loop/commit/4d3fd0b966d483504f51ecae11ba8893041d21dd))

## [3.34.2](https://github.com/hatayama/unity-cli-loop/compare/v3.34.1...v3.34.2) (2026-11-19)


### Bug Fixes

* Hot reload skips an edited member that needs unsafe code instead of failing the whole file ([#3564](https://github.com/hatayama/unity-cli-loop/issues/3564)) ([04508b9](https://github.com/hatayama/unity-cli-loop/commit/04508b96a2c0bc4ae6e0980f8ecd6d73d7f395fb))

## [3.34.1](https://github.com/hatayama/unity-cli-loop/compare/v3.34.0...v3.34.1) (2026-11-19)


### Bug Fixes

* Hot reload skips a lambda or async body whose interpolated string handler, index or range, or await using and await foreach awaiter calls an internal member instead of failing at run time ([#3565](https://github.com/hatayama/unity-cli-loop/issues/3565)) ([43043e5](https://github.com/hatayama/unity-cli-loop/commit/43043e5389fe5a50258551f45d5166da806adde6))

## [3.34.0](https://github.com/hatayama/unity-cli-loop/compare/v3.33.0...v3.34.0) (2026-11-17)


### Features

* uloop launch works on projects whose Unity package is older than the CLI's IPC protocol ([#3558](https://github.com/hatayama/unity-cli-loop/issues/3558)) ([41750fd](https://github.com/hatayama/unity-cli-loop/commit/41750fd9ea1ec0a3e51461c66d2e489992c8b3ec))

## [3.33.0](https://github.com/hatayama/unity-cli-loop/compare/v3.32.0...v3.33.0) (2026-11-16)


### Features

* uloop launch presses Ignore on Unity's "Enter Safe Mode?" prompt ([#3551](https://github.com/hatayama/unity-cli-loop/issues/3551)) ([be86be7](https://github.com/hatayama/unity-cli-loop/commit/be86be7fdf79cff73204ec4484e10844dfc530eb))

## [3.32.0](https://github.com/hatayama/unity-cli-loop/compare/v3.31.0...v3.32.0) (2026-11-16)


### Features

* Hot reload now applies a lambda or async body that calls an internal extension method of a public class ([#3539](https://github.com/hatayama/unity-cli-loop/issues/3539)) ([6e8cb10](https://github.com/hatayama/unity-cli-loop/commit/6e8cb1063ce3ded8588221da219bf207a974d7a3))

## [3.31.0](https://github.com/hatayama/unity-cli-loop/compare/v3.30.1...v3.31.0) (2026-11-16)


### Features

* Hot reload now applies edits to init accessor bodies ([#3536](https://github.com/hatayama/unity-cli-loop/issues/3536)) ([b3e3ab8](https://github.com/hatayama/unity-cli-loop/commit/b3e3ab848c619994f8930af9d71ae49961698b89))

## [3.30.1](https://github.com/hatayama/unity-cli-loop/compare/v3.30.0...v3.30.1) (2026-11-16)


### Bug Fixes

* Hot reload skips a lambda or async body whose await, foreach, deconstruction, collection initializer, or query calls an internal method instead of failing at run time ([#3532](https://github.com/hatayama/unity-cli-loop/issues/3532)) ([1e9c70a](https://github.com/hatayama/unity-cli-loop/commit/1e9c70a26ab83f0d24daea85a8db350a82652e4f))

## [3.30.0](https://github.com/hatayama/unity-cli-loop/compare/v3.29.0...v3.30.0) (2026-11-16)


### Features

* Hot reload now applies edits to explicit interface property accessors ([#3535](https://github.com/hatayama/unity-cli-loop/issues/3535)) ([9d9349c](https://github.com/hatayama/unity-cli-loop/commit/9d9349c1114567a53feab6cea303ce4e3ef05ba2))

## [3.29.0](https://github.com/hatayama/unity-cli-loop/compare/v3.28.2...v3.29.0) (2026-11-16)


### Features

* Hot reload now applies edits to indexer accessor bodies ([#3528](https://github.com/hatayama/unity-cli-loop/issues/3528)) ([8bf68fe](https://github.com/hatayama/unity-cli-loop/commit/8bf68fe37ac853fe709550dd6ea3b0e51325bb73))

## [3.28.2](https://github.com/hatayama/unity-cli-loop/compare/v3.28.1...v3.28.2) (2026-11-16)


### Bug Fixes

* Hot reload no longer treats a partial type's method as added when the type's other parts were not scanned ([#3530](https://github.com/hatayama/unity-cli-loop/issues/3530)) ([3d13da8](https://github.com/hatayama/unity-cli-loop/commit/3d13da81ff529f395b95b91ee6b08e6b0a1aa19c))

## [3.28.1](https://github.com/hatayama/unity-cli-loop/compare/v3.28.0...v3.28.1) (2026-11-16)


### Bug Fixes

* Hot reload no longer applies a lambda that calls an extension method of an internal class declared in the edited file and then fails at run time ([#3525](https://github.com/hatayama/unity-cli-loop/issues/3525)) ([006e867](https://github.com/hatayama/unity-cli-loop/commit/006e867741bce5224c7aa367f23d4b0021543161))

## [3.28.0](https://github.com/hatayama/unity-cli-loop/compare/v3.27.2...v3.28.0) (2026-11-16)


### Features

* Hot reload now applies edits to explicit interface method implementations ([#3526](https://github.com/hatayama/unity-cli-loop/issues/3526)) ([c6cb90f](https://github.com/hatayama/unity-cli-loop/commit/c6cb90f09e3950782a52b4ea7e3da69ad8d257b5))

## [3.27.2](https://github.com/hatayama/unity-cli-loop/compare/v3.27.1...v3.27.2) (2026-11-16)


### Bug Fixes

* Hot reload skips a lambda that reaches an internal member of a struct instead of failing the whole file ([#3521](https://github.com/hatayama/unity-cli-loop/issues/3521)) ([158b4e4](https://github.com/hatayama/unity-cli-loop/commit/158b4e44fc1598e03b4ea1e25a2ca05b60108aa7))

## [3.27.1](https://github.com/hatayama/unity-cli-loop/compare/v3.27.0...v3.27.1) (2026-11-15)


### Bug Fixes

* Hot reload no longer suggests a lambda wrapper for an internal extension method group, which is skipped as well ([#3522](https://github.com/hatayama/unity-cli-loop/issues/3522)) ([8fd9198](https://github.com/hatayama/unity-cli-loop/commit/8fd91985ce644de6a78db18559f8e865773b4287))

## [3.27.0](https://github.com/hatayama/unity-cli-loop/compare/v3.26.1...v3.27.0) (2026-11-15)


### Features

* Hot reload now applies methods that call a base method ([#3510](https://github.com/hatayama/unity-cli-loop/issues/3510)) ([8c105db](https://github.com/hatayama/unity-cli-loop/commit/8c105dbfb9a81547610bb3ac88d53cadcac25efa))

## [3.26.1](https://github.com/hatayama/unity-cli-loop/compare/v3.26.0...v3.26.1) (2026-11-15)


### Bug Fixes

* Hot reload applies a method that uses a nested type as a generic type argument ([#3518](https://github.com/hatayama/unity-cli-loop/issues/3518)) ([fd785c2](https://github.com/hatayama/unity-cli-loop/commit/fd785c2fbd553a5f9424bbe37a840413263dbf45))

## [3.26.0](https://github.com/hatayama/unity-cli-loop/compare/v3.25.0...v3.26.0) (2026-11-15)


### Features

* Hot reload now applies edits to property setter bodies ([#3511](https://github.com/hatayama/unity-cli-loop/issues/3511)) ([115896c](https://github.com/hatayama/unity-cli-loop/commit/115896cd00d982c2e8b61fbce8a4e3bee6c243d4))

## [3.25.0](https://github.com/hatayama/unity-cli-loop/compare/v3.24.3...v3.25.0) (2026-11-15)


### Features

* Hot reload now applies a lambda whose whole body assigns a private property ([#3514](https://github.com/hatayama/unity-cli-loop/issues/3514)) ([81c4c9a](https://github.com/hatayama/unity-cli-loop/commit/81c4c9a796da2f6db4ee649f1769568e8c81a300))

## [3.24.3](https://github.com/hatayama/unity-cli-loop/compare/v3.24.2...v3.24.3) (2026-11-15)


### Bug Fixes

* Hot reload no longer applies a lambda that calls an internal extension method and then fails at run time ([#3512](https://github.com/hatayama/unity-cli-loop/issues/3512)) ([82f04a7](https://github.com/hatayama/unity-cli-loop/commit/82f04a7e0be74b558feecea50cfce370ce093892))

## [3.24.2](https://github.com/hatayama/unity-cli-loop/compare/v3.24.1...v3.24.2) (2026-11-15)


### Bug Fixes

* A pause point on a hot-reloaded method no longer arms the patched method declared just above it ([#3508](https://github.com/hatayama/unity-cli-loop/issues/3508)) ([31b7b1e](https://github.com/hatayama/unity-cli-loop/commit/31b7b1e1bcf9cd9f808ecfeedcb6d89cdaad1b74))
* Hot reload reports an edited finalizer as Skipped instead of saying nothing ([#3506](https://github.com/hatayama/unity-cli-loop/issues/3506)) ([908feac](https://github.com/hatayama/unity-cli-loop/commit/908feac36ae0ddceaea5dc2a8d7f9d91c71f24c4))

## [3.24.1](https://github.com/hatayama/unity-cli-loop/compare/v3.24.0...v3.24.1) (2026-11-15)


### Bug Fixes

* a command sent just after a dialog opens now reports it in seconds instead of after 30 ([#3502](https://github.com/hatayama/unity-cli-loop/issues/3502)) ([eff8585](https://github.com/hatayama/unity-cli-loop/commit/eff8585e7c18a6aba5ff1c0b7a28b5a3ca78fd01))
* A pause-point wait behind a dialog now says its --trigger was not sent or not run, and to keep it ([#3505](https://github.com/hatayama/unity-cli-loop/issues/3505)) ([5670873](https://github.com/hatayama/unity-cli-loop/commit/567087364d40b61bb0528f646527f7241a6000e0))
* on macOS, a command sent just after a dialog opens now reports it in 3 to 4 seconds instead of 5 to 6 ([#3504](https://github.com/hatayama/unity-cli-loop/issues/3504)) ([a543208](https://github.com/hatayama/unity-cli-loop/commit/a5432080fc4c3cb6421a9c3bec9ebf7f923ba213))
* on Windows, a message box from another thread no longer blocks commands, and a dialog hidden by minimizing Unity is still found ([#3498](https://github.com/hatayama/unity-cli-loop/issues/3498)) ([aafca78](https://github.com/hatayama/unity-cli-loop/commit/aafca78269e3e1460fc9880e263ea95172b0f69e))
* uloop launch marks the Editors it starts with -launchedByUloop instead of passing -ignorecompilererrors ([#3503](https://github.com/hatayama/unity-cli-loop/issues/3503)) ([691d33f](https://github.com/hatayama/unity-cli-loop/commit/691d33f18bee6220e232fb33b2db20257148156c))

## [3.24.0](https://github.com/hatayama/unity-cli-loop/compare/v3.23.1...v3.24.0) (2026-11-13)


### Features

* uloop status reports the dialog that blocks Unity, and uloop press-dialog-button presses one of its buttons ([#3470](https://github.com/hatayama/unity-cli-loop/issues/3470)) ([1a6e99a](https://github.com/hatayama/unity-cli-loop/commit/1a6e99a4b0158571f92298c09baaab55a837095b))

## [3.23.1](https://github.com/hatayama/unity-cli-loop/compare/v3.23.0...v3.23.1) (2026-11-08)


### Bug Fixes

* uloop compile recovers when Unity accepts a compile but never starts it in the background ([#3453](https://github.com/hatayama/unity-cli-loop/issues/3453)) ([cafc564](https://github.com/hatayama/unity-cli-loop/commit/cafc5640c5604efc7963b0b2e303d72469ff3eba))

## [3.23.0](https://github.com/hatayama/unity-cli-loop/compare/v3.22.0...v3.23.0) (2026-11-07)


### Features

* uloop launch can give each Editor its own log file ([#3438](https://github.com/hatayama/unity-cli-loop/issues/3438)) ([5273f3f](https://github.com/hatayama/unity-cli-loop/commit/5273f3f2a6d6b8d9a1e98325cea81c6c37b8bbfc))


### Bug Fixes

* A project path containing "-batchmode" no longer makes uloop lose the running Editor and open a second one ([#3442](https://github.com/hatayama/unity-cli-loop/issues/3442)) ([27177f2](https://github.com/hatayama/unity-cli-loop/commit/27177f2301c62eee9ede3c950625005999bc8e6e))
* Repeated test runs no longer grow Unity's managed heap through finished runs ([#3439](https://github.com/hatayama/unity-cli-loop/issues/3439)) ([f07f2b9](https://github.com/hatayama/unity-cli-loop/commit/f07f2b9d7c23d4991731700e505497d475c505e7))

## [3.22.0](https://github.com/hatayama/unity-cli-loop/compare/v3.21.5...v3.22.0) (2026-11-06)


### Features

* Hot reload now applies lambdas in internal classes that call new methods, and added fields initialized with new ([#3437](https://github.com/hatayama/unity-cli-loop/issues/3437)) ([a241b66](https://github.com/hatayama/unity-cli-loop/commit/a241b664ecd0a74856a74e140bb8b0e87bd5be95))

## [3.21.5](https://github.com/hatayama/unity-cli-loop/compare/v3.21.4...v3.21.5) (2026-11-06)


### Bug Fixes

* Hot reload answers now end with whether the edit went live, so reading only the last lines no longer looks like success ([#3435](https://github.com/hatayama/unity-cli-loop/issues/3435)) ([fdeb533](https://github.com/hatayama/unity-cli-loop/commit/fdeb533392e524fcc4baba5be8ef10348f64ba55))

## [3.21.4](https://github.com/hatayama/unity-cli-loop/compare/v3.21.3...v3.21.4) (2026-11-06)


### Bug Fixes

* Repeated test runs no longer grow Unity's memory through log stack traces ([#3429](https://github.com/hatayama/unity-cli-loop/issues/3429)) ([527ade6](https://github.com/hatayama/unity-cli-loop/commit/527ade679a4cba766a7845a1c7eba2a51a65c4ca))

## [3.21.3](https://github.com/hatayama/unity-cli-loop/compare/v3.21.2...v3.21.3) (2026-10-29)


### Bug Fixes

* Unity package now ships project runner 3.12.3, which reports MAIN_THREAD_BLOCKED and the stall notice ([#3418](https://github.com/hatayama/unity-cli-loop/issues/3418)) ([cc95f3b](https://github.com/hatayama/unity-cli-loop/commit/cc95f3b86e9dc2f90b1b983966c4da9b123991da))

## [3.21.2](https://github.com/hatayama/unity-cli-loop/compare/v3.21.1...v3.21.2) (2026-10-29)


### Bug Fixes

* Commands sent while a dialog blocks the Unity Editor now fail fast with MAIN_THREAD_BLOCKED instead of waiting silently ([#3417](https://github.com/hatayama/unity-cli-loop/issues/3417)) ([1dfaeae](https://github.com/hatayama/unity-cli-loop/commit/1dfaeae5ca35a765ff3ffa4e586173d2326eb794))
* set-game-view-size no longer reports success under the Device Simulator, and --reset removes the size entry it leaves behind ([#3412](https://github.com/hatayama/unity-cli-loop/issues/3412)) ([4ecde68](https://github.com/hatayama/unity-cli-loop/commit/4ecde684f5c2b17f50f8e45b5476c48c4112e085))

## [3.21.1](https://github.com/hatayama/unity-cli-loop/compare/v3.21.0...v3.21.1) (2026-10-27)


### Bug Fixes

* The uloop-status skill now covers cancelling a stuck command, replacing the separate uloop-cancel skill ([#3404](https://github.com/hatayama/unity-cli-loop/issues/3404)) ([7cb3517](https://github.com/hatayama/unity-cli-loop/commit/7cb3517ed7726d01bf017d521566153205ca6ec5))

## [3.21.0](https://github.com/hatayama/unity-cli-loop/compare/v3.20.0...v3.21.0) (2026-10-27)


### Features

* uloop launch --restart and --quit let Unity quit itself so it keeps the window layout ([#3403](https://github.com/hatayama/unity-cli-loop/issues/3403)) ([57108db](https://github.com/hatayama/unity-cli-loop/commit/57108dbaee73cc00703132451a65e792795bec62))


### Bug Fixes

* uloop no longer advertises verify-project in help, command lists, or installed skills ([#3406](https://github.com/hatayama/unity-cli-loop/issues/3406)) ([76ce3f2](https://github.com/hatayama/unity-cli-loop/commit/76ce3f2e30b1064a708be8d1709f4b452de3c31c))

## [3.20.0](https://github.com/hatayama/unity-cli-loop/compare/v3.19.0...v3.20.0) (2026-10-27)


### Features

* Choose whether skills install at the Unity project root or the Git repository root ([#3395](https://github.com/hatayama/unity-cli-loop/issues/3395)) ([a16951e](https://github.com/hatayama/unity-cli-loop/commit/a16951ebb371e5231d5d22d15d06320efec3ad7b))


### Bug Fixes

* prefab screenshots of UI parts leave out what masks and the root Canvas hide ([#3399](https://github.com/hatayama/unity-cli-loop/issues/3399)) ([ce039c6](https://github.com/hatayama/unity-cli-loop/commit/ce039c6c145df83fb05d1d025bf0b985fd492b80))

## [3.19.0](https://github.com/hatayama/unity-cli-loop/compare/v3.18.0...v3.19.0) (2026-10-23)


### Features

* screenshot can render a prefab asset by path without opening it ([#3383](https://github.com/hatayama/unity-cli-loop/issues/3383)) ([5556f24](https://github.com/hatayama/unity-cli-loop/commit/5556f24031ba4f63028dbfa4ce233b503ff1d2a2))

## [3.18.0](https://github.com/hatayama/unity-cli-loop/compare/v3.17.0...v3.18.0) (2026-10-21)


### Features

* compile-check answers a method-body edit in a large assembly in seconds instead of a full recompile ([#3318](https://github.com/hatayama/unity-cli-loop/issues/3318)) ([e917059](https://github.com/hatayama/unity-cli-loop/commit/e917059fde46431a24a9f4c7d84ca3e686160307))
* compile-check closes its miss-side gaps and is shown as an ordinary command ([#3364](https://github.com/hatayama/unity-cli-loop/issues/3364)) ([dfc73da](https://github.com/hatayama/unity-cli-loop/commit/dfc73dae8c898318baa34b32a370ffca7c7344cc))
* game-view-mode shows or switches the Game view tab to the Device Simulator and matches its orientation ([#3369](https://github.com/hatayama/unity-cli-loop/issues/3369)) ([24b46f1](https://github.com/hatayama/unity-cli-loop/commit/24b46f1ac4eb6be7b7776608d438461a1a7fa5bd))
* pick the simulated device by name with game-view-mode --device ([#3370](https://github.com/hatayama/unity-cli-loop/issues/3370)) ([28f020b](https://github.com/hatayama/unity-cli-loop/commit/28f020b4598b6ab2ae9599cec9eca53f9424fcad))
* record-video returns frame sheets and change numbers an agent can read, around one action in one command ([#3377](https://github.com/hatayama/unity-cli-loop/issues/3377)) ([a8c665b](https://github.com/hatayama/unity-cli-loop/commit/a8c665b47006922a14e743b0846b26b2ae1c3138))


### Bug Fixes

* skill descriptions lead agents to pause-point and record-video when verifying a fix at runtime ([#3371](https://github.com/hatayama/unity-cli-loop/issues/3371)) ([0e6d483](https://github.com/hatayama/unity-cli-loop/commit/0e6d4832558568ca703bf8e5b092df71e33f84ca))


### Reverts

* hide compile-check again until its place beside compile is settled ([#3368](https://github.com/hatayama/unity-cli-loop/issues/3368)) ([87e69cd](https://github.com/hatayama/unity-cli-loop/commit/87e69cd0508d9ac14cb13c2544376b60fa037b64))

## [3.17.0](https://github.com/hatayama/unity-cli-loop/compare/v3.16.0...v3.17.0) (2026-10-14)


### Features

* Screenshot annotation lists UI Toolkit controls, and simulate-mouse-ui clicks and drags them ([#3310](https://github.com/hatayama/unity-cli-loop/issues/3310)) ([044c333](https://github.com/hatayama/unity-cli-loop/commit/044c333745080252f1f13ccd2b4f9efa845633b1))

## [3.16.0](https://github.com/hatayama/unity-cli-loop/compare/v3.15.4...v3.16.0) (2026-10-13)


### Features

* uloop cancel stops the tool the Editor is running, and the waiting CLI gets TOOL_CANCELLED ([#3303](https://github.com/hatayama/unity-cli-loop/issues/3303)) ([cd65bb5](https://github.com/hatayama/unity-cli-loop/commit/cd65bb5b78aed5d57bc4687ce573cd007266ee59))

## [3.15.4](https://github.com/hatayama/unity-cli-loop/compare/v3.15.3...v3.15.4) (2026-10-13)


### Bug Fixes

* Hot reload no longer compiles just because a file without a baseline declares interface, abstract, or extern methods ([#3299](https://github.com/hatayama/unity-cli-loop/issues/3299)) ([e8058b6](https://github.com/hatayama/unity-cli-loop/commit/e8058b6f6bd483cbc5df57cef87541d0f281262e))


### Performance Improvements

* The caller-note backfill also reads the next caller level's dlls, so the run after a cold run reads none ([#3298](https://github.com/hatayama/unity-cli-loop/issues/3298)) ([ab7d1af](https://github.com/hatayama/unity-cli-loop/commit/ab7d1afdc6eaa40078bb2df63964798b9f7d697e))

## [3.15.3](https://github.com/hatayama/unity-cli-loop/compare/v3.15.2...v3.15.3) (2026-10-12)


### Bug Fixes

* A compile re-run after a timeout warns that the result it returns predates later script edits ([#3295](https://github.com/hatayama/unity-cli-loop/issues/3295)) ([2ce77ac](https://github.com/hatayama/unity-cli-loop/commit/2ce77ac1caaaa68a3bbcfb81f1dc37fea62732dc))

## [3.15.2](https://github.com/hatayama/unity-cli-loop/compare/v3.15.1...v3.15.2) (2026-10-12)


### Performance Improvements

* Hot reload no longer holds the Editor's main thread after a compile to capture sources or to list assemblies ([#3293](https://github.com/hatayama/unity-cli-loop/issues/3293)) ([f3ed577](https://github.com/hatayama/unity-cli-loop/commit/f3ed577e99ffe2220831c3121d49d9890f31e763))

## [3.15.1](https://github.com/hatayama/unity-cli-loop/compare/v3.15.0...v3.15.1) (2026-10-11)


### Performance Improvements

* Hot reload's source snapshot capture after a compile rewrites only the changed sources, and is skipped when hot reload and pause point are both disabled ([#3278](https://github.com/hatayama/unity-cli-loop/issues/3278)) ([64c54e0](https://github.com/hatayama/unity-cli-loop/commit/64c54e0af4dd2f1cd221ebefc0bde29ea5ee023f))

## [3.15.0](https://github.com/hatayama/unity-cli-loop/compare/v3.14.0...v3.15.0) (2026-10-11)


### Features

* Hot reload keeps one run's assemblies cached between runs, uloop compile returns at once without raising the Editor, and pause point timeouts report their own timeout ([#3236](https://github.com/hatayama/unity-cli-loop/issues/3236)) ([68cdec1](https://github.com/hatayama/unity-cli-loop/commit/68cdec1bd3175f354f66c2928f27d68f38c8a3c1))


### Performance Improvements

* Hot reload reads the assemblies its caller-note budget refused in the background, so the next run finds them cached ([#3269](https://github.com/hatayama/unity-cli-loop/issues/3269)) ([7b8daca](https://github.com/hatayama/unity-cli-loop/commit/7b8dacafb4b7d13143f70c98471b0e6e78f018ad))
* Hot reload's lifecycle note reads at most one assembly the call-site cache does not hold yet, so a cold run no longer walks the callers' callers ([#3268](https://github.com/hatayama/unity-cli-loop/issues/3268)) ([a6cb372](https://github.com/hatayama/unity-cli-loop/commit/a6cb372af219990777c02bd43faffded5a7e3d01))
* The first hot reload after a domain reload finds the transform worker started and its Roslyn paths compiled, and the source snapshotter is split behind one capture facade ([#3266](https://github.com/hatayama/unity-cli-loop/issues/3266)) ([32297ac](https://github.com/hatayama/unity-cli-loop/commit/32297ac380457aa629700e97b0caeca3fc2cc8f7))

## [3.14.0](https://github.com/hatayama/unity-cli-loop/compare/v3.13.0...v3.14.0) (2026-10-07)


### Features

* Hot reload waits for a busy Editor instead of compiling, stays fast as live patches grow, and pause points work in package scripts ([#3224](https://github.com/hatayama/unity-cli-loop/issues/3224)) ([35084a8](https://github.com/hatayama/unity-cli-loop/commit/35084a8d244c357fe85fc95d3bef739e7302109f))

## [3.13.0](https://github.com/hatayama/unity-cli-loop/compare/v3.12.0...v3.13.0) (2026-10-07)


### Features

* Hot reload now applies edits on partial types and in global-using assemblies, and the response says whether an edit is live ([#3198](https://github.com/hatayama/unity-cli-loop/issues/3198)) ([fed634a](https://github.com/hatayama/unity-cli-loop/commit/fed634ac769f999ee53f6453491e9dd7e95214c5))


### Bug Fixes

* Commands no longer run several times slower while the Unity Editor stays in the background on macOS ([#3200](https://github.com/hatayama/unity-cli-loop/issues/3200)) ([b96ca01](https://github.com/hatayama/unity-cli-loop/commit/b96ca0163987c0f222f0c7d7e8901b8adccad12b))

## [3.12.0](https://github.com/hatayama/unity-cli-loop/compare/v3.11.5...v3.12.0) (2026-10-06)


### Features

* Rerun only the tests that failed in the last run with run-tests --rerun-failed ([#3161](https://github.com/hatayama/unity-cli-loop/issues/3161)) ([5671841](https://github.com/hatayama/unity-cli-loop/commit/56718411a3a3d8a8f217b2a7b274745f9c0a6d3f))
* uloop status reports whether Unity can take a command now, without side effects ([#3163](https://github.com/hatayama/unity-cli-loop/issues/3163)) ([dbfd8b5](https://github.com/hatayama/unity-cli-loop/commit/dbfd8b538d7d0ac23b703b5793fb3fd3184ea2d9))
* uloop verify-project finds .meta, GUID, conflict-marker, and manifest problems without starting Unity ([#3162](https://github.com/hatayama/unity-cli-loop/issues/3162)) ([bc15f81](https://github.com/hatayama/unity-cli-loop/commit/bc15f81f07a360a0248d84bc34d1445b76263ea4))


### Bug Fixes

* Remove a stray folder .meta that made Unity warn about a missing ReplayInput folder ([#3169](https://github.com/hatayama/unity-cli-loop/issues/3169)) ([f2c0e9c](https://github.com/hatayama/unity-cli-loop/commit/f2c0e9cd098e8dd885617ae57813b2e0e9b0c39f))
* Server recovery and the setup wizard no longer wait for the Unity window to be focused ([#3171](https://github.com/hatayama/unity-cli-loop/issues/3171)) ([71ea97d](https://github.com/hatayama/unity-cli-loop/commit/71ea97d8d81ad6c8d174831fc275e4142e319636))

## [3.11.5](https://github.com/hatayama/unity-cli-loop/compare/v3.11.4...v3.11.5) (2026-10-05)


### Bug Fixes

* Pause points inside local functions now show this and every variable they use from the enclosing scopes ([#3157](https://github.com/hatayama/unity-cli-loop/issues/3157)) ([4cbce9d](https://github.com/hatayama/unity-cli-loop/commit/4cbce9dcde0f318d628779922fc69797c23ebdc4))

## [3.11.4](https://github.com/hatayama/unity-cli-loop/compare/v3.11.3...v3.11.4) (2026-10-04)


### Bug Fixes

* Tool migration now removes the timing argument from inherited calls and keeps it on calls to other objects ([#3147](https://github.com/hatayama/unity-cli-loop/issues/3147)) ([ae432a9](https://github.com/hatayama/unity-cli-loop/commit/ae432a93b7578d3d74b1f3a1d057ed162263e9a1))

## [3.11.3](https://github.com/hatayama/unity-cli-loop/compare/v3.11.2...v3.11.3) (2026-10-03)


### Bug Fixes

* Fourteen fixes for execute-dynamic-code, tool migration, pause point values, screenshot annotations, PATH setup, IPC, and hot reload cleanup ([#3125](https://github.com/hatayama/unity-cli-loop/issues/3125)) ([f38c1b7](https://github.com/hatayama/unity-cli-loop/commit/f38c1b7e46fa3809ca3a01619562e83344d57475))

## [3.11.2](https://github.com/hatayama/unity-cli-loop/compare/v3.11.1...v3.11.2) (2026-10-02)


### Bug Fixes

* Hot reload skips a brought-back file's property getter instead of failing the run ([#3068](https://github.com/hatayama/unity-cli-loop/issues/3068)) ([c70fca8](https://github.com/hatayama/unity-cli-loop/commit/c70fca854ae23e192a9304b5458a0afdc903699b))
* Pause points in a hot-reloaded method's local functions now show the instance as this ([#3071](https://github.com/hatayama/unity-cli-loop/issues/3071)) ([1b40496](https://github.com/hatayama/unity-cli-loop/commit/1b40496c12e8afcc8553836a5706f3218a68866e))

## [3.11.1](https://github.com/hatayama/unity-cli-loop/compare/v3.11.0...v3.11.1) (2026-10-02)


### Bug Fixes

* Adding a lambda next to an existing private event handler no longer stops hot reload ([#3062](https://github.com/hatayama/unity-cli-loop/issues/3062)) ([7e65f96](https://github.com/hatayama/unity-cli-loop/commit/7e65f966d714755eb21cfacf471c02d606735f2d))
* Pause points in async methods and lambdas show the real instance as this ([#3065](https://github.com/hatayama/unity-cli-loop/issues/3065)) ([ea47137](https://github.com/hatayama/unity-cli-loop/commit/ea471372f92038ab673570d539e8d8f15ee73e10))

## [3.11.0](https://github.com/hatayama/unity-cli-loop/compare/v3.10.2...v3.11.0) (2026-10-02)


### Features

* Hot reload applies field-like events added to a compiled class ([#3060](https://github.com/hatayama/unity-cli-loop/issues/3060)) ([21d862e](https://github.com/hatayama/unity-cli-loop/commit/21d862e8b7ad8366300b58b0ec7ce706e28c8c8a))

## [3.10.2](https://github.com/hatayama/unity-cli-loop/compare/v3.10.1...v3.10.2) (2026-09-30)


### Bug Fixes

* Agents pick hot-reload and other long-described tools more easily with shorter skill descriptions ([#3055](https://github.com/hatayama/unity-cli-loop/issues/3055)) ([b8cade7](https://github.com/hatayama/unity-cli-loop/commit/b8cade79987a9aaf78735f30072433076f01a40a))

## [3.10.1](https://github.com/hatayama/unity-cli-loop/compare/v3.10.0...v3.10.1) (2026-09-30)


### Bug Fixes

* CLI Play no longer rewrites unsaved Scene files; --unsaved-changes chooses keep, save, or fail ([#3048](https://github.com/hatayama/unity-cli-loop/issues/3048)) ([e85f53d](https://github.com/hatayama/unity-cli-loop/commit/e85f53d30809f3cbe55a9e918a568bc9fd322bcd))
* Stopping Play Mode no longer shows Unity's modified-externally Scene dialog after a git change ([#3052](https://github.com/hatayama/unity-cli-loop/issues/3052)) ([c2da26f](https://github.com/hatayama/unity-cli-loop/commit/c2da26fa45fa0a172351aabc0fa2693ed0ff0e7d))

## [3.10.0](https://github.com/hatayama/unity-cli-loop/compare/v3.9.1...v3.10.0) (2026-09-30)


### Features

* Hot reload status now reports how often each added member has been called ([#3036](https://github.com/hatayama/unity-cli-loop/issues/3036)) ([5f4bbf5](https://github.com/hatayama/unity-cli-loop/commit/5f4bbf5db3e5b4a0f1f98d947f634f215f8ca869))
* New types can call members that hot reload added without a compile ([#3038](https://github.com/hatayama/unity-cli-loop/issues/3038)) ([0786880](https://github.com/hatayama/unity-cli-loop/commit/07868802261a6a553e5ddf98b53979ec804bb9a6))


### Bug Fixes

* Hot reload no longer leaves the files it builds for new types piling up in Library ([#3028](https://github.com/hatayama/unity-cli-loop/issues/3028)) ([c2ebf15](https://github.com/hatayama/unity-cli-loop/commit/c2ebf1541b05335e04cc8509cbc80d5e8c7d38b8))
* Hot reload no longer warns about callers in other assemblies that it already patched ([#3033](https://github.com/hatayama/unity-cli-loop/issues/3033)) ([adc73c8](https://github.com/hatayama/unity-cli-loop/commit/adc73c866138bb71c4498f8cb3d69ef2cbbb07c9))
* Hot reload now warns when earlier reloaded code still calls an added member that is gone ([#3037](https://github.com/hatayama/unity-cli-loop/issues/3037)) ([85e9352](https://github.com/hatayama/unity-cli-loop/commit/85e9352e13daee42137a59ae0d92e9fad82349d0))
* Hot reload warnings and pause points now recognize methods with generic or multidimensional-array parameters ([#3031](https://github.com/hatayama/unity-cli-loop/issues/3031)) ([12377bd](https://github.com/hatayama/unity-cli-loop/commit/12377bda59461b4a7f65af43379325f904afb449))
* Hot reload without --files no longer skips added methods because another file only adds enum members ([#3034](https://github.com/hatayama/unity-cli-loop/issues/3034)) ([63bbefa](https://github.com/hatayama/unity-cli-loop/commit/63bbefa2e361cf65e26b6444883b6aa4e91d50ad))
* run-tests now fails a run when a fixture's one-time setup or teardown throws ([#3027](https://github.com/hatayama/unity-cli-loop/issues/3027)) ([2ca48a6](https://github.com/hatayama/unity-cli-loop/commit/2ca48a6d1ab6f00e2bcc8875a0a2c8d8736c4cbf))

## [3.9.1](https://github.com/hatayama/unity-cli-loop/compare/v3.9.0...v3.9.1) (2026-09-28)


### Bug Fixes

* run-tests no longer reports runs with inconclusive tests as passed ([#3020](https://github.com/hatayama/unity-cli-loop/issues/3020)) ([ce5b4d4](https://github.com/hatayama/unity-cli-loop/commit/ce5b4d4afd9528b24b00df1c77e52dc52587c4d9))

## [3.9.0](https://github.com/hatayama/unity-cli-loop/compare/v3.8.0...v3.9.0) (2026-09-28)


### Features

* Hot reload can introduce new types declared internal or without an access modifier, and they can use internal members of their assembly ([#3017](https://github.com/hatayama/unity-cli-loop/issues/3017)) ([5333ae0](https://github.com/hatayama/unity-cli-loop/commit/5333ae0de340e58b2ae14881996782820f47396f))

## [3.8.0](https://github.com/hatayama/unity-cli-loop/compare/v3.7.1...v3.8.0) (2026-09-26)


### Features

* Hot reload can wire values into added fields without a compile, and pause points use the edited file's lines after a hot reload ([#3008](https://github.com/hatayama/unity-cli-loop/issues/3008)) ([05bec46](https://github.com/hatayama/unity-cli-loop/commit/05bec468c523a8f94d25adb03bdd593bda43c99b))

## [3.7.1](https://github.com/hatayama/unity-cli-loop/compare/v3.7.0...v3.7.1) (2026-09-25)


### Bug Fixes

* Busy errors no longer report a command as running while it only waits for a stalled Unity main thread ([#2948](https://github.com/hatayama/unity-cli-loop/issues/2948)) ([0acc1a7](https://github.com/hatayama/unity-cli-loop/commit/0acc1a7d652dd64ad5fc9346346852f5160758a5))
* Concurrent compile-check runs on one project wait for each other instead of corrupting each other's results ([#2946](https://github.com/hatayama/unity-cli-loop/issues/2946)) ([6e2d1c5](https://github.com/hatayama/unity-cli-loop/commit/6e2d1c5ba3df51929963a0c5c6e963e716ba3213))
* control-play-mode follows the active Play Mode Scenario so Virtual Players launch ([#2980](https://github.com/hatayama/unity-cli-loop/issues/2980)) ([741e47d](https://github.com/hatayama/unity-cli-loop/commit/741e47def853db7a3549731f77ad9e96f71e3119))
* Pause-point expiry no longer resumes a manually paused Editor ([#2969](https://github.com/hatayama/unity-cli-loop/issues/2969)) ([2e4fcef](https://github.com/hatayama/unity-cli-loop/commit/2e4fcef104cb505028d4f2f80e52bd2e996351d0))

## [3.7.0](https://github.com/hatayama/unity-cli-loop/compare/v3.6.3...v3.7.0) (2026-09-23)


### Features

* A dynamic-code error that names a member hot reload added now explains it ([#2857](https://github.com/hatayama/unity-cli-loop/issues/2857)) ([faf10d0](https://github.com/hatayama/unity-cli-loop/commit/faf10d066ade59eaf6577aea404d7aa8fac13667))
* A dynamic-code snippet can name a type hot reload just introduced ([#2859](https://github.com/hatayama/unity-cli-loop/issues/2859)) ([cb61f8a](https://github.com/hatayama/unity-cli-loop/commit/cb61f8aec8c1f6897db40413babbd8fa9e44555c))
* a Unity message added by hot reload now runs during Play Mode ([#2822](https://github.com/hatayama/unity-cli-loop/issues/2822)) ([035a6f0](https://github.com/hatayama/unity-cli-loop/commit/035a6f0606019ade7df386249b2f6bd4033d4f65))
* Hot reload applies a getter-only property body edit of an introduced type instead of asking for a compile ([#2858](https://github.com/hatayama/unity-cli-loop/issues/2858)) ([55c7a3d](https://github.com/hatayama/unity-cli-loop/commit/55c7a3da2104b498b2df8823b3ac3972b2f9d1a9))
* Hot reload applies methods, fields, and properties added to an introduced type without a compile ([#2802](https://github.com/hatayama/unity-cli-loop/issues/2802)) ([462f1d0](https://github.com/hatayama/unity-cli-loop/commit/462f1d0542670741a71fd139c5e58ba80e3e603d))
* Hot reload lets added methods use private static properties of compiled types ([#2847](https://github.com/hatayama/unity-cli-loop/issues/2847)) ([a398c4c](https://github.com/hatayama/unity-cli-loop/commit/a398c4ccd1af652c37983e7e54e9874de168496a))
* Hot reload patches body-only edits of an introduced type without a compile ([#2796](https://github.com/hatayama/unity-cli-loop/issues/2796)) ([094f90b](https://github.com/hatayama/unity-cli-loop/commit/094f90b58f0104c42fed690ae1a4d936ab54da45))
* Hot reload warns when an applied method reads an added field that only skipped methods assign ([#2848](https://github.com/hatayama/unity-cli-loop/issues/2848)) ([79d932b](https://github.com/hatayama/unity-cli-loop/commit/79d932bb1b991de62e85e423a52a294bd76f379c))
* Hot reload without --files selects again the new files a Play Mode domain reload discarded ([#2853](https://github.com/hatayama/unity-cli-loop/issues/2853)) ([14c7cc5](https://github.com/hatayama/unity-cli-loop/commit/14c7cc5b8eac15fe70beffeeb32990422f418fa1))
* Hot reload's skipped-writer warning also covers added property accessors and added auto-properties ([#2850](https://github.com/hatayama/unity-cli-loop/issues/2850)) ([526a5ad](https://github.com/hatayama/unity-cli-loop/commit/526a5adc22ce26df2c86eeda1a09818021e34eac))
* hot-reload says whether the CLI should compile the edits it could not apply, chosen by --compile-on-skip ([#2819](https://github.com/hatayama/unity-cli-loop/issues/2819)) ([edf54a3](https://github.com/hatayama/unity-cli-loop/commit/edf54a34a1440c5a130477f406248033ea977d88))
* uloop installs, updates, and downloads its project runner on Linux ([#2855](https://github.com/hatayama/unity-cli-loop/issues/2855)) ([828e141](https://github.com/hatayama/unity-cli-loop/commit/828e14144ef0b100a7c7e099370bd824c2a2d103))


### Bug Fixes

* A busy error while the Editor is paused says the running command cannot finish and how to recover ([#2860](https://github.com/hatayama/unity-cli-loop/issues/2860)) ([63e4ac5](https://github.com/hatayama/unity-cli-loop/commit/63e4ac58b8b18ce1f83ea00ba8c57e9a8159ec51))
* A cancelled execute-dynamic-code request that never finishes stops blocking other commands after a grace period ([#2922](https://github.com/hatayama/unity-cli-loop/issues/2922)) ([a1f1c03](https://github.com/hatayama/unity-cli-loop/commit/a1f1c031d3c9050d88a90647db4482d05f1eea3d))
* A cancelled execute-dynamic-code run no longer leaves Unity busy until the Editor restarts ([#2921](https://github.com/hatayama/unity-cli-loop/issues/2921)) ([822195d](https://github.com/hatayama/unity-cli-loop/commit/822195de1dd5915d0dab84b15636b53588f1eba9))
* A field added with a new-object initializer applies in the same reload that edits the introduced type it creates ([#2865](https://github.com/hatayama/unity-cli-loop/issues/2865)) ([71f8392](https://github.com/hatayama/unity-cli-loop/commit/71f83927825c5f0ec811511a2bf1df5036728432))
* A hot reload of several files reports the line-count caveat once instead of repeating it per file ([#2862](https://github.com/hatayama/unity-cli-loop/issues/2862)) ([ee67eb0](https://github.com/hatayama/unity-cli-loop/commit/ee67eb0f68221108e1ee96f398c1b4c90adaaf52))
* A hot reload says when a field's new initializer cannot reach the value it already holds ([#2867](https://github.com/hatayama/unity-cli-loop/issues/2867)) ([404a103](https://github.com/hatayama/unity-cli-loop/commit/404a103291bb9e5e9d2178cb1b509a0a545e8c88))
* A hot reload that lists a file twice no longer tells the second copy it continues an earlier run ([#2931](https://github.com/hatayama/unity-cli-loop/issues/2931)) ([023b168](https://github.com/hatayama/unity-cli-loop/commit/023b168ee20f9103879353011ec1c676b2d235ba))
* A hot reload that skips a member it deactivates now says what to change instead of asking for another reload ([#2866](https://github.com/hatayama/unity-cli-loop/issues/2866)) ([2125ce8](https://github.com/hatayama/unity-cli-loop/commit/2125ce81b4895c3ee5a17c280f093b54279e7280))
* A hot reload that skips a method now says when an earlier reload's patch keeps running ([#2868](https://github.com/hatayama/unity-cli-loop/issues/2868)) ([dd2f70a](https://github.com/hatayama/unity-cli-loop/commit/dd2f70a344444abed66448416d2510822019cc87))
* Agent skill docs for pause points, hot reload, and video recording now match actual tool behavior ([#2761](https://github.com/hatayama/unity-cli-loop/issues/2761)) ([cc12dc2](https://github.com/hatayama/unity-cli-loop/commit/cc12dc2bae88c39bc2c36d0b0988e0b5ee317323))
* An expired pause point no longer blames a branch condition when the method ran only after the window closed ([#2863](https://github.com/hatayama/unity-cli-loop/issues/2863)) ([7e46831](https://github.com/hatayama/unity-cli-loop/commit/7e46831d8b9b8b42ff12f6214f54ae0bdc358e42))
* Dynamic code exception and diagnostic line numbers stay correct when one line holds a block or two statements ([#2816](https://github.com/hatayama/unity-cli-loop/issues/2816)) ([75e0939](https://github.com/hatayama/unity-cli-loop/commit/75e0939451b5cfbdd9f2d74c2f1174367a918ce2))
* Hot reload and dynamic-code answers explain cross-assembly introduced types, always report introduced-type counts, and keep skipped-method warnings readable ([#2818](https://github.com/hatayama/unity-cli-loop/issues/2818)) ([fbdae2d](https://github.com/hatayama/unity-cli-loop/commit/fbdae2de43d93688aa0f46d0111315eede9bc046))
* Hot reload answers name what actually blocked the reload instead of misleading the reader ([#2815](https://github.com/hatayama/unity-cli-loop/issues/2815)) ([ca3ec89](https://github.com/hatayama/unity-cli-loop/commit/ca3ec89a56e2427624fbf560d2f7e45de415eca0))
* Hot reload handles more added-member edits, keeps pause points on compiled methods, and reports re-applied files more clearly ([#2843](https://github.com/hatayama/unity-cli-loop/issues/2843)) ([7e94d5e](https://github.com/hatayama/unity-cli-loop/commit/7e94d5e1f65fdfb48ac2ba749c1bd59bce8e082e))
* Hot reload keeps working on a file whose type it introduced, and explains what it cannot do there ([#2807](https://github.com/hatayama/unity-cli-loop/issues/2807)) ([78823c2](https://github.com/hatayama/unity-cli-loop/commit/78823c2f5d8b4726348f451eec85b4da25fd229e))
* Hot reload messages name the assembly definition, members, and callee that stopped an edit from applying ([#2861](https://github.com/hatayama/unity-cli-loop/issues/2861)) ([7917e87](https://github.com/hatayama/unity-cli-loop/commit/7917e87d6946bedd2614c54ae86a16e4874377a0))
* Hot reload refuses edits that would drop earlier added methods, gives the right advice in Play Mode, and reports its results accurately ([#2834](https://github.com/hatayama/unity-cli-loop/issues/2834)) ([6d4a57e](https://github.com/hatayama/unity-cli-loop/commit/6d4a57e3ea8bc397ef561d9f70f740c3e2508a69))
* Hot reload reports what a run actually did and skips added methods it cannot verify ([#2830](https://github.com/hatayama/unity-cli-loop/issues/2830)) ([c90d226](https://github.com/hatayama/unity-cli-loop/commit/c90d2265a7f5f1bdafe958c24e4bf26aa44f69f4))
* Hot reload skips methods that pass an event by ref instead of emitting a shim that does not compile ([#2845](https://github.com/hatayama/unity-cli-loop/issues/2845)) ([f562877](https://github.com/hatayama/unity-cli-loop/commit/f562877c6c802d2ac56781bd0b9fa052eaf40d35))
* Hot reload stops reprinting a resolved warning and pause point stops adding a contradicting line ([#2872](https://github.com/hatayama/unity-cli-loop/issues/2872)) ([0a80c8c](https://github.com/hatayama/unity-cli-loop/commit/0a80c8c730ec7019b293858506454ea8e0b5c805))
* Input assertion suppression recognizes Input System 1.20's monitor-removal frame ([#2904](https://github.com/hatayama/unity-cli-loop/issues/2904)) ([2b49ef1](https://github.com/hatayama/unity-cli-loop/commit/2b49ef1ad1d6d2aee0bcc4a820cc2912ea2e788d))
* Input simulation no longer logs an Input System assertion when an input callback disables its action map ([#2851](https://github.com/hatayama/unity-cli-loop/issues/2851)) ([212a67e](https://github.com/hatayama/unity-cli-loop/commit/212a67e418db576ac0f1422838ee2382fd491fd2))
* Introduced-type compile reasons no longer list member order or enum header changes that a removal or an added member already explains ([#2817](https://github.com/hatayama/unity-cli-loop/issues/2817)) ([cee0749](https://github.com/hatayama/unity-cli-loop/commit/cee07495806f52e1da1d0eb47de2e1b9f736c494))
* Pause points are refused inside methods hot reload added, and hot reload messages say how to keep reloading ([#2838](https://github.com/hatayama/unity-cli-loop/issues/2838)) ([ebcdbe5](https://github.com/hatayama/unity-cli-loop/commit/ebcdbe5755d2618313d351b164ec6207e21540b6))
* simulate-mouse-input always releases the mouse button when a pause point interrupts a press ([#2856](https://github.com/hatayama/unity-cli-loop/issues/2856)) ([9083f50](https://github.com/hatayama/unity-cli-loop/commit/9083f50f24ab479228a5b41c90013e89b3559ec4))
* The compile skill tells agents when to use hot-reload instead ([#2917](https://github.com/hatayama/unity-cli-loop/issues/2917)) ([cbee05b](https://github.com/hatayama/unity-cli-loop/commit/cbee05b9c1792db9761def9a2dc1122fcacde0ed))

## [3.6.3](https://github.com/hatayama/unity-cli-loop/compare/v3.6.2...v3.6.3) (2026-09-10)


### Bug Fixes

* installed skills no longer stay Outdated when a tool is turned off ([#2757](https://github.com/hatayama/unity-cli-loop/issues/2757)) ([f24fe70](https://github.com/hatayama/unity-cli-loop/commit/f24fe70b180c7647e2ac80e92af777b98c4ce362))

## [3.6.2](https://github.com/hatayama/unity-cli-loop/compare/v3.6.1...v3.6.2) (2026-09-09)


### Bug Fixes

* Hot reload no longer reports a change that is not actually live ([#2741](https://github.com/hatayama/unity-cli-loop/issues/2741)) ([fa6d872](https://github.com/hatayama/unity-cli-loop/commit/fa6d872108db77443a8ab99a2f4dd9016079e8b2))

## [3.6.1](https://github.com/hatayama/unity-cli-loop/compare/v3.6.0...v3.6.1) (2026-09-08)


### Bug Fixes

* Hot reload now works for scripts inside packages ([#2713](https://github.com/hatayama/unity-cli-loop/issues/2713)) ([80c40a4](https://github.com/hatayama/unity-cli-loop/commit/80c40a4a83b8d7aabcb0185d37df21e8681a22bc))

## [3.6.0](https://github.com/hatayama/unity-cli-loop/compare/v3.5.0...v3.6.0) (2026-09-08)


### Features

* enable-pause-point --persist re-arms the pause point after a domain reload ([#2681](https://github.com/hatayama/unity-cli-loop/issues/2681)) ([9c0f195](https://github.com/hatayama/unity-cli-loop/commit/9c0f195354785295e2d1e1d8887d0ad37c6c4414))
* Hot reload now applies newly written types and explains the declarations it cannot apply ([#2676](https://github.com/hatayama/unity-cli-loop/issues/2676)) ([3bc9471](https://github.com/hatayama/unity-cli-loop/commit/3bc94710e30ae33f35f80fdc2cf44ffde88a2076))
* record-video can now record any Editor window, not just the Game View ([#2680](https://github.com/hatayama/unity-cli-loop/issues/2680)) ([902cb03](https://github.com/hatayama/unity-cli-loop/commit/902cb034ca57ceea7c18fc794cc09bd005471a05))
* Watch expressions now survive domain reloads ([#2679](https://github.com/hatayama/unity-cli-loop/issues/2679)) ([bdae397](https://github.com/hatayama/unity-cli-loop/commit/bdae39780b494bedf49953eab8047fa6db8d8597))


### Bug Fixes

* an unchanged introduced type is no longer rejected as changed when a compiled type it uses is part of the same reload ([#2697](https://github.com/hatayama/unity-cli-loop/issues/2697)) ([abcc8cd](https://github.com/hatayama/unity-cli-loop/commit/abcc8cd4d71f2c47057ba6c823e2b03af02152bb))
* **asmdef:** scope Infrastructure precompiled references to Newtonsoft.Json ([#2672](https://github.com/hatayama/unity-cli-loop/issues/2672)) ([a88e080](https://github.com/hatayama/unity-cli-loop/commit/a88e080a9bae309d37f3ec9651d73f68fc47929b))
* CLI update button now shows the version it will actually install ([#2686](https://github.com/hatayama/unity-cli-loop/issues/2686)) ([238c126](https://github.com/hatayama/unity-cli-loop/commit/238c126ca82da1188075516ce2371c25d0bbd331))
* enable-pause-point --await no longer waits out the timeout when its trigger is refused by a marker that was not hit ([#2683](https://github.com/hatayama/unity-cli-loop/issues/2683)) ([97710aa](https://github.com/hatayama/unity-cli-loop/commit/97710aa78951a5d9174698836e12f1a4ef9211e0))
* execute-dynamic-code now explains when a missing type is one hot reload introduced ([#2701](https://github.com/hatayama/unity-cli-loop/issues/2701)) ([81d61cc](https://github.com/hatayama/unity-cli-loop/commit/81d61cc9c5f14d85d27c6013f44e6429a4e36b6d))
* find-game-objects retry hint now shows search modes in the documented lowercase spelling ([#2661](https://github.com/hatayama/unity-cli-loop/issues/2661)) ([7d421e1](https://github.com/hatayama/unity-cli-loop/commit/7d421e10c1ee886d52d8db1561793fa3ba737838))
* hot reload now reports a file with syntax errors as Failed instead of applying nothing and answering Success ([#2684](https://github.com/hatayama/unity-cli-loop/issues/2684)) ([d8d7ec4](https://github.com/hatayama/unity-cli-loop/commit/d8d7ec42afbfb77aed15238c0589c6f6e7a14699))
* hot reload now reports the compiler errors of a failed introduced-type compilation with the file they belong to ([#2696](https://github.com/hatayama/unity-cli-loop/issues/2696)) ([b2de0d1](https://github.com/hatayama/unity-cli-loop/commit/b2de0d147cbfb83cc1d29fdd99ff1120f08d0bea))
* hot reload Warnings no longer repeat every Skipped method row verbatim ([#2698](https://github.com/hatayama/unity-cli-loop/issues/2698)) ([81cffcc](https://github.com/hatayama/unity-cli-loop/commit/81cffccf9b5eb82f365d13a1166cf39b9ab59c74))
* pause point no longer suggests the raw capture API as a way to recover a clipped at-line value ([#2700](https://github.com/hatayama/unity-cli-loop/issues/2700)) ([30432ef](https://github.com/hatayama/unity-cli-loop/commit/30432ef76b15b6dea1242814d99be99c22d28a38))
* Returning focus to the Editor during Play Mode no longer throws ([#2712](https://github.com/hatayama/unity-cli-loop/issues/2712)) ([3e26325](https://github.com/hatayama/unity-cli-loop/commit/3e2632509301a080a153dd9bf866b534d1e4880b))
* uloop compile now warns when armed pause points will be dropped in Edit Mode ([#2678](https://github.com/hatayama/unity-cli-loop/issues/2678)) ([c2a06ca](https://github.com/hatayama/unity-cli-loop/commit/c2a06cae0afdd4d67ea6b7a7684e3e398b99e4df))

## [3.5.0](https://github.com/hatayama/unity-cli-loop/compare/v3.4.0...v3.5.0) (2026-09-07)


### Features

* Record the Game View to video while Play Mode runs ([#2487](https://github.com/hatayama/unity-cli-loop/issues/2487)) ([7cadda9](https://github.com/hatayama/unity-cli-loop/commit/7cadda9d1fb451d0fcafe33d8f32929049937d16))


### Bug Fixes

* find-game-objects and replay-input now document their option values in lowercase like the other single-word options ([#2659](https://github.com/hatayama/unity-cli-loop/issues/2659)) ([07fd55c](https://github.com/hatayama/unity-cli-loop/commit/07fd55cbd484ee7235160c246078ca166622c6f3))
* Hot reload no longer pays a process start for every worker run ([#2648](https://github.com/hatayama/unity-cli-loop/issues/2648)) ([0adfbb2](https://github.com/hatayama/unity-cli-loop/commit/0adfbb2bb6e4834d73bd531ef722bf1f843ee635))
* Hot reload no longer re-scans an unchanged assembly for callers on every run ([#2642](https://github.com/hatayama/unity-cli-loop/issues/2642)) ([318884c](https://github.com/hatayama/unity-cli-loop/commit/318884c5015b596d177fda4b353b342e3aea107b))

## [3.4.0](https://github.com/hatayama/unity-cli-loop/compare/v3.3.0...v3.4.0) (2026-09-06)


### Features

* Hot reload now applies added properties instead of requiring a GetX() workaround ([#2631](https://github.com/hatayama/unity-cli-loop/issues/2631)) ([e5a774a](https://github.com/hatayama/unity-cli-loop/commit/e5a774aec764005234b47adfd0b8ec014f6cd919))
* Hot reload now applies edits across several files of the same assembly, including members added in another edited file ([#2608](https://github.com/hatayama/unity-cli-loop/issues/2608)) ([09662d9](https://github.com/hatayama/unity-cli-loop/commit/09662d9a3de1c4d186db9c3af7782780a3195007))


### Bug Fixes

* compile and run-tests now say how many hot-reload changes the domain reload dropped ([#2611](https://github.com/hatayama/unity-cli-loop/issues/2611)) ([66ab19c](https://github.com/hatayama/unity-cli-loop/commit/66ab19c3ab6dcb2ebab7d55995b177c3f4308c5a))
* Dynamic code execution keeps using the fast compiler on the newest editor releases ([#2639](https://github.com/hatayama/unity-cli-loop/issues/2639)) ([15d4a14](https://github.com/hatayama/unity-cli-loop/commit/15d4a14b7905f563bcc52d6213bb4b201cf59d63))
* execute-dynamic-code no longer leaves an open Undo recording that dirties UI scenes ([#2632](https://github.com/hatayama/unity-cli-loop/issues/2632)) ([7b53b23](https://github.com/hatayama/unity-cli-loop/commit/7b53b23c003524426ae8c7995174432c81c62b31))
* Hot reload binds added methods reached through compiled types and explains unresolved types ([#2613](https://github.com/hatayama/unity-cli-loop/issues/2613)) ([46d4a7d](https://github.com/hatayama/unity-cli-loop/commit/46d4a7d67fb1a3e889c613cfcd7c540a48f4ddde))
* Hot reload folds line-count warnings of auto re-applied files into the continuing summary ([#2615](https://github.com/hatayama/unity-cli-loop/issues/2615)) ([23bb963](https://github.com/hatayama/unity-cli-loop/commit/23bb963fb401968bcda1abe6101ac121bc640921))
* Hot reload keeps callers in other files bound to the newest added-member body ([#2612](https://github.com/hatayama/unity-cli-loop/issues/2612)) ([5faf240](https://github.com/hatayama/unity-cli-loop/commit/5faf240cae67fbc54988b7be29a3f2cd1639d7b6))
* Hot reload lifecycle note now covers methods reached through intermediate calls from Awake or Start ([#2620](https://github.com/hatayama/unity-cli-loop/issues/2620)) ([3612dc0](https://github.com/hatayama/unity-cli-loop/commit/3612dc0836ee8390f83b504c3a8e606142b42e4e))
* Hot reload now reports an added auto-property as out of scope instead of a generic outside-method-bodies warning ([#2616](https://github.com/hatayama/unity-cli-loop/issues/2616)) ([28ef1c2](https://github.com/hatayama/unity-cli-loop/commit/28ef1c28b8051d86bcf61eb9a5d26ea3e0ec9b31))
* Hot reload now warns that an added test method stays invisible to the Test Runner until compile ([#2619](https://github.com/hatayama/unity-cli-loop/issues/2619)) ([1cc5eb7](https://github.com/hatayama/unity-cli-loop/commit/1cc5eb7f9fc75aa7ee497823f7ceb4960ac74315))
* Pause-point warning no longer suggests execute-dynamic-code for hot-reload added fields ([#2614](https://github.com/hatayama/unity-cli-loop/issues/2614)) ([5a9887a](https://github.com/hatayama/unity-cli-loop/commit/5a9887ac368231f97881a03922c45fcef8ea46f7))
* Prevent unsafe hot reload signature replacements ([#2624](https://github.com/hatayama/unity-cli-loop/issues/2624)) ([37463f4](https://github.com/hatayama/unity-cli-loop/commit/37463f43555370ef0986fa827edb40031bbe0c3e))
* The dynamic compilation error now names the compiler files it could not find ([#2637](https://github.com/hatayama/unity-cli-loop/issues/2637)) ([155ba06](https://github.com/hatayama/unity-cli-loop/commit/155ba06658a8766d08e4749a6305e0f1f30cdbe8))

## [3.3.0](https://github.com/hatayama/unity-cli-loop/compare/v3.2.1...v3.3.0) (2026-09-04)


### Features

* compile response now explains indeterminate results and hints at asmdef reference gaps ([#2534](https://github.com/hatayama/unity-cli-loop/issues/2534)) ([4e35b65](https://github.com/hatayama/unity-cli-loop/commit/4e35b6522f1a92c7ec6931fb1d76223f5c5dc874))
* enable-pause-point can capture values right after the line runs with --snapshot-timing post-line ([#2543](https://github.com/hatayama/unity-cli-loop/issues/2543)) ([54aab03](https://github.com/hatayama/unity-cli-loop/commit/54aab031ccbc1fb980f77a10edad499f018c05d2))
* hot-reload --status lists live added fields and explains superseded signatures ([#2548](https://github.com/hatayama/unity-cli-loop/issues/2548)) ([6079be8](https://github.com/hatayama/unity-cli-loop/commit/6079be8f6c1b1cf25ea64d983870e29705e2e769))
* **hot-reload:** patch methods that raise field-like events and explain the initializer-less added field ([#2589](https://github.com/hatayama/unity-cli-loop/issues/2589)) ([05d1fbf](https://github.com/hatayama/unity-cli-loop/commit/05d1fbf285a7d19e82e87262429da07fc1c7e9d8))
* pause-point warnings are returned as separate entries and repeated hot-reload line-shift warnings are summarized ([#2546](https://github.com/hatayama/unity-cli-loop/issues/2546)) ([6f98150](https://github.com/hatayama/unity-cli-loop/commit/6f98150f6487f04e914a4b160f3ce4cf3f605ba6))
* **pause-point:** report parameters that cannot be captured ([#2572](https://github.com/hatayama/unity-cli-loop/issues/2572)) ([b0b1fd3](https://github.com/hatayama/unity-cli-loop/commit/b0b1fd3f405ef3ab172a5ea9116cb5889b3fb8bb))
* run-tests can filter by test class name ([#2536](https://github.com/hatayama/unity-cli-loop/issues/2536)) ([de91193](https://github.com/hatayama/unity-cli-loop/commit/de911932f26894f34bc9a26f1b6cc79e5c4a1a89))
* run-tests can keep the project's Enter Play Mode settings and survive the Domain Reload with --respect-enter-play-mode-settings ([#2529](https://github.com/hatayama/unity-cli-loop/issues/2529)) ([bec8e63](https://github.com/hatayama/unity-cli-loop/commit/bec8e63d7c41288178c8be56af8c2156f9eb1af7))
* run-tests proposes a ready-to-write test asmdef when no test assembly exists ([#2544](https://github.com/hatayama/unity-cli-loop/issues/2544)) ([8bda155](https://github.com/hatayama/unity-cli-loop/commit/8bda155681190eaa8e077ef3fe098aadd601dbd0))


### Bug Fixes

* build .uloop/outputs paths with the native separator on Windows ([#2591](https://github.com/hatayama/unity-cli-loop/issues/2591)) ([7524a5d](https://github.com/hatayama/unity-cli-loop/commit/7524a5dda1b1a5c3b83ac54d380f67c10b2fa53b))
* clear-pause-point no longer claims it resumed Play Mode after an EditMode hit ([#2535](https://github.com/hatayama/unity-cli-loop/issues/2535)) ([25440c7](https://github.com/hatayama/unity-cli-loop/commit/25440c755f08009201f9386c5c3dd77f56eb11de))
* **compile:** stop holding Auto Refresh while the Editor is unfocused ([#2581](https://github.com/hatayama/unity-cli-loop/issues/2581)) ([a94df3c](https://github.com/hatayama/unity-cli-loop/commit/a94df3c4139af456ba4f178288ef3eb28e455991))
* **execute-dynamic-code:** drop the unfocused throttle hint while Play Mode is paused ([#2564](https://github.com/hatayama/unity-cli-loop/issues/2564)) ([6ee809d](https://github.com/hatayama/unity-cli-loop/commit/6ee809d41065db363254b0234c92054effa84890))
* **execute-dynamic-code:** explain that --code takes top-level statements when no Execute method is found ([#2567](https://github.com/hatayama/unity-cli-loop/issues/2567)) ([c10f9bc](https://github.com/hatayama/unity-cli-loop/commit/c10f9bcef62c0bcf2e02e3a39d7472ddf20f9f92))
* **get-logs:** report Debug.Assert failures as Error instead of Log ([#2558](https://github.com/hatayama/unity-cli-loop/issues/2558)) ([5920896](https://github.com/hatayama/unity-cli-loop/commit/59208960c59def1c77caef6da90583562b3ba71c))
* Hot reload names an unresolved added-field type instead of blaming shim visibility ([#2549](https://github.com/hatayama/unity-cli-loop/issues/2549)) ([af4cbc1](https://github.com/hatayama/unity-cli-loop/commit/af4cbc175ad63816d81296bd9a8d013eccf20db3))
* hot-reload reports added consts separately and skips only the edited event accessor ([#2545](https://github.com/hatayama/unity-cli-loop/issues/2545)) ([b94fd7d](https://github.com/hatayama/unity-cli-loop/commit/b94fd7d53b452c21c5cd68c222e9954a8d005b75))
* **hot-reload:** count patches reverted by an all-unchanged run ([#2578](https://github.com/hatayama/unity-cli-loop/issues/2578)) ([02e444c](https://github.com/hatayama/unity-cli-loop/commit/02e444c5eecd8db21b4284afb97c8c83cff1042c))
* **hot-reload:** hold Auto Refresh while patches are active so focus return does not stop Play Mode ([#2586](https://github.com/hatayama/unity-cli-loop/issues/2586)) ([6cf5b44](https://github.com/hatayama/unity-cli-loop/commit/6cf5b449543a8984d3daa110ba202a52ece1f3cf))
* **hot-reload:** list Skipped methods in Warnings instead of only pointing at Methods ([#2571](https://github.com/hatayama/unity-cli-loop/issues/2571)) ([5eaa983](https://github.com/hatayama/unity-cli-loop/commit/5eaa983bd41158eb4112b768a7d19bd57a5578f1))
* **hot-reload:** name the same-file added method as the hot-reloadable alternative to an added property ([#2563](https://github.com/hatayama/unity-cli-loop/issues/2563)) ([46ed398](https://github.com/hatayama/unity-cli-loop/commit/46ed39899b09a95f0df2c119f82ae1f624d2fd20))
* **hot-reload:** report remaining active patches when no changed files are found ([#2577](https://github.com/hatayama/unity-cli-loop/issues/2577)) ([02b6259](https://github.com/hatayama/unity-cli-loop/commit/02b6259fe59ca2028c02583570162df42ec63279))
* **hot-reload:** report stale patches and stop silent patch loss on run-tests ([#2588](https://github.com/hatayama/unity-cli-loop/issues/2588)) ([76b5af7](https://github.com/hatayama/unity-cli-loop/commit/76b5af777ac1891f906806907d44aaceecfb02a8))
* **pause-point:** abort on synchronous trigger rejection and key expired guidance on MethodEntryCount ([#2587](https://github.com/hatayama/unity-cli-loop/issues/2587)) ([37a454a](https://github.com/hatayama/unity-cli-loop/commit/37a454a7617d2b2c2f2cc2a1fd08691c6fedee83))
* **pause-point:** accept --file/--line on clear-pause-point ([#2585](https://github.com/hatayama/unity-cli-loop/issues/2585)) ([e32591c](https://github.com/hatayama/unity-cli-loop/commit/e32591cfad069704c8f1d63dd74baf16fddbe0eb))
* **pause-point:** capture post-line values after a same-line if body instead of before its branch ([#2566](https://github.com/hatayama/unity-cli-loop/issues/2566)) ([b815160](https://github.com/hatayama/unity-cli-loop/commit/b815160c2aca897686940e93b8f09509966cd878))
* **pause-point:** carry every warning in Warnings and point Message at it ([#2573](https://github.com/hatayama/unity-cli-loop/issues/2573)) ([c8e1fe6](https://github.com/hatayama/unity-cli-loop/commit/c8e1fe633a09c86d02ac579930a8719437efff08))
* **pause-point:** say that --await returned on the first trace hit ([#2562](https://github.com/hatayama/unity-cli-loop/issues/2562)) ([1508bcf](https://github.com/hatayama/unity-cli-loop/commit/1508bcfa2ad4f5a122bb68a6e35ee99db6629e93))
* **pause-point:** stop advertising --trigger with a leading uloop in the arming hint ([#2557](https://github.com/hatayama/unity-cli-loop/issues/2557)) ([46a7f0f](https://github.com/hatayama/unity-cli-loop/commit/46a7f0f4848da0b01930d11c3106fefcc3dbcf12))
* **pause-point:** stop claiming a physics message method was never invoked when the patch may have been bypassed ([#2580](https://github.com/hatayama/unity-cli-loop/issues/2580)) ([4b69bd7](https://github.com/hatayama/unity-cli-loop/commit/4b69bd72116670cae39fa23b5bd5597c9fefd7f6))
* **pause-point:** stop recommending a longer timeout when the armed line was never reached ([#2579](https://github.com/hatayama/unity-cli-loop/issues/2579)) ([c65bbec](https://github.com/hatayama/unity-cli-loop/commit/c65bbec1928cc2fe820f41ce48123229ac7224ff))
* **pause-point:** stop resuming Play for a marker that already hit ([#2553](https://github.com/hatayama/unity-cli-loop/issues/2553)) ([7952379](https://github.com/hatayama/unity-cli-loop/commit/7952379887063087d1672af7327ed93a63dd1bbd))
* **pause-point:** warn before clear-pause-point resumes Play Mode ([#2570](https://github.com/hatayama/unity-cli-loop/issues/2570)) ([ba28ed9](https://github.com/hatayama/unity-cli-loop/commit/ba28ed9ebc30438d8deda88ef36bcc805c3651e1))
* Screenshots taken while Play Mode is paused now warn that UGUI may show the previous frame ([#2531](https://github.com/hatayama/unity-cli-loop/issues/2531)) ([63612cb](https://github.com/hatayama/unity-cli-loop/commit/63612cb9ea1ce89fbc59173b27a2df18bdbc82d0))
* simulate-keyboard press-edge diagnostics no longer report a missing gameplay update on Fixed/Manual input projects ([#2532](https://github.com/hatayama/unity-cli-loop/issues/2532)) ([5f0cb1d](https://github.com/hatayama/unity-cli-loop/commit/5f0cb1d4d744a21f2a3bd8ab819bc74224379844))
* **simulate-keyboard:** say whether the press reached the game when a pause point interrupts it ([#2576](https://github.com/hatayama/unity-cli-loop/issues/2576)) ([4ad6da9](https://github.com/hatayama/unity-cli-loop/commit/4ad6da9eb69ebffb5d4e0a00f959c050434ff66e))
* simulate-mouse-input reports whether an interrupted press reached the game instead of "may have registered" ([#2530](https://github.com/hatayama/unity-cli-loop/issues/2530)) ([3f06b4e](https://github.com/hatayama/unity-cli-loop/commit/3f06b4e665286a3722004125ad912ccc3aa35a78))

## [3.2.1](https://github.com/hatayama/unity-cli-loop/compare/v3.2.0...v3.2.1) (2026-09-02)


### Bug Fixes

* Skill instructions now match what the tools actually guarantee ([#2498](https://github.com/hatayama/unity-cli-loop/issues/2498)) ([e839eef](https://github.com/hatayama/unity-cli-loop/commit/e839eefe29900eb370d8522fb2979c9e0db36127))

## [3.2.0](https://github.com/hatayama/unity-cli-loop/compare/v3.1.0...v3.2.0) (2026-09-02)


### Features

* **editor:** stand down CLI install actions for winget-managed uloop ([d46ce20](https://github.com/hatayama/unity-cli-loop/commit/d46ce2017497b538bbd6ff23f0c555051ed6ed90))


### Bug Fixes

* Skills no longer show as Outdated when other tools add extra files at the skill root ([#2490](https://github.com/hatayama/unity-cli-loop/issues/2490)) ([c78b099](https://github.com/hatayama/unity-cli-loop/commit/c78b0993191f020dcd045d8be0602cbb1ad2953d))

## [3.1.0](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0...v3.1.0) (2026-08-31)


### Features

* run-tests can now keep, fail on, or discard unsaved editor changes ([#2478](https://github.com/hatayama/unity-cli-loop/issues/2478)) ([758fb12](https://github.com/hatayama/unity-cli-loop/commit/758fb12bc0c9ea7f199f59bcbfa6002485d6b41b))


### Bug Fixes

* Unsaved Scene and Prefab Stage edits are no longer saved automatically when Unity regains focus ([#2476](https://github.com/hatayama/unity-cli-loop/issues/2476)) ([75308ba](https://github.com/hatayama/unity-cli-loop/commit/75308ba84e3820c5fce5c32e47063e0e1d4b5aae))

## [3.0.0](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.81...v3.0.0) (2026-08-31)


### Miscellaneous Chores

* force release 3.0.0 ([6233aa5](https://github.com/hatayama/unity-cli-loop/commit/6233aa514a2fb63103ae5780a42602de30becd28))

## [3.0.0-beta.81](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.80...v3.0.0-beta.81) (2026-08-28)


### Bug Fixes

* hot reload no longer fails when an inactive #if region precedes the edited method ([#2450](https://github.com/hatayama/unity-cli-loop/issues/2450)) ([dd78fa3](https://github.com/hatayama/unity-cli-loop/commit/dd78fa3b97424b80ea06955a15a8ab203f380855))

## [3.0.0-beta.80](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.79...v3.0.0-beta.80) (2026-08-28)


### Features

* add set-code-optimization command and recommend permanent Debug for pause-point ([#2442](https://github.com/hatayama/unity-cli-loop/issues/2442)) ([3c54031](https://github.com/hatayama/unity-cli-loop/commit/3c540310a4e5a6a51ecccc5e04a47c6951a3352a))

## [3.0.0-beta.79](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.78...v3.0.0-beta.79) (2026-08-27)


### Bug Fixes

* complete stub .cs.meta files shipped in the package ([#2441](https://github.com/hatayama/unity-cli-loop/issues/2441)) ([14dba70](https://github.com/hatayama/unity-cli-loop/commit/14dba709e5a646779b31ef533f3a8f2e0399fa04))

## [3.0.0-beta.78](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.77...v3.0.0-beta.78) (2026-08-27)


### Features

* retire the record-input CLI tool in favor of the Recordings window ([#2430](https://github.com/hatayama/unity-cli-loop/issues/2430)) ([54afc07](https://github.com/hatayama/unity-cli-loop/commit/54afc07bff66933dfcd23607e60317ce4c1419a5))
* Suppress the Setup Wizard popup for the whole team from Project Settings ([#2433](https://github.com/hatayama/unity-cli-loop/issues/2433)) ([4bed9ce](https://github.com/hatayama/unity-cli-loop/commit/4bed9ce8423671931c8af190ac2cc18d69f961af))


### Bug Fixes

* discover tools via TypeCache instead of scanning every loaded assembly ([#2435](https://github.com/hatayama/unity-cli-loop/issues/2435)) ([9dcb570](https://github.com/hatayama/unity-cli-loop/commit/9dcb570e45736f08ee1051cc1785c899c29a7744))
* support long Windows paths in hot-reload snapshots ([#2437](https://github.com/hatayama/unity-cli-loop/issues/2437)) ([f2c690b](https://github.com/hatayama/unity-cli-loop/commit/f2c690b05861678c3ad1cf7069d4369db27963d4))

## [3.0.0-beta.77](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.76...v3.0.0-beta.77) (2026-08-26)


### Bug Fixes

* normalize cross-platform behavior found by pre-release Windows verification ([#2428](https://github.com/hatayama/unity-cli-loop/issues/2428)) ([c15576c](https://github.com/hatayama/unity-cli-loop/commit/c15576c7cfed90ac3acfc15dd76775e6d6f60d58))

## [3.0.0-beta.76](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.75...v3.0.0-beta.76) (2026-08-26)


### Bug Fixes

* keep every SKILL.md under the Codex 8KB prompt cap and enforce it in CI ([#2424](https://github.com/hatayama/unity-cli-loop/issues/2424)) ([2679d03](https://github.com/hatayama/unity-cli-loop/commit/2679d03e6340122eb0ffffc15ab06fa2e95829f7))

## [3.0.0-beta.75](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.74...v3.0.0-beta.75) (2026-08-25)


### ⚠ BREAKING CHANGES

* align CLI option names across first-party tools ([#2422](https://github.com/hatayama/unity-cli-loop/issues/2422))

### Features

* accept --file and --line on pause-point-status and await-pause-point ([#2411](https://github.com/hatayama/unity-cli-loop/issues/2411)) ([f650e36](https://github.com/hatayama/unity-cli-loop/commit/f650e36a6bcbd2880dba6ee385c59181895e756f))
* add a max-caller-frames option to enable-pause-point ([779c32b](https://github.com/hatayama/unity-cli-loop/commit/779c32b5af581bdca603be069f245711e4d4760d))
* add arming guidance, re-arm discard warning, and closing-brace warning to enable-pause-point ([#2342](https://github.com/hatayama/unity-cli-loop/issues/2342)) ([a79d386](https://github.com/hatayama/unity-cli-loop/commit/a79d3863f96d6b61ff033d55b53b87607b54cd16))
* add hit-when condition parser and evaluator for pause points ([#2404](https://github.com/hatayama/unity-cli-loop/issues/2404)) ([1075c8f](https://github.com/hatayama/unity-cli-loop/commit/1075c8ff60e15d8c4f1494f9a530134027db0a16))
* add RecommendedNextAction to hot-reload responses with failed outcomes ([#2294](https://github.com/hatayama/unity-cli-loop/issues/2294)) ([90994b3](https://github.com/hatayama/unity-cli-loop/commit/90994b3802184bae3a022bd709214e8e1aa4a4a4))
* add recovery hint to never-invoked patch reason in hot-reload status ([#2360](https://github.com/hatayama/unity-cli-loop/issues/2360)) ([1235c4e](https://github.com/hatayama/unity-cli-loop/commit/1235c4e959eaebdeccefbf68c5de46457370c9ee))
* add structured error fields to hot-reload validation failures ([4473114](https://github.com/hatayama/unity-cli-loop/commit/44731140afa4ca128193ab531cadab1f56e176a8))
* add uloop hot-reload for live C# patching without domain reload ([#2254](https://github.com/hatayama/unity-cli-loop/issues/2254)) ([20e97f6](https://github.com/hatayama/unity-cli-loop/commit/20e97f69c6fd6f64095934a4eebdc18115329e6a))
* align CLI option names across first-party tools ([#2422](https://github.com/hatayama/unity-cli-loop/issues/2422)) ([2e4daff](https://github.com/hatayama/unity-cli-loop/commit/2e4daff6536a7febe88841d9c6104b2fbf8923ff))
* annotate never-invoked active patches in hot-reload status ([#2359](https://github.com/hatayama/unity-cli-loop/issues/2359)) ([5243439](https://github.com/hatayama/unity-cli-loop/commit/5243439e1296c91ca044acc19770e1efd72d47b8))
* annotate pause-point collection previews with order and truncation ([#2293](https://github.com/hatayama/unity-cli-loop/issues/2293)) ([4b9b156](https://github.com/hatayama/unity-cli-loop/commit/4b9b156a74302006372eb0de720e95c4e3094f27))
* compile pending script changes before running tests ([5ab6770](https://github.com/hatayama/unity-cli-loop/commit/5ab6770185af6444b9074424fd88bb667cf8f67b))
* correct the dead-end language-version suggestion in compile NextActions ([#2363](https://github.com/hatayama/unity-cli-loop/issues/2363)) ([c4fa63b](https://github.com/hatayama/unity-cli-loop/commit/c4fa63bdd45cfddcadfec159340facb895a96318))
* decline the Script Updating Consent dialog during CLI compiles ([#2327](https://github.com/hatayama/unity-cli-loop/issues/2327)) ([dc86a7b](https://github.com/hatayama/unity-cli-loop/commit/dc86a7b8ddb1cba4fcf445e3f0fe5692b03bb991))
* default hot-reload --files to sources changed since the last compile ([1c75e85](https://github.com/hatayama/unity-cli-loop/commit/1c75e85ade883553f691c91d116ed9501bb91835))
* default screenshot capture mode to rendering during Play Mode ([#2379](https://github.com/hatayama/unity-cli-loop/issues/2379)) ([393c11f](https://github.com/hatayama/unity-cli-loop/commit/393c11fa00e8cce3bb6e8058b0a06da56ec34233))
* disclose hot-reload patches discarded by a test run's deferred domain reload ([#2343](https://github.com/hatayama/unity-cli-loop/issues/2343)) ([ec94f51](https://github.com/hatayama/unity-cli-loop/commit/ec94f51b4f656e4c3e0b9e15fc318795e0b477b9))
* enable-pause-point switches Release editors to Debug automatically ([b2ba35e](https://github.com/hatayama/unity-cli-loop/commit/b2ba35ee7018ca55e1d36d9bd00d77c768639f60))
* explain frame-boundary pausing on hit responses and surface the expired next action ([#2285](https://github.com/hatayama/unity-cli-loop/issues/2285)) ([812d4fe](https://github.com/hatayama/unity-cli-loop/commit/812d4fed5daaf84c67ea892eddb34f38fa887121))
* explain unreported trigger results on pause-point wait settlement ([#2334](https://github.com/hatayama/unity-cli-loop/issues/2334)) ([ba9590f](https://github.com/hatayama/unity-cli-loop/commit/ba9590fce0e2fe6c571ddab56ef2ef3fd2f27763))
* gate pause-point hits with the hit-when condition ([#2405](https://github.com/hatayama/unity-cli-loop/issues/2405)) ([f5f4e33](https://github.com/hatayama/unity-cli-loop/commit/f5f4e3391e3a131b92d12288fbfe633b4a3c4914))
* include caller stack frames in pause-point hit captures ([6c31a83](https://github.com/hatayama/unity-cli-loop/commit/6c31a8300ca7845e7d5a90bde42cc675df3154a5))
* include editor play/pause state in execute-dynamic-code error responses ([#2377](https://github.com/hatayama/unity-cli-loop/issues/2377)) ([5b029e1](https://github.com/hatayama/unity-cli-loop/commit/5b029e158685d8c57f0b17568713066c8bef50ff))
* include failed test details in run-tests failure responses ([#2302](https://github.com/hatayama/unity-cli-loop/issues/2302)) ([e1909f4](https://github.com/hatayama/unity-cli-loop/commit/e1909f48ecb29132053b3b9d954db37333eb887f))
* include the running tool's elapsed time in single-flight busy rejections ([c5709bd](https://github.com/hatayama/unity-cli-loop/commit/c5709bd769e384249e2d0d4ea1235ad110e30b22))
* label drift candidates with their compiled methods and rebalance the expired hint ([#2415](https://github.com/hatayama/unity-cli-loop/issues/2415)) ([d17ed2d](https://github.com/hatayama/unity-cli-loop/commit/d17ed2d16d673ce187985ce9c976adad36bcf9ab))
* lead line-resolution warnings with a one-line conclusion ([#2361](https://github.com/hatayama/unity-cli-loop/issues/2361)) ([af69ffd](https://github.com/hatayama/unity-cli-loop/commit/af69ffdb84ffa85ac15cadc6dbb27c44095ab20e))
* list all markers when pause-point-status omits --id ([#2413](https://github.com/hatayama/unity-cli-loop/issues/2413)) ([aee4288](https://github.com/hatayama/unity-cli-loop/commit/aee4288a2415efa148e335572442307402cb19e6))
* log assembly-progress stalls while Unity keeps reporting compiling ([de73029](https://github.com/hatayama/unity-cli-loop/commit/de730298fe56b613a12e6899a85b9254477c2203))
* name changed declarations in the outside-body drift warning ([#2284](https://github.com/hatayama/unity-cli-loop/issues/2284)) ([5c28d73](https://github.com/hatayama/unity-cli-loop/commit/5c28d7397fad1acdf48a2f2915eedae2fac6f00c))
* name filtered-out candidate tests when run-tests finds nothing with a filter ([127e2cf](https://github.com/hatayama/unity-cli-loop/commit/127e2cf620d07706e0fb24e4c15f68b24069bd5d))
* name predefined-assembly test methods when run-tests discovers zero tests ([81492ec](https://github.com/hatayama/unity-cli-loop/commit/81492ec04522e94b8a6d826c6f0aa0ed3d340216))
* name the assembly that declares an unresolved namespace in compile NextActions ([#2364](https://github.com/hatayama/unity-cli-loop/issues/2364)) ([30dfe02](https://github.com/hatayama/unity-cli-loop/commit/30dfe02a0d07c8162469b12bdfb5689c98a22fc0))
* note symbol-less caller frames in pause-point responses ([#2298](https://github.com/hatayama/unity-cli-loop/issues/2298)) ([e5b4b8e](https://github.com/hatayama/unity-cli-loop/commit/e5b4b8e4719798fec9f3b057173d3dc733028f17))
* note when a patched method is reachable only from one-shot lifecycle callers ([#2403](https://github.com/hatayama/unity-cli-loop/issues/2403)) ([d5e0069](https://github.com/hatayama/unity-cli-loop/commit/d5e0069d97996421290757d28fff6be5030651cd))
* remap --line into the named method's compiled span when resolution fails ([#2378](https://github.com/hatayama/unity-cli-loop/issues/2378)) ([e3b0a8b](https://github.com/hatayama/unity-cli-loop/commit/e3b0a8bcef581d9c9978051f4815e9441014136a))
* report method entry counts for expired pause points ([#2402](https://github.com/hatayama/unity-cli-loop/issues/2402)) ([d1e3c21](https://github.com/hatayama/unity-cli-loop/commit/d1e3c21fce43d989fdb99f7fd58c5e713abeefcd))
* report patches discarded by the Play-entry domain reload in hot-reload status ([#2374](https://github.com/hatayama/unity-cli-loop/issues/2374)) ([8e51087](https://github.com/hatayama/unity-cli-loop/commit/8e51087005167cf883b389c12f67f1c55df5aa8a))
* report the line resolution basis in enable-pause-point responses ([#2409](https://github.com/hatayama/unity-cli-loop/issues/2409)) ([ea30b1e](https://github.com/hatayama/unity-cli-loop/commit/ea30b1e2bbfcaf03163e6f5a83716c9786d7429a))
* report why play mode stopped in control-play-mode responses ([#2303](https://github.com/hatayama/unity-cli-loop/issues/2303)) ([2beb725](https://github.com/hatayama/unity-cli-loop/commit/2beb72591d35a9c0c7ae9ca7b628acaa02f56aa5))
* return opted-in partial results when dynamic code throws ([#2408](https://github.com/hatayama/unity-cli-loop/issues/2408)) ([24a0e9a](https://github.com/hatayama/unity-cli-loop/commit/24a0e9a737382188971596cd1c9e2054255d76ba))
* state when the resolved line text matches the edited file in hot-reload pause-point warnings ([#2335](https://github.com/hatayama/unity-cli-loop/issues/2335)) ([aa00fe6](https://github.com/hatayama/unity-cli-loop/commit/aa00fe680ca14db1148b9bcfb0a7ecc945533af4))
* suggest candidate compiled lines when an enable line drifts from the edited file ([0542971](https://github.com/hatayama/unity-cli-loop/commit/0542971c90c0ca583e3e3c976ddfa9d5f5689e4c))
* warn about const drift in sibling files of hot-reloaded assemblies ([#2297](https://github.com/hatayama/unity-cli-loop/issues/2297)) ([51d2cdf](https://github.com/hatayama/unity-cli-loop/commit/51d2cdf4e48bb2eca55c115258cc2f349769385b))
* warn at enable time when a pause point resolves into a per-frame Unity message ([b25e0f2](https://github.com/hatayama/unity-cli-loop/commit/b25e0f2f1faf51ff85ce3ee302155c6595b08a50))
* warn at enable time when a trace marker sits in a per-frame Unity message ([a9c6679](https://github.com/hatayama/unity-cli-loop/commit/a9c667908208b1ecae0f99581121cc3be7c17739))
* warn in the compile response when the compile stops an active Play session ([#2372](https://github.com/hatayama/unity-cli-loop/issues/2372)) ([5b8d65e](https://github.com/hatayama/unity-cli-loop/commit/5b8d65eb4852b7368678f616ce2c3276c0eef66b))
* warn when a window screenshot is captured during Play Mode ([#2312](https://github.com/hatayama/unity-cli-loop/issues/2312)) ([cd5dbb9](https://github.com/hatayama/unity-cli-loop/commit/cd5dbb944b0b14b20c1c41fe455afe89b1b7450a))
* warn when hot-reload leaves unpatched-method line numbers shifted from compiled source ([#2313](https://github.com/hatayama/unity-cli-loop/issues/2313)) ([b7267be](https://github.com/hatayama/unity-cli-loop/commit/b7267be9e3bcec09fa9399cb1835e0686101bed9))
* warn when the Unity Editor is unfocused in simulate-keyboard, execute-dynamic-code, and control-play-mode responses ([542c20a](https://github.com/hatayama/unity-cli-loop/commit/542c20add69808063b1e2918011550f822295fd1))


### Bug Fixes

* align clear-pause-point messages with ClearedCount for auto-disarmed and expired markers ([319159b](https://github.com/hatayama/unity-cli-loop/commit/319159bb6cffef137eef8c91eb97435a84b1fff2))
* align pause-point truncation aggregates with per-variable clipping ([#2376](https://github.com/hatayama/unity-cli-loop/issues/2376)) ([ea066fb](https://github.com/hatayama/unity-cli-loop/commit/ea066fb71e6a88fef1b50c81f71bae12d4d0461d))
* Annotated screenshots keep visible clickable UI and matching click coordinates ([#2225](https://github.com/hatayama/unity-cli-loop/issues/2225)) ([3568105](https://github.com/hatayama/unity-cli-loop/commit/3568105cd7a83e7f3ce55eec7e1d533e5bd82dd4))
* append edited-line candidates to pause-point resolve failures under hot reload ([#2289](https://github.com/hatayama/unity-cli-loop/issues/2289)) ([4df267f](https://github.com/hatayama/unity-cli-loop/commit/4df267f6bd48cdee01b7f2d29843bdbf4b05d196))
* apply hot-reload files all-or-nothing when shim compilation fails ([#2386](https://github.com/hatayama/unity-cli-loop/issues/2386)) ([ad7f116](https://github.com/hatayama/unity-cli-loop/commit/ad7f1169025c7f2ac3898264275b60b2b41b411a))
* attribute auto-injected using directives to their triggering identifiers ([#2326](https://github.com/hatayama/unity-cli-loop/issues/2326)) ([3b6d904](https://github.com/hatayama/unity-cli-loop/commit/3b6d90483adee440585f2ec02e8bc1736e0778cc))
* capture pause-point variables at the resolved line on hot-reload patched methods ([#2393](https://github.com/hatayama/unity-cli-loop/issues/2393)) ([1bded94](https://github.com/hatayama/unity-cli-loop/commit/1bded94a7a29acc732b687f6925924ee9366a564))
* disclose line snapping and blank edited lines in pause-point drift warnings ([#2283](https://github.com/hatayama/unity-cli-loop/issues/2283)) ([57dbebc](https://github.com/hatayama/unity-cli-loop/commit/57dbebc68bf7e149bc5cf00b09e25d9d45037677))
* explain pause-point truncation flags filtered by captured-variable names ([#2290](https://github.com/hatayama/unity-cli-loop/issues/2290)) ([f15ac70](https://github.com/hatayama/unity-cli-loop/commit/f15ac70251f9337973be5c2d25991e400e0865e7))
* guide hot-reload failures on uncompiled or unimported assemblies to compile ([#2291](https://github.com/hatayama/unity-cli-loop/issues/2291)) ([7cf203d](https://github.com/hatayama/unity-cli-loop/commit/7cf203d87c3dfc89d36ce703cdb7e92223feb620))
* harden pause-point caller-frame path and array normalization ([3e86a46](https://github.com/hatayama/unity-cli-loop/commit/3e86a46437353a66c0324d966f2e5140fed1f36f))
* keep hot-reload-patched callers visible in pause-point caller frames ([#2277](https://github.com/hatayama/unity-cli-loop/issues/2277)) ([a9dd11b](https://github.com/hatayama/unity-cli-loop/commit/a9dd11b5a257f8c55774c5eb819f80b2d487a665))
* make control-play-mode report an already-running Play session as a no-op ([#2375](https://github.com/hatayama/unity-cli-loop/issues/2375)) ([5040e1f](https://github.com/hatayama/unity-cli-loop/commit/5040e1f2148d9f7862cc86db153c2863bab27693))
* map this-qualified added-field reads to the instance parameter in hot reload shims ([5730ccd](https://github.com/hatayama/unity-cli-loop/commit/5730ccd885a94c98c7cfc22211538c4d7b531449))
* name the --files option in the hot-reload missing-files validation message ([d21e473](https://github.com/hatayama/unity-cli-loop/commit/d21e473b062765d9896d3ad13a9a62ca67cd3d5a))
* name the exit command in the EditMode-during-play test failure message ([#2317](https://github.com/hatayama/unity-cli-loop/issues/2317)) ([df42b1a](https://github.com/hatayama/unity-cli-loop/commit/df42b1a413e3e9a8cd0300cbbdd35c1ca0708d13))
* name the missing test-assembly cause in the no-tests-found explanation ([#2318](https://github.com/hatayama/unity-cli-loop/issues/2318)) ([263fbb9](https://github.com/hatayama/unity-cli-loop/commit/263fbb9a3f5c5158aeed14e29d1e74c4cb5ff40a))
* name the unpatched resolved method in the pause-point compiled-line-map warning ([#2325](https://github.com/hatayama/unity-cli-loop/issues/2325)) ([9210075](https://github.com/hatayama/unity-cli-loop/commit/92100759907ff0e32974bbd0da2036af6b128c69))
* omit null simulate-keyboard fields and surface pause-point reading notes before captured variables ([#2347](https://github.com/hatayama/unity-cli-loop/issues/2347)) ([d3cfee4](https://github.com/hatayama/unity-cli-loop/commit/d3cfee45961b8128cf3ac2281f66f3005a7b7aba))
* Pause points on multi-line statements now return the full source text ([39ed6ee](https://github.com/hatayama/unity-cli-loop/commit/39ed6ee73d872bf417de1e4e755a559894667153))
* pause-point timeout now explains a rejected trigger instead of blaming a missed line ([#2395](https://github.com/hatayama/unity-cli-loop/issues/2395)) ([8a5f1c9](https://github.com/hatayama/unity-cli-loop/commit/8a5f1c91be6b2b7f3acd43bbfbb2009d9370078e))
* Rendering screenshots keep correct brightness in Linear color space ([#2210](https://github.com/hatayama/unity-cli-loop/issues/2210)) ([89eddd7](https://github.com/hatayama/unity-cli-loop/commit/89eddd7a40be8766ad640931a0e17d98ce56c9e8))
* report a fully passing test suite with skipped tests as passed ([#2420](https://github.com/hatayama/unity-cli-loop/issues/2420)) ([faf00ee](https://github.com/hatayama/unity-cli-loop/commit/faf00eeaaf985869a6144ea00675f95e8ac35709))
* report actual device key state in simulate-keyboard release responses ([#2292](https://github.com/hatayama/unity-cli-loop/issues/2292)) ([9bdde06](https://github.com/hatayama/unity-cli-loop/commit/9bdde06d692ed850a8ead4466eb6cd9e3dd05b92))
* set the not-instrumented Reason on hot-reload status Added rows ([#2286](https://github.com/hatayama/unity-cli-loop/issues/2286)) ([27eea1c](https://github.com/hatayama/unity-cli-loop/commit/27eea1c53ddf6bf24d2dc0b591904a3814d747eb))
* sync stale player-view key latches after simulate-keyboard releases ([#2296](https://github.com/hatayama/unity-cli-loop/issues/2296)) ([eb502af](https://github.com/hatayama/unity-cli-loop/commit/eb502afbe0a1b3e410290a60d5a2936c336b7f0f))
* validate hot-reload entries before mutating patch state ([#2387](https://github.com/hatayama/unity-cli-loop/issues/2387)) ([fdfc42b](https://github.com/hatayama/unity-cli-loop/commit/fdfc42bbb6dea5bc4de95f369087ce89ba8ae2de))
* warn on hot-reloaded new consts and disclose that patched bodies keep compiled const values ([#2345](https://github.com/hatayama/unity-cli-loop/issues/2345)) ([c7bb69f](https://github.com/hatayama/unity-cli-loop/commit/c7bb69f886ff1721c299e7aa88f61f33470aba10))
* warn that an asmdef cannot reference Assembly-CSharp in the no-tests-found explanation ([#2319](https://github.com/hatayama/unity-cli-loop/issues/2319)) ([ef737ee](https://github.com/hatayama/unity-cli-loop/commit/ef737ee782ae1e4a716284a18d26dc9011e61396))

## [3.0.0-beta.74](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.73...v3.0.0-beta.74) (2026-08-16)


### Bug Fixes

* Unity no longer installs a duplicate CLI over a Homebrew-managed uloop ([#2196](https://github.com/hatayama/unity-cli-loop/issues/2196)) ([0a2b5fc](https://github.com/hatayama/unity-cli-loop/commit/0a2b5fc33a02da5042d816472316376b800c8f02))

## [3.0.0-beta.73](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.71...v3.0.0-beta.73) (2026-08-11)


### Bug Fixes

* report the full error count in diagnostics summaries ([#2134](https://github.com/hatayama/unity-cli-loop/issues/2134)) ([12694df](https://github.com/hatayama/unity-cli-loop/commit/12694dff3c63de6e483c276d34900987b63a36bc))
* Stop screenshot rendering mode from returning all-black PNGs ([#2107](https://github.com/hatayama/unity-cli-loop/issues/2107)) ([ac4cf0a](https://github.com/hatayama/unity-cli-loop/commit/ac4cf0a103f346ccf047c40228aefaec36882184))

## [3.0.0-beta.71](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.70...v3.0.0-beta.71) (2026-07-29)


### Features

* check 3D physics hits with simulate-mouse-input --dry-run ([#2072](https://github.com/hatayama/unity-cli-loop/issues/2072)) ([24225f6](https://github.com/hatayama/unity-cli-loop/commit/24225f65af305fdb486ac80b36d3c0d01bb30d01))

## [3.0.0-beta.70](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.69...v3.0.0-beta.70) (2026-07-29)


### Bug Fixes

* reference System.Security.Cryptography.Primitives when building the Roslyn worker ([8bb1f28](https://github.com/hatayama/unity-cli-loop/commit/8bb1f287346569b05b43a27952c09d17679c1de7))

## [3.0.0-beta.69](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.68...v3.0.0-beta.69) (2026-07-29)


### Features

* address pause point round 13-14 leftover improvements ([#2065](https://github.com/hatayama/unity-cli-loop/issues/2065)) ([ce21b4f](https://github.com/hatayama/unity-cli-loop/commit/ce21b4f5d1d3693cb9837288da15f4b43102fabe))

## [3.0.0-beta.68](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.67...v3.0.0-beta.68) (2026-07-29)


### Features

* add ErrorCode and RecommendedNextAction to pause point failure responses ([#2048](https://github.com/hatayama/unity-cli-loop/issues/2048)) ([5ab8f71](https://github.com/hatayama/unity-cli-loop/commit/5ab8f712fa6cfcd5489fee8f3afd75b2e930d159))
* address pause point round 13-14 verification feedback ([#2059](https://github.com/hatayama/unity-cli-loop/issues/2059)) ([62db173](https://github.com/hatayama/unity-cli-loop/commit/62db17327b467ab44250d1ca59f8b136129251ae))

## [3.0.0-beta.67](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.66...v3.0.0-beta.67) (2026-07-28)


### Features

* configurable compile wait timeout and working timeout recovery ([#2036](https://github.com/hatayama/unity-cli-loop/issues/2036)) ([fc867c3](https://github.com/hatayama/unity-cli-loop/commit/fc867c3914f979dbc8f31f26be4c5753f66e1c36))

## [3.0.0-beta.66](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.65...v3.0.0-beta.66) (2026-07-27)


### Bug Fixes

* Background Unity editors no longer pop over other windows and keep serving commands ([#2029](https://github.com/hatayama/unity-cli-loop/issues/2029)) ([55d7c37](https://github.com/hatayama/unity-cli-loop/commit/55d7c3732b66f6d55a15163cea1916719a1a1459))

## [3.0.0-beta.65](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.64...v3.0.0-beta.65) (2026-07-27)


### Features

* Improve uloop CLI discoverability after E2E verification rounds ([#2023](https://github.com/hatayama/unity-cli-loop/issues/2023)) ([fcad6e7](https://github.com/hatayama/unity-cli-loop/commit/fcad6e7e7ff279ea160828caa938f9105d4a6c30))


### Bug Fixes

* Apply pause-point round 11 verification feedback ([#1985](https://github.com/hatayama/unity-cli-loop/issues/1985)) ([43c4c67](https://github.com/hatayama/unity-cli-loop/commit/43c4c67e06bc3da93726ed728c9d3a0c4d21e167))

## [3.0.0-beta.64](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.63...v3.0.0-beta.64) (2026-07-24)


### Features

* Unify skills setup UI into a shared panel for settings and setup wizard ([#1982](https://github.com/hatayama/unity-cli-loop/issues/1982)) ([eeb7aaa](https://github.com/hatayama/unity-cli-loop/commit/eeb7aaac66d881fc8573ff83a1f784926bb20711))


### Bug Fixes

* Compress redundant prose in distributed skills ([#1978](https://github.com/hatayama/unity-cli-loop/issues/1978)) ([3b242a3](https://github.com/hatayama/unity-cli-loop/commit/3b242a33f6a3fc929f4a3ec62b1061115e1860f7))
* Improve skills setup panel empty state and refresh scoping ([#1983](https://github.com/hatayama/unity-cli-loop/issues/1983)) ([caeb079](https://github.com/hatayama/unity-cli-loop/commit/caeb0799d78331162e1cae5c0572c8fc2ed6aa81))
* Tighten v3 migration skill guidance and align wizard prompt ([#1981](https://github.com/hatayama/unity-cli-loop/issues/1981)) ([7c8a4a2](https://github.com/hatayama/unity-cli-loop/commit/7c8a4a20a7cda853a9ddfdf966fa24c4ccfc5609))

## [3.0.0-beta.63](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.62...v3.0.0-beta.63) (2026-07-24)


### Features

* pause-point round 10 feedback improvements ([8b66c6a](https://github.com/hatayama/unity-cli-loop/commit/8b66c6a7e7066e82820b144b85a9b2d89ff071ed))
* pause-point round 9 feedback improvements ([#1967](https://github.com/hatayama/unity-cli-loop/issues/1967)) ([1ea3696](https://github.com/hatayama/unity-cli-loop/commit/1ea369605c05836485ba95c690029af74914dec7))


### Bug Fixes

* Windows CLI install robustness and uninstall message wording ([#1970](https://github.com/hatayama/unity-cli-loop/issues/1970)) ([40a12ad](https://github.com/hatayama/unity-cli-loop/commit/40a12add4b445293ee7a4820ae26c860068a2dac))

## [3.0.0-beta.62](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.61...v3.0.0-beta.62) (2026-07-23)


### Features

* keep editor ticking while unfocused via scoped SignalTick pump ([#1963](https://github.com/hatayama/unity-cli-loop/issues/1963)) ([64bef8a](https://github.com/hatayama/unity-cli-loop/commit/64bef8a13aad5a1b23c652df556cf799239d24ef))
* Show live progress feedback while installing the CLI ([#1959](https://github.com/hatayama/unity-cli-loop/issues/1959)) ([06ae9f3](https://github.com/hatayama/unity-cli-loop/commit/06ae9f3ec8c4a7428c1681cfd8585a34ff4d08d8))


### Bug Fixes

* Restore green EditMode suite for schema and startup-hook guards ([#1962](https://github.com/hatayama/unity-cli-loop/issues/1962)) ([3a8817e](https://github.com/hatayama/unity-cli-loop/commit/3a8817ede32b2725b32595e8a88971fbdbf8da07))

## [3.0.0-beta.61](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.60...v3.0.0-beta.61) (2026-07-23)


### Bug Fixes

* Migration wizard now opens reliably right after a compile-error restart ([#1955](https://github.com/hatayama/unity-cli-loop/issues/1955)) ([f3feb18](https://github.com/hatayama/unity-cli-loop/commit/f3feb188e908616afffcb6f2385e49a5cfb3f5af))

## [3.0.0-beta.60](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.59...v3.0.0-beta.60) (2026-07-22)


### Features

* Round-8 pause-point usability improvements ([#1944](https://github.com/hatayama/unity-cli-loop/issues/1944)) ([1940cca](https://github.com/hatayama/unity-cli-loop/commit/1940cca1dea33377300cb06a13cb65ba9be85db9))


### Bug Fixes

* Custom-tool migration removes a Success property that hides the base response's Success ([#1932](https://github.com/hatayama/unity-cli-loop/issues/1932)) ([25bf0a8](https://github.com/hatayama/unity-cli-loop/commit/25bf0a8616110b99db6a3cbe46fb48e89649bb72))
* Show the migration wizard window immediately during auto-scan ([#1931](https://github.com/hatayama/unity-cli-loop/issues/1931)) ([e403509](https://github.com/hatayama/unity-cli-loop/commit/e4035090a43cf8cd79449bc372ae5a4453458112))

## [3.0.0-beta.59](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.58...v3.0.0-beta.59) (2026-07-21)


### Features

* Round-7 pause-point usability improvements ([#1926](https://github.com/hatayama/unity-cli-loop/issues/1926)) ([178f0b5](https://github.com/hatayama/unity-cli-loop/commit/178f0b5e7129ef9f7a7155752c97f564b74b9b6a))


### Bug Fixes

* Make the migration wizard window resizable, scrollable, and its scan result concise ([#1929](https://github.com/hatayama/unity-cli-loop/issues/1929)) ([718c989](https://github.com/hatayama/unity-cli-loop/commit/718c9897e759fcb4203dbb76633996e85ad89401))
* Speed up V3 custom tool migration auto-scan and show progress feedback ([#1923](https://github.com/hatayama/unity-cli-loop/issues/1923)) ([1852c43](https://github.com/hatayama/unity-cli-loop/commit/1852c436db5f0122bb508afa9970414d5f91f08d))

## [3.0.0-beta.58](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.57...v3.0.0-beta.58) (2026-07-21)


### Features

* Round-4 pause-point usability and diagnostics improvements ([#1897](https://github.com/hatayama/unity-cli-loop/issues/1897)) ([9b02fb5](https://github.com/hatayama/unity-cli-loop/commit/9b02fb564cbec25d339cc7d968cf94f6f7cb25d4))
* Round-5 pause-point diagnostics and observability improvements ([#1908](https://github.com/hatayama/unity-cli-loop/issues/1908)) ([958d85d](https://github.com/hatayama/unity-cli-loop/commit/958d85d9af0aba3ddbb57cf191574eeffe07449c))
* Round-6 pause-point usability improvements ([#1914](https://github.com/hatayama/unity-cli-loop/issues/1914)) ([f8f5018](https://github.com/hatayama/unity-cli-loop/commit/f8f501872a1b47699717eb150168c254cae6fec4))

## [3.0.0-beta.57](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.56...v3.0.0-beta.57) (2026-07-20)


### Bug Fixes

* Correct dispatcher version series back to the 3.0.0-beta line ([#1888](https://github.com/hatayama/unity-cli-loop/issues/1888)) ([ddaa473](https://github.com/hatayama/unity-cli-loop/commit/ddaa4731d90f61f4f277b0928c3afeaa85aad482))
* Round-3 pause-point/dynamic-code usability and reliability fixes ([#1884](https://github.com/hatayama/unity-cli-loop/issues/1884)) ([f1de07e](https://github.com/hatayama/unity-cli-loop/commit/f1de07e8030eca5e70de418cf22e4a597d5a0e06))

## [3.0.0-beta.56](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.55...v3.0.0-beta.56) (2026-07-20)


### Features

* Custom-type pause-point variables now preview as JSON instead of just a type name ([#1866](https://github.com/hatayama/unity-cli-loop/issues/1866)) ([357f879](https://github.com/hatayama/unity-cli-loop/commit/357f879b930dcee399e65e979b2ac9009b7854ed))
* find-game-objects now hints at Contains/Regex when Exact matching finds nothing ([#1868](https://github.com/hatayama/unity-cli-loop/issues/1868)) ([a6ae04d](https://github.com/hatayama/unity-cli-loop/commit/a6ae04d37a6df4ed6fdb9bbd5b18d58e43282daa))


### Bug Fixes

* Document reflection-based state recovery and pause-point capture edge cases ([#1874](https://github.com/hatayama/unity-cli-loop/issues/1874)) ([af50cf4](https://github.com/hatayama/unity-cli-loop/commit/af50cf4b45e85e7a7f4baa0f14814d80df5a0a5a))
* Dynamic code execution no longer reports a false failure right after a pause point ([#1864](https://github.com/hatayama/unity-cli-loop/issues/1864)) ([9610135](https://github.com/hatayama/unity-cli-loop/commit/9610135222b92d0bca34a4c4611832e3d0c97ac5))
* Pause points no longer expire before await-pause-point can observe them ([#1873](https://github.com/hatayama/unity-cli-loop/issues/1873)) ([00a166b](https://github.com/hatayama/unity-cli-loop/commit/00a166b2f267317813875b710dd1d75f2e6d5602))
* Simulate tools now say which pause point is blocking them instead of a generic paused error ([#1865](https://github.com/hatayama/unity-cli-loop/issues/1865)) ([fad146a](https://github.com/hatayama/unity-cli-loop/commit/fad146ae64a02c0a125db7881a6aa67ec671155a))
* Slim down and deduplicate agent skill files, add repository map ([#1876](https://github.com/hatayama/unity-cli-loop/issues/1876)) ([6bf4f76](https://github.com/hatayama/unity-cli-loop/commit/6bf4f769ac1fe6de186bcbdd50cbe6c93d35b45a))

## [3.0.0-beta.55](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.54...v3.0.0-beta.55) (2026-07-20)


### Bug Fixes

* Installed CLI now self-updates to a dispatcher release with V2 project support ([#1859](https://github.com/hatayama/unity-cli-loop/issues/1859)) ([985d3fe](https://github.com/hatayama/unity-cli-loop/commit/985d3fe03f1e57a5f2d74ef08336f11417a181bf))

## [3.0.0-beta.54](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.53...v3.0.0-beta.54) (2026-07-19)


### Bug Fixes

* Pause points and watch expressions no longer leave silent gaps in debugging feedback ([#1854](https://github.com/hatayama/unity-cli-loop/issues/1854)) ([77658f8](https://github.com/hatayama/unity-cli-loop/commit/77658f89efb4a302058d4f546f39839a092e223e))
* pause-pointの応答から重複情報を削減し、変数値だけを後から選んで取得できるように改善 ([#1857](https://github.com/hatayama/unity-cli-loop/issues/1857)) ([d507274](https://github.com/hatayama/unity-cli-loop/commit/d507274f14f61236aee30c3886139aa48c1a46d1))

## [3.0.0-beta.53](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.52...v3.0.0-beta.53) (2026-07-19)


### Bug Fixes

* Improve compile and pause-point skill guidance for AI agents ([#1836](https://github.com/hatayama/unity-cli-loop/issues/1836)) ([c7c650e](https://github.com/hatayama/unity-cli-loop/commit/c7c650eceaacb0d0e32d6c1208224c205d1e1210))
* Keep the Setup Wizard skill target dropdown available ([#1842](https://github.com/hatayama/unity-cli-loop/issues/1842)) ([2d73535](https://github.com/hatayama/unity-cli-loop/commit/2d735357b3e378947b98aa3d4eea02f2e3b0f60a))
* resolve macOS E2E failures ([#1834](https://github.com/hatayama/unity-cli-loop/issues/1834)) ([6d498b4](https://github.com/hatayama/unity-cli-loop/commit/6d498b490265f986c7250e96ef0a19bc50a16f78))
* Setup falls back to skill target selection when folders are missing ([#1839](https://github.com/hatayama/unity-cli-loop/issues/1839)) ([7deb9d2](https://github.com/hatayama/unity-cli-loop/commit/7deb9d2412b982e02fe0fc8ea57f8f261e4ef1dd))
* suppress expected launch-time worker errors ([#1837](https://github.com/hatayama/unity-cli-loop/issues/1837)) ([0be8528](https://github.com/hatayama/unity-cli-loop/commit/0be8528a6c786f699b1fed073437f880bda53c75))

## [3.0.0-beta.52](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.51...v3.0.0-beta.52) (2026-07-18)


### Bug Fixes

* align tool exit codes with response success ([#1824](https://github.com/hatayama/unity-cli-loop/issues/1824)) ([1cc123b](https://github.com/hatayama/unity-cli-loop/commit/1cc123b8d450b137ef489d55af0d13f9f587c16f))

## [3.0.0-beta.51](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.50...v3.0.0-beta.51) (2026-07-17)


### Bug Fixes

* make Windows v3 workflows reliable ([#1818](https://github.com/hatayama/unity-cli-loop/issues/1818)) ([21eae0a](https://github.com/hatayama/unity-cli-loop/commit/21eae0a96af05355cbf57eb3ab98dd7388fc7b2a))

## [3.0.0-beta.50](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.49...v3.0.0-beta.50) (2026-07-15)


### Features

* add pause point capture modes and history ([#1729](https://github.com/hatayama/unity-cli-loop/issues/1729)) ([0b5e72e](https://github.com/hatayama/unity-cli-loop/commit/0b5e72e788a6f032001ee3670c117d8034089234))
* add pause-point watch expressions ([#1733](https://github.com/hatayama/unity-cli-loop/issues/1733)) ([875835f](https://github.com/hatayama/unity-cli-loop/commit/875835fc71deb70ccdc0bea0d67582a0d42a2f80))
* Cap .uloop/outputs folders at 20 files automatically ([#1772](https://github.com/hatayama/unity-cli-loop/issues/1772)) ([8d67dae](https://github.com/hatayama/unity-cli-loop/commit/8d67daec5b8ec48ef43ff31bf40e094226ffe438))
* Improve CLI guidance for tool enums, busy errors, and dynamic-code diagnostics ([7318b9d](https://github.com/hatayama/unity-cli-loop/commit/7318b9d1dcead7b52241e88adab7538b47a5f95a))
* Improve pause point observability with cleared reasons, collection previews, and raw capture ([03c656b](https://github.com/hatayama/unity-cli-loop/commit/03c656b8734de3d87a32dc7e7f90fea61031eeaf))
* Pause point wait command is now await-pause-point ([#1698](https://github.com/hatayama/unity-cli-loop/issues/1698)) ([f1d0a9d](https://github.com/hatayama/unity-cli-loop/commit/f1d0a9d1c6c72a8699a2468e68a05262a50642dc))
* Pause-point snapshots now identify which instance was hit ([#1737](https://github.com/hatayama/unity-cli-loop/issues/1737)) ([a086ac9](https://github.com/hatayama/unity-cli-loop/commit/a086ac9f192dcc2e7c087c6f475f42b0962052e5))
* Prompt to remove the temporary V3 migration skill after docs are migrated ([#1711](https://github.com/hatayama/unity-cli-loop/issues/1711)) ([a6eff6e](https://github.com/hatayama/unity-cli-loop/commit/a6eff6e889a9d980040a1a1901b5e2390bfe0214))


### Bug Fixes

* captured variables stay readable after re-enabling a pause point while paused ([#1734](https://github.com/hatayama/unity-cli-loop/issues/1734)) ([4e63cc5](https://github.com/hatayama/unity-cli-loop/commit/4e63cc5c56ba2b9257ac334ef2fa0a41c0384205))
* compile-consistency — external scene hold, compile wait/TTL align, API Update guidance ([#1760](https://github.com/hatayama/unity-cli-loop/issues/1760)) ([247cb0c](https://github.com/hatayama/unity-cli-loop/commit/247cb0c62a6a87fd56dba0126334fb5061d4d081))
* Device Simulator support for screenshot and mouse flow ([#1769](https://github.com/hatayama/unity-cli-loop/issues/1769)) ([0af2840](https://github.com/hatayama/unity-cli-loop/commit/0af28403ad56394779d4719c7b1b241d328cd00c))
* dynamic-code cancel and Editor shutdown no longer hang on stuck work ([#1753](https://github.com/hatayama/unity-cli-loop/issues/1753)) ([bc1233a](https://github.com/hatayama/unity-cli-loop/commit/bc1233acd79449a1020821b021f85b5cb68b0763))
* Harden CLI distribution and Unity IPC security ([#1794](https://github.com/hatayama/unity-cli-loop/issues/1794)) ([b5ca16b](https://github.com/hatayama/unity-cli-loop/commit/b5ca16b34fc8359466183c0cac30f2d77e862212))
* harden execute-dynamic-code against reload busy sticks and worker lifecycle races ([#1765](https://github.com/hatayama/unity-cli-loop/issues/1765)) ([625282d](https://github.com/hatayama/unity-cli-loop/commit/625282d8bc7dc31aef2751dc7a7fb1e651cfada3))
* Harden IPC contracts, empty RPC errors, and Settings async UI ([#1778](https://github.com/hatayama/unity-cli-loop/issues/1778)) ([0dffc75](https://github.com/hatayama/unity-cli-loop/commit/0dffc753bec575a29252430a59540ad3e0812848))
* Harden V2-to-V3 third-party migration for safe apply and reliable scans ([#1710](https://github.com/hatayama/unity-cli-loop/issues/1710)) ([b4fbb0d](https://github.com/hatayama/unity-cli-loop/commit/b4fbb0db6b8837e4036637e11684bc08da427935))
* Improve CLI PlayMode reliability for background input simulation ([#1714](https://github.com/hatayama/unity-cli-loop/issues/1714)) ([8845709](https://github.com/hatayama/unity-cli-loop/commit/8845709d3f70af6fc50ae98501b184f659ef5a33))
* pause-point disconnect no longer leaves Play Mode stuck; quiet-save before CLI Play ([#1756](https://github.com/hatayama/unity-cli-loop/issues/1756)) ([3b17b68](https://github.com/hatayama/unity-cli-loop/commit/3b17b68ebc485d7b700ef7e10837fc5a258021cc))
* run-tests hangs no longer hold the tool slot for up to 30 minutes ([#1742](https://github.com/hatayama/unity-cli-loop/issues/1742)) ([efa4898](https://github.com/hatayama/unity-cli-loop/commit/efa48982e37e39dd4d6b6459d2616cefb04eb81a))
* run-tests timeout can cancel in-flight Test Runner jobs ([#1743](https://github.com/hatayama/unity-cli-loop/issues/1743)) ([b348ad5](https://github.com/hatayama/unity-cli-loop/commit/b348ad562dc1d9be0cdd44cd5c18773e5ccee2ab))
* Settings no longer shows watch tools as separate toggles ([#1789](https://github.com/hatayama/unity-cli-loop/issues/1789)) ([dad66b7](https://github.com/hatayama/unity-cli-loop/commit/dad66b7c08c3f0b1e9eaa87e78e2d32eca7f2072))
* Tool Settings pause-point toggle now gates every pause point command ([#1700](https://github.com/hatayama/unity-cli-loop/issues/1700)) ([8785326](https://github.com/hatayama/unity-cli-loop/commit/8785326661d899751b8ba4ba4d20aebac2b78cc8))

## [3.0.0-beta.49](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.48...v3.0.0-beta.49) (2026-07-11)


### Features

* Add a raycast tool for checking what a Game View coordinate hits in 3D physics ([#1659](https://github.com/hatayama/unity-cli-loop/issues/1659)) ([5352e00](https://github.com/hatayama/unity-cli-loop/commit/5352e005c0dcfec0081a4610f481d41c668b5057))
* Capture and format pause-point variables (locals, parameters, instance fields, UnityEngine.Object) ([#1682](https://github.com/hatayama/unity-cli-loop/issues/1682)) ([3818f79](https://github.com/hatayama/unity-cli-loop/commit/3818f799b8b59b20f02aae064639cb424c2a3dbd))
* Enable pause points by source file and line ([#1684](https://github.com/hatayama/unity-cli-loop/issues/1684)) ([272edb3](https://github.com/hatayama/unity-cli-loop/commit/272edb3d665bc54bfe15e84a1d71b36d9cd20c7c))
* **package:** Inject capture calls at source lines with Harmony ([#1683](https://github.com/hatayama/unity-cli-loop/issues/1683)) ([0159711](https://github.com/hatayama/unity-cli-loop/commit/01597115e943ad019a46702c83f0e0c34fd99874))
* **package:** Resolve source file and line to patch locations via portable PDBs ([#1681](https://github.com/hatayama/unity-cli-loop/issues/1681)) ([2cf5fe2](https://github.com/hatayama/unity-cli-loop/commit/2cf5fe285006a336dc0aeb7977ae3ce7d668553a))
* Raycast annotation now labels every UI-split closed region separately ([#1667](https://github.com/hatayama/unity-cli-loop/issues/1667)) ([1444de6](https://github.com/hatayama/unity-cli-loop/commit/1444de61018b361454b43f39445e75caf232a617))
* Screenshot tool can now annotate 3D physics raycast candidates ([#1661](https://github.com/hatayama/unity-cli-loop/issues/1661)) ([c5d2fd0](https://github.com/hatayama/unity-cli-loop/commit/c5d2fd0dd1d30988299730f9074d3a797660717c))


### Bug Fixes

* Async setup and input cleanup carry cancellation tokens ([1a0ebe6](https://github.com/hatayama/unity-cli-loop/commit/1a0ebe63d484b04a483afb33dfc2317c9e899f01))
* CLI-only skills remain discoverable when project path casing differs ([#1616](https://github.com/hatayama/unity-cli-loop/issues/1616)) ([fcd6a20](https://github.com/hatayama/unity-cli-loop/commit/fcd6a20d3dcfcd614113f0f7060655c88fca686c))
* Dispatcher requires the project runner pin instead of parsing CliConstants ([#1501](https://github.com/hatayama/unity-cli-loop/issues/1501)) ([2012eb8](https://github.com/hatayama/unity-cli-loop/commit/2012eb882cf5bef0de72a49d2cda08f12586daf3))
* Domain reload waits complete during recovery ([e80b630](https://github.com/hatayama/unity-cli-loop/commit/e80b630d592279f3e2837ef1edeaf1065efe54f4))
* Duplicate skills now follow stable source priority ([#1614](https://github.com/hatayama/unity-cli-loop/issues/1614)) ([95270bb](https://github.com/hatayama/unity-cli-loop/commit/95270bb51990a6ad10e84e2b9941b884514b009c))
* Dynamic code snippets now recognize bare Object and Random calls consistently ([#1657](https://github.com/hatayama/unity-cli-loop/issues/1657)) ([ce5c364](https://github.com/hatayama/unity-cli-loop/commit/ce5c364996b19f02f393e110cb8e429247b3cd86))
* execute-dynamic-code no longer hides internal errors behind a generic failure message ([#1521](https://github.com/hatayama/unity-cli-loop/issues/1521)) ([138ad9e](https://github.com/hatayama/unity-cli-loop/commit/138ad9e55ad662d47e28fd291c9ac656299e1fac))
* Ignore malformed RPC capability metadata ([386f906](https://github.com/hatayama/unity-cli-loop/commit/386f906036bd17b9f2e3c324fc0ee2f75b4f86d0))
* Invalid tool parameters now return a readable error result instead of an RPC failure ([#1522](https://github.com/hatayama/unity-cli-loop/issues/1522)) ([2aff8bd](https://github.com/hatayama/unity-cli-loop/commit/2aff8bdac893bc234d812cfdc05cb40f7b99045d))
* Local skill packages no longer include stale cached skills ([#1615](https://github.com/hatayama/unity-cli-loop/issues/1615)) ([9388b91](https://github.com/hatayama/unity-cli-loop/commit/9388b91801ea4ed76aa5c1251861a0efb9210d6c))
* Mouse click and long-press coordinates now match the Game View's actual resolution ([#1662](https://github.com/hatayama/unity-cli-loop/issues/1662)) ([f6574dd](https://github.com/hatayama/unity-cli-loop/commit/f6574dddc3095acd588b4180956ea42de604a934))
* Native CLI setup avoids duplicate PATH entries ([#1621](https://github.com/hatayama/unity-cli-loop/issues/1621)) ([345c027](https://github.com/hatayama/unity-cli-loop/commit/345c027b4e1d851adb98f181a450fe9b2fc0b16d))
* **package:** Clear active pause points before running tests ([#1690](https://github.com/hatayama/unity-cli-loop/issues/1690)) ([018872f](https://github.com/hatayama/unity-cli-loop/commit/018872f690244df9cfcdf3e48c5c5d39a9ab9ae9))
* **package:** Reject PlayMode test runs while the Editor is paused ([#1687](https://github.com/hatayama/unity-cli-loop/issues/1687)) ([998ce19](https://github.com/hatayama/unity-cli-loop/commit/998ce198bb104b2ee3644b0ba61757677f26a07b))
* **package:** Stop tools from hanging when a pause point fires mid-command ([#1685](https://github.com/hatayama/unity-cli-loop/issues/1685)) ([442f9bf](https://github.com/hatayama/unity-cli-loop/commit/442f9bfddd9ae5a435baf57ab7d23d4e8cdd9963))
* **package:** Trim redundant generic content from tool skills ([#1691](https://github.com/hatayama/unity-cli-loop/issues/1691)) ([d2a178b](https://github.com/hatayama/unity-cli-loop/commit/d2a178b9e3681480c5ede81bb4e51c0a318aa1d4))
* **package:** Update stale pause point guidance in tool skills ([#1688](https://github.com/hatayama/unity-cli-loop/issues/1688)) ([ec3f545](https://github.com/hatayama/unity-cli-loop/commit/ec3f545314057455260773adb5ac9272db4895fc))
* Quoted skill metadata is recognized consistently ([#1613](https://github.com/hatayama/unity-cli-loop/issues/1613)) ([49f0302](https://github.com/hatayama/unity-cli-loop/commit/49f0302a0582587a791edaf075cd70487bcfa33d))
* Raycast grid annotation no longer misses rotated or split colliders ([#1666](https://github.com/hatayama/unity-cli-loop/issues/1666)) ([a92a8fa](https://github.com/hatayama/unity-cli-loop/commit/a92a8fae760cc70e42891d23df4567f96a2cbf5e))
* Read minimum version requirements from the project runner pin ([#1506](https://github.com/hatayama/unity-cli-loop/issues/1506)) ([18bf780](https://github.com/hatayama/unity-cli-loop/commit/18bf780dc31f6105902c383186e97c4aec7c8772))
* Recovery completion no longer surfaces as UI errors ([b095e5f](https://github.com/hatayama/unity-cli-loop/commit/b095e5f998579b4ea05161a5c918fe2ec1b4355d))
* Reject malformed dispatcher versions consistently ([0d0b3dc](https://github.com/hatayama/unity-cli-loop/commit/0d0b3dca7d69a99159c75d454e8994f04d063466))
* Remove the dispatcher contract integer generation ([#1504](https://github.com/hatayama/unity-cli-loop/issues/1504)) ([d2ddbce](https://github.com/hatayama/unity-cli-loop/commit/d2ddbce87d9bd68b53a1e202e9ce43996b61acf6))
* run-tests errors now show the original failure instead of a generic message ([#1520](https://github.com/hatayama/unity-cli-loop/issues/1520)) ([1257fcd](https://github.com/hatayama/unity-cli-loop/commit/1257fcd6ed0e075a13032c1c4328dd41cb0f2574))
* Server recovery now surfaces cleanup failures ([c41526c](https://github.com/hatayama/unity-cli-loop/commit/c41526c44b01d1e0b3f2bf4e10b50f83a0afd329))
* Shared compiler restarts no longer leak process handles ([#1630](https://github.com/hatayama/unity-cli-loop/issues/1630)) ([8f11be5](https://github.com/hatayama/unity-cli-loop/commit/8f11be5bf9ed1e792536293fc1b15b73024aff4d))
* Shared compiler shutdown no longer leaves worker processes running ([#1631](https://github.com/hatayama/unity-cli-loop/issues/1631)) ([9b2bf86](https://github.com/hatayama/unity-cli-loop/commit/9b2bf86a80a5aaa6da8269805075d37d035ac696))
* Shrink the project runner pin schema to two fields ([#1503](https://github.com/hatayama/unity-cli-loop/issues/1503)) ([adceaed](https://github.com/hatayama/unity-cli-loop/commit/adceaedd78a8b7f608f5c2179e1ee799fdecb136))
* Simulating UI input now fails clearly when PlayMode is paused ([#1519](https://github.com/hatayama/unity-cli-loop/issues/1519)) ([5b903ed](https://github.com/hatayama/unity-cli-loop/commit/5b903ed2560af9e12159c0ded1245b68e2978c95))
* Surface startup recovery failures when no server is restored ([d5e5d55](https://github.com/hatayama/unity-cli-loop/commit/d5e5d550595f2403ea830eded2cc4533abaadc84))
* UI drag simulation now keeps mouse position in sync during drags ([#1658](https://github.com/hatayama/unity-cli-loop/issues/1658)) ([effbd78](https://github.com/hatayama/unity-cli-loop/commit/effbd787c7114e784ceed3c27b0e0afb25728d5e))
* UTF-16BE skill files keep their byte order during setup ([#1618](https://github.com/hatayama/unity-cli-loop/issues/1618)) ([7b09e42](https://github.com/hatayama/unity-cli-loop/commit/7b09e42460e1b982aef489b8c0aa941fc51c044d))
* Verify installer script checksums before Unity Editor installs it ([#1668](https://github.com/hatayama/unity-cli-loop/issues/1668)) ([bf33af3](https://github.com/hatayama/unity-cli-loop/commit/bf33af3e6c533f20f2ecdc94fcaa95d6b056ff99))
* Worker compiler timeouts no longer block indefinitely ([#1628](https://github.com/hatayama/unity-cli-loop/issues/1628)) ([e1eb989](https://github.com/hatayama/unity-cli-loop/commit/e1eb9894a53edb5c3f47601f7bcf4ceadeb1a3b6))

## [3.0.0-beta.48](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.47...v3.0.0-beta.48) (2026-07-01)


### Features

* Unity launch now opens projects with compiler errors by default ([#1449](https://github.com/hatayama/unity-cli-loop/issues/1449)) ([990b046](https://github.com/hatayama/unity-cli-loop/commit/990b04636b3e836a9ed73b8c4746c2e395cb5f47))

## [3.0.0-beta.47](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.46...v3.0.0-beta.47) (2026-07-01)


### Bug Fixes

* Unity no longer pauses on external change dialogs after focus return ([#1447](https://github.com/hatayama/unity-cli-loop/issues/1447)) ([5972b81](https://github.com/hatayama/unity-cli-loop/commit/5972b81ac8437a3cb867202177598371df854c4d))

## [3.0.0-beta.46](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.45...v3.0.0-beta.46) (2026-06-30)


### Bug Fixes

* Release PRs explain release component roles ([#1437](https://github.com/hatayama/unity-cli-loop/issues/1437)) ([a2824fa](https://github.com/hatayama/unity-cli-loop/commit/a2824fafd88dc5b2e263f6cded15856fe61a31bd))
* Skill updates no longer show a completion dialog ([#1432](https://github.com/hatayama/unity-cli-loop/issues/1432)) ([b99fb41](https://github.com/hatayama/unity-cli-loop/commit/b99fb41c1d78512804a4b71fe98b6eedef8575a1))
* Windows update checks no longer interrupt routine commands ([#1434](https://github.com/hatayama/unity-cli-loop/issues/1434)) ([02ce6cc](https://github.com/hatayama/unity-cli-loop/commit/02ce6cc3dbeb92360ebcd5c5318eae6b9ca87c7c))

## [3.0.0-beta.45](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.44...v3.0.0-beta.45) (2026-06-29)


### Features

* Launch Unity with compiler errors or a chosen Editor version ([#1423](https://github.com/hatayama/unity-cli-loop/issues/1423)) ([5ce43fa](https://github.com/hatayama/unity-cli-loop/commit/5ce43fa5e5ad5d02a338fb315ecd575cefa77f3c))
* Project runner releases now use clearer names ([#1427](https://github.com/hatayama/unity-cli-loop/issues/1427)) ([c3e41ce](https://github.com/hatayama/unity-cli-loop/commit/c3e41ce55896ae63358c2cbbabff9e1a25921e44))

## [3.0.0-beta.44](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.43...v3.0.0-beta.44) (2026-06-28)


### Bug Fixes

* Setup now prompts when dispatcher requirements change ([#1420](https://github.com/hatayama/unity-cli-loop/issues/1420)) ([1870ac4](https://github.com/hatayama/unity-cli-loop/commit/1870ac445db47a431966d4fcdeb017629af0662b))

## [3.0.0-beta.43](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.42...v3.0.0-beta.43) (2026-06-27)


### Bug Fixes

* Dispatcher releases no longer look stable during v3 beta ([#1418](https://github.com/hatayama/unity-cli-loop/issues/1418)) ([bebb5cd](https://github.com/hatayama/unity-cli-loop/commit/bebb5cda7583a66969dcf4183316ec1d658014bd))
* First dispatcher commands now show CLI download status ([#1419](https://github.com/hatayama/unity-cli-loop/issues/1419)) ([722d799](https://github.com/hatayama/unity-cli-loop/commit/722d799ff12db5cdffea370939328c00a34aa461))
* Keep beta dispatcher releases out of Latest ([#1415](https://github.com/hatayama/unity-cli-loop/issues/1415)) ([a2df843](https://github.com/hatayama/unity-cli-loop/commit/a2df843f0106d14cc68b64419cf84861adca8f8c))
* Setup now shows CLI update prompts for outdated CLI installs ([#1417](https://github.com/hatayama/unity-cli-loop/issues/1417)) ([24a170f](https://github.com/hatayama/unity-cli-loop/commit/24a170f92f4228d9b41b53116d7ee251fec851ad))

## [3.0.0-beta.42](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.41...v3.0.0-beta.42) (2026-06-27)


### Features

* Let uloop launchers use project-pinned CLI versions ([#1413](https://github.com/hatayama/unity-cli-loop/issues/1413)) ([3e39bed](https://github.com/hatayama/unity-cli-loop/commit/3e39bed15f6b65ea54e68ca36ea2c4be898f4c7a))

## [3.0.0-beta.41](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.40...v3.0.0-beta.41) (2026-06-26)


### Features

* Projects can run pinned CLI versions ([#1411](https://github.com/hatayama/unity-cli-loop/issues/1411)) ([1637a34](https://github.com/hatayama/unity-cli-loop/commit/1637a34ac47a31025d37db511ef5736baa745f57))
* Settings now shows selectable tool details ([#1408](https://github.com/hatayama/unity-cli-loop/issues/1408)) ([07b8401](https://github.com/hatayama/unity-cli-loop/commit/07b84013a87d4ef5ca9a6c14af95339e22248699))


### Bug Fixes

* Keep release PRs compatible with the CLI launcher ([cce7e15](https://github.com/hatayama/unity-cli-loop/commit/cce7e15e0c3d35b320bd81df366247102d8f8b91))
* Tool Settings now hides pause point helper tools ([#1410](https://github.com/hatayama/unity-cli-loop/issues/1410)) ([7a7057d](https://github.com/hatayama/unity-cli-loop/commit/7a7057d3f3861accc20f31b1b31f00606f07feb7))

## [3.0.0-beta.40](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.39...v3.0.0-beta.40) (2026-06-25)


### Bug Fixes

* Keep Go and C# complexity checks under fifteen ([#1403](https://github.com/hatayama/unity-cli-loop/issues/1403)) ([e77d893](https://github.com/hatayama/unity-cli-loop/commit/e77d8938a1ebea3439236c91753677cb0074aa27))
* Migration handles deeply nested Windows project files ([#1396](https://github.com/hatayama/unity-cli-loop/issues/1396)) ([bd3d7ed](https://github.com/hatayama/unity-cli-loop/commit/bd3d7ed7f55e81664ab911523acd32bc2da5a75c))

## [3.0.0-beta.39](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.38...v3.0.0-beta.39) (2026-06-22)


### Bug Fixes

* Keep V3 CLI JSON output compatible with V2 ([#1391](https://github.com/hatayama/unity-cli-loop/issues/1391)) ([d07ffa2](https://github.com/hatayama/unity-cli-loop/commit/d07ffa204fbc864eb5b0c0db891baf8e277889ae))
* Make V3 migration safer and easier to run ([#1386](https://github.com/hatayama/unity-cli-loop/issues/1386)) ([03087ce](https://github.com/hatayama/unity-cli-loop/commit/03087ce3b9df4255e5a867195a939ac490d687ae))

## [3.0.0-beta.38](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.37...v3.0.0-beta.38) (2026-06-21)


### Features

* V3 CLI invocation migration skills are available from the wizard ([#1382](https://github.com/hatayama/unity-cli-loop/issues/1382)) ([a327f4a](https://github.com/hatayama/unity-cli-loop/commit/a327f4ad2179b5cd44b1aa5d2747494712edf657))


### Bug Fixes

* get-logs works with active Console filters ([#1381](https://github.com/hatayama/unity-cli-loop/issues/1381)) ([ffd3c91](https://github.com/hatayama/unity-cli-loop/commit/ffd3c9138484cb95c275fa9720bc8e24cfafd500))
* Migration checks are faster and more reliable ([#1376](https://github.com/hatayama/unity-cli-loop/issues/1376)) ([07f3020](https://github.com/hatayama/unity-cli-loop/commit/07f302047b62c3b3ebb1d9e498c3961aa0a1e8ca))
* Migration now upgrades v3 editor tools without leaving compile errors ([#1374](https://github.com/hatayama/unity-cli-loop/issues/1374)) ([7dec89f](https://github.com/hatayama/unity-cli-loop/commit/7dec89f032e0b572b423227fc69dbb3190a65c52))

## [3.0.0-beta.37](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.36...v3.0.0-beta.37) (2026-06-18)


### Bug Fixes

* Dynamic code cancellation no longer leaves Unity busy ([#1369](https://github.com/hatayama/unity-cli-loop/issues/1369)) ([e7e58e9](https://github.com/hatayama/unity-cli-loop/commit/e7e58e9b0fda20d9cd77962acc3cbd05e4b278a9))
* Prevent bundled dependency conflicts in consuming Unity projects ([#1364](https://github.com/hatayama/unity-cli-loop/issues/1364)) ([f195892](https://github.com/hatayama/unity-cli-loop/commit/f195892356db23dc9ffca9d5b59064c1130e3c78))
* Simplify and deduplicate agent skill definitions and code references ([#1367](https://github.com/hatayama/unity-cli-loop/issues/1367)) ([83cfc25](https://github.com/hatayama/unity-cli-loop/commit/83cfc2525930e13f70828bc890cf750569e6b5ad))
* Simulated UI clicks now reach clipped overlay controls ([#1366](https://github.com/hatayama/unity-cli-loop/issues/1366)) ([925543d](https://github.com/hatayama/unity-cli-loop/commit/925543d423970804d506c63f26ed7146af33ceaa))

## [3.0.0-beta.36](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.35...v3.0.0-beta.36) (2026-06-17)


### Features

* Dynamic code execution uses full Unity access by default ([#1362](https://github.com/hatayama/unity-cli-loop/issues/1362)) ([5b64443](https://github.com/hatayama/unity-cli-loop/commit/5b64443b2593a44caba2f8d67127cb89b92997f4))


### Bug Fixes

* Clarify skill guidance for pause points and Windows code execution ([#1363](https://github.com/hatayama/unity-cli-loop/issues/1363)) ([7250f9d](https://github.com/hatayama/unity-cli-loop/commit/7250f9dd5b3d919da10525271573934fcd4e9e0a))
* CLI JSON output now uses consistent field names ([#1360](https://github.com/hatayama/unity-cli-loop/issues/1360)) ([e20c8b3](https://github.com/hatayama/unity-cli-loop/commit/e20c8b330e9f3651554ed2a0184f7d1a49d585eb))
* Make PowerShell multiline code guidance clearer ([#1355](https://github.com/hatayama/unity-cli-loop/issues/1355)) ([3571823](https://github.com/hatayama/unity-cli-loop/commit/3571823293db8d13f02d75c1acf2125405ebdece))
* PlayMode start reports compiler errors instead of timing out ([#1354](https://github.com/hatayama/unity-cli-loop/issues/1354)) ([69804cd](https://github.com/hatayama/unity-cli-loop/commit/69804cdb5f4b811c0c3afafd2b0317bf4f725070))
* Update pause point skill description ([#1351](https://github.com/hatayama/unity-cli-loop/issues/1351)) ([2ee34eb](https://github.com/hatayama/unity-cli-loop/commit/2ee34eb277ecd94fd06d1ee9096a98bbfd3bf3db))

## [3.0.0-beta.35](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.34...v3.0.0-beta.35) (2026-06-15)


### Bug Fixes

* Test runs no longer race Play Mode cleanup ([#1347](https://github.com/hatayama/unity-cli-loop/issues/1347)) ([6b53da5](https://github.com/hatayama/unity-cli-loop/commit/6b53da5ee581cd8b8045fa65eddbc213c6968af2))
* Windows dynamic code snippets are easier to pass safely ([#1346](https://github.com/hatayama/unity-cli-loop/issues/1346)) ([eb91151](https://github.com/hatayama/unity-cli-loop/commit/eb9115183f184bff5ea2fed0471882a42b709c31))

## [3.0.0-beta.34](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.33...v3.0.0-beta.34) (2026-06-15)


### Bug Fixes

* Clarify pause point skill guidance ([#1345](https://github.com/hatayama/unity-cli-loop/issues/1345)) ([d93c28e](https://github.com/hatayama/unity-cli-loop/commit/d93c28e68596b5743586bf87841c9084f48c8d92))
* Forced compilation now explains unknown result fields ([#1342](https://github.com/hatayama/unity-cli-loop/issues/1342)) ([7dd609d](https://github.com/hatayama/unity-cli-loop/commit/7dd609d49ff2f5911766c0cf9901120719ce6f24))
* Setup now installs CLI releases that match the required protocol ([#1340](https://github.com/hatayama/unity-cli-loop/issues/1340)) ([91cca52](https://github.com/hatayama/unity-cli-loop/commit/91cca52cf51c0675da413294be7d39ab4ec143fe))

## [3.0.0-beta.33](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.32...v3.0.0-beta.33) (2026-06-14)


### Features

* Gate CLI/Unity compatibility on an IPC protocol version instead of release numbers ([#1329](https://github.com/hatayama/unity-cli-loop/issues/1329)) ([85c21d3](https://github.com/hatayama/unity-cli-loop/commit/85c21d328b8aa412c7e5b60b93e7a89720ee6680))
* Pause point waits now explain their evidence ([#1338](https://github.com/hatayama/unity-cli-loop/issues/1338)) ([0b5b468](https://github.com/hatayama/unity-cli-loop/commit/0b5b468ca1681b8ca750dbbf97267d7bbb6f7cb6))


### Bug Fixes

* Expired pause points now explain how to recover ([#1335](https://github.com/hatayama/unity-cli-loop/issues/1335)) ([2b7ae47](https://github.com/hatayama/unity-cli-loop/commit/2b7ae47e884cd7231a37c83314251d268ad9058b))
* Keep dynamic code execution responsive by default ([#1331](https://github.com/hatayama/unity-cli-loop/issues/1331)) ([148c109](https://github.com/hatayama/unity-cli-loop/commit/148c1098bb052b8d638cd7345d86a7843d78118c))
* run-tests now identifies zero-test runs ([#1336](https://github.com/hatayama/unity-cli-loop/issues/1336)) ([1ff3b6b](https://github.com/hatayama/unity-cli-loop/commit/1ff3b6bf64adf0161fcfaed3ea454205ce752d5f))
* Unity tools no longer hang while waiting for editor frames ([#1333](https://github.com/hatayama/unity-cli-loop/issues/1333)) ([9b415a2](https://github.com/hatayama/unity-cli-loop/commit/9b415a2b54bce8fcfef2cb7d4a24b1ceb24db2fc))

## [3.0.0-beta.32](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.31...v3.0.0-beta.32) (2026-06-12)


### Features

* Pause points are easier to drive: unified naming, embedded logs, diagnosis hints, and frame stepping ([#1309](https://github.com/hatayama/unity-cli-loop/issues/1309)) ([875fd91](https://github.com/hatayama/unity-cli-loop/commit/875fd915a0a977cad11bf021fcfe9c0f4e93212d))
* Pause Unity at named debug breaks for inspection ([#1283](https://github.com/hatayama/unity-cli-loop/issues/1283)) ([5628335](https://github.com/hatayama/unity-cli-loop/commit/5628335100e6a6e6abe1a3baa3c2134e4a16b127))


### Bug Fixes

* Cancelled test runs no longer hang, and log retrieval responds faster ([#1321](https://github.com/hatayama/unity-cli-loop/issues/1321)) ([ee81068](https://github.com/hatayama/unity-cli-loop/commit/ee81068727ac31261658c34fe8d8048e6f3d7f4e))
* Clarify transient debug-break guidance ([#1289](https://github.com/hatayama/unity-cli-loop/issues/1289)) ([476b2da](https://github.com/hatayama/unity-cli-loop/commit/476b2dae0edaf43c5069140473403bc64ddde841))
* Input simulation no longer hangs when Editor updates stall ([#1306](https://github.com/hatayama/unity-cli-loop/issues/1306)) ([7498397](https://github.com/hatayama/unity-cli-loop/commit/7498397c455123b7e4f8d5765f54357e816324b9))
* Launch now confirms when Unity is ready or restarted ([#1301](https://github.com/hatayama/unity-cli-loop/issues/1301)) ([3b72fff](https://github.com/hatayama/unity-cli-loop/commit/3b72fffa4de96d0daae266f925b5de5d2ffdc392))
* Make Unity readiness and PlayMode stop results clearer ([#1300](https://github.com/hatayama/unity-cli-loop/issues/1300)) ([a36e661](https://github.com/hatayama/unity-cli-loop/commit/a36e66185e717ebf03a819a6c6d0906b1797ae98))
* Other local users can no longer connect to the Unity Editor's uloop channel on Windows ([#1322](https://github.com/hatayama/unity-cli-loop/issues/1322)) ([8362dd7](https://github.com/hatayama/unity-cli-loop/commit/8362dd7127c024916133ed587b9f4372ed259356))
* Preserve compile diagnostics across Unity reloads ([#1282](https://github.com/hatayama/unity-cli-loop/issues/1282)) ([447a697](https://github.com/hatayama/unity-cli-loop/commit/447a697883e8f886df9d198d643c8b4751416abd))
* Setup no longer opens after upgrades with no CLI or skill updates ([#1277](https://github.com/hatayama/unity-cli-loop/issues/1277)) ([b0608f3](https://github.com/hatayama/unity-cli-loop/commit/b0608f3901e2b67c5df8d387dd13f143e8336424))
* Unity connection stays alive: the server restarts itself after failures and the CLI detects frozen Editors instead of hanging ([#1312](https://github.com/hatayama/unity-cli-loop/issues/1312)) ([0392ca9](https://github.com/hatayama/unity-cli-loop/commit/0392ca93572147022ef8ee8f66ba463319132857))
* Unity startup recovery avoids premature readiness timeouts ([#1296](https://github.com/hatayama/unity-cli-loop/issues/1296)) ([1d3d2b6](https://github.com/hatayama/unity-cli-loop/commit/1d3d2b6780f239acdede657e0dd153911ffaf669))

## [3.0.0-beta.31](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.30...v3.0.0-beta.31) (2026-06-02)


### Bug Fixes

* Compile waits longer before reporting indeterminate results ([#1276](https://github.com/hatayama/unity-cli-loop/issues/1276)) ([100e9aa](https://github.com/hatayama/unity-cli-loop/commit/100e9aa5aa06b049536545bcd5dd0a6839b27d95))
* No-test runs now explain likely test assembly setup issues ([#1274](https://github.com/hatayama/unity-cli-loop/issues/1274)) ([d64d9bb](https://github.com/hatayama/unity-cli-loop/commit/d64d9bb3aa135be5f6785099d4cefb46bc1f4a44))

## [3.0.0-beta.30](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.29...v3.0.0-beta.30) (2026-06-02)


### Bug Fixes

* Compile handles externally changed open Scenes without blocking ([#1261](https://github.com/hatayama/unity-cli-loop/issues/1261)) ([8d6ed1b](https://github.com/hatayama/unity-cli-loop/commit/8d6ed1b7107d9cada658e2f7bb7bbd71122840b7))

## [3.0.0-beta.29](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.28...v3.0.0-beta.29) (2026-06-01)


### Bug Fixes

* Compile reports assembly definition errors instead of unknown status ([#1260](https://github.com/hatayama/unity-cli-loop/issues/1260)) ([e093b0b](https://github.com/hatayama/unity-cli-loop/commit/e093b0bb070fe66c413e880b278ba9b00c31daa2))
* Setup updates outdated CLI before offering PATH repair ([#1258](https://github.com/hatayama/unity-cli-loop/issues/1258)) ([2254286](https://github.com/hatayama/unity-cli-loop/commit/2254286ead5bb90a77893ff1b071d9b536534dac))

## [3.0.0-beta.28](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.27...v3.0.0-beta.28) (2026-06-01)


### Bug Fixes

* Interrupted PlayMode tests no longer leave domain reload disabled ([#1254](https://github.com/hatayama/unity-cli-loop/issues/1254)) ([600f96d](https://github.com/hatayama/unity-cli-loop/commit/600f96d709998be4c8124502a23b04d23e921e01))

## [3.0.0-beta.27](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.26...v3.0.0-beta.27) (2026-05-31)


### Bug Fixes

* Unity package no longer includes development CLI binaries ([#1250](https://github.com/hatayama/unity-cli-loop/issues/1250)) ([93b0176](https://github.com/hatayama/unity-cli-loop/commit/93b0176ac2dfd16d697ca426a9f56f7e97031e6d))

## [3.0.0-beta.26](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.25...v3.0.0-beta.26) (2026-05-31)


### Bug Fixes

* Compile commands now finish reliably after Unity reloads scripts ([#1248](https://github.com/hatayama/unity-cli-loop/issues/1248)) ([f593f46](https://github.com/hatayama/unity-cli-loop/commit/f593f463a7519eba992e525290ec3de5cc4fd276))

## [3.0.0-beta.25](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.24...v3.0.0-beta.25) (2026-05-30)


### Bug Fixes

* Setup now requires the CLI needed for reliable compile waits ([#1246](https://github.com/hatayama/unity-cli-loop/issues/1246)) ([07c8247](https://github.com/hatayama/unity-cli-loop/commit/07c8247b0801e453eac23c8611d3f572bd675f80))

## [3.0.0-beta.24](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.23...v3.0.0-beta.24) (2026-05-30)


### Bug Fixes

* Compile commands no longer hang across Unity reloads ([#1240](https://github.com/hatayama/unity-cli-loop/issues/1240)) ([12238ce](https://github.com/hatayama/unity-cli-loop/commit/12238ce492e364e3a1999364027cded03ab96262))

## [3.0.0-beta.23](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.22...v3.0.0-beta.23) (2026-05-28)


### Bug Fixes

* Compile no longer leaves Unity busy after finishing ([#1237](https://github.com/hatayama/unity-cli-loop/issues/1237)) ([f705b4b](https://github.com/hatayama/unity-cli-loop/commit/f705b4b7a9cc48ded3625bae91da6a39d9095462))
* Dynamic code snippets can use Unity Object without ambiguity ([#1234](https://github.com/hatayama/unity-cli-loop/issues/1234)) ([0428197](https://github.com/hatayama/unity-cli-loop/commit/0428197e7c957ab4915646471b3142b1394e2373))
* Simulated key presses now reach gameplay polling ([#1236](https://github.com/hatayama/unity-cli-loop/issues/1236)) ([ba735f1](https://github.com/hatayama/unity-cli-loop/commit/ba735f158a2be60829ad9e349a536a954637439a))

## [3.0.0-beta.22](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.21...v3.0.0-beta.22) (2026-05-28)


### Bug Fixes

* Compile fails fast on asmdef and asmref import errors ([#1225](https://github.com/hatayama/unity-cli-loop/issues/1225)) ([a90ca87](https://github.com/hatayama/unity-cli-loop/commit/a90ca875382228914468919d717454eeea25b9e7))
* Player builds stay free of editor-only uLoop tooling ([#1229](https://github.com/hatayama/unity-cli-loop/issues/1229)) ([ff6fb8d](https://github.com/hatayama/unity-cli-loop/commit/ff6fb8ddc979a77f5a9afbd759dbe13203a42ccd))
* Settings makes installed CLI uninstall action appear inactive ([#1228](https://github.com/hatayama/unity-cli-loop/issues/1228)) ([99af542](https://github.com/hatayama/unity-cli-loop/commit/99af5428048e83d7722e28acd7c226352742be1c))
* Unity CLI Loop assemblies no longer expose legacy uLoopMCP names ([#1230](https://github.com/hatayama/unity-cli-loop/issues/1230)) ([cb75c0c](https://github.com/hatayama/unity-cli-loop/commit/cb75c0c48c71adfe8372ad064486bd2d5a2ea7a0))

## [3.0.0-beta.21](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.20...v3.0.0-beta.21) (2026-05-27)


### Bug Fixes

* Play mode control waits reliably and input overlays avoid missing script warnings ([#1219](https://github.com/hatayama/unity-cli-loop/issues/1219)) ([2ad9f59](https://github.com/hatayama/unity-cli-loop/commit/2ad9f596f7d18b19c0dd012a9442e1d88c100a56))
* Setup now requires the Play Mode wait CLI release ([#1220](https://github.com/hatayama/unity-cli-loop/issues/1220)) ([73db4b4](https://github.com/hatayama/unity-cli-loop/commit/73db4b444f4df8f39757fa0532d303afb7d60da6))
* Unity busy states are easier to diagnose ([#1215](https://github.com/hatayama/unity-cli-loop/issues/1215)) ([fb4713d](https://github.com/hatayama/unity-cli-loop/commit/fb4713d5567110536bb37b157b4abfb25a95994c))

## [3.0.0-beta.20](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.19...v3.0.0-beta.20) (2026-05-26)


### Features

* Tests now save editor changes before running ([#1212](https://github.com/hatayama/unity-cli-loop/issues/1212)) ([ded7d74](https://github.com/hatayama/unity-cli-loop/commit/ded7d7411905f3edeb0c286567c8d7d03ae57aa5))


### Bug Fixes

* Input simulation no longer stalls when Run In Background is disabled ([#1214](https://github.com/hatayama/unity-cli-loop/issues/1214)) ([7023ac4](https://github.com/hatayama/unity-cli-loop/commit/7023ac4aa9309ac342d50c84e449b24e6e59b0d1))

## [3.0.0-beta.19](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.18...v3.0.0-beta.19) (2026-05-25)


### Bug Fixes

* Input simulation commands no longer hang while showing overlays ([#1208](https://github.com/hatayama/unity-cli-loop/issues/1208)) ([b21a47c](https://github.com/hatayama/unity-cli-loop/commit/b21a47c021074e63f7db472e5666c23bc743ffe1))
* Make skill instructions use CLI flag syntax ([#1210](https://github.com/hatayama/unity-cli-loop/issues/1210)) ([a11923d](https://github.com/hatayama/unity-cli-loop/commit/a11923dc61cdced2bbe57656058084c726920d8a))

## [3.0.0-beta.18](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.17...v3.0.0-beta.18) (2026-05-25)


### Bug Fixes

* Simplify compile skill guidance ([#1206](https://github.com/hatayama/unity-cli-loop/issues/1206)) ([71b080e](https://github.com/hatayama/unity-cli-loop/commit/71b080ef58558ba190fd0ac249529f3f7e0f6dc1))

## [3.0.0-beta.17](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.16...v3.0.0-beta.17) (2026-05-25)


### Bug Fixes

* Input overlays load without auto-referencing runtime assemblies ([#1195](https://github.com/hatayama/unity-cli-loop/issues/1195)) ([45e5daf](https://github.com/hatayama/unity-cli-loop/commit/45e5daf547719ccec322b4b0efeb3f692b78602f))
* Internal assemblies no longer leak into project scripts ([#1197](https://github.com/hatayama/unity-cli-loop/issues/1197)) ([546bf6d](https://github.com/hatayama/unity-cli-loop/commit/546bf6d54dd32ac513d4857a163971b8adc1ac39))
* Keep Run Tests available without extra Editor startup hooks ([#1201](https://github.com/hatayama/unity-cli-loop/issues/1201)) ([b8d89c3](https://github.com/hatayama/unity-cli-loop/commit/b8d89c32605e9f125bc92d598eac9315707bd95e))
* run-tests is available in package consumer projects ([#1192](https://github.com/hatayama/unity-cli-loop/issues/1192)) ([311e453](https://github.com/hatayama/unity-cli-loop/commit/311e4531cdd45babf7b374497717a54f30176f75))
* Unity commands recover without stale readiness cleanup ([#1199](https://github.com/hatayama/unity-cli-loop/issues/1199)) ([a4b3f06](https://github.com/hatayama/unity-cli-loop/commit/a4b3f06ad14dd88d465f5ab2fe3b2705a0b4ac4e))

## [3.0.0-beta.16](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.15...v3.0.0-beta.16) (2026-05-23)


### Bug Fixes

* CLI updates use installer scripts from the selected release ([#1190](https://github.com/hatayama/unity-cli-loop/issues/1190)) ([761a8c6](https://github.com/hatayama/unity-cli-loop/commit/761a8c6354f8c8fa497ac046a02a76b2b5b0cb47))
* Windows CLI updates no longer fail when upgrading from older versions ([#1189](https://github.com/hatayama/unity-cli-loop/issues/1189)) ([79f60fd](https://github.com/hatayama/unity-cli-loop/commit/79f60fdf4d4a163bb26fb3d7647de15b9fa13fed))

## [3.0.0-beta.15](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.14...v3.0.0-beta.15) (2026-05-23)


### Features

* Improve Windows CLI installs and release provenance ([#1186](https://github.com/hatayama/unity-cli-loop/issues/1186)) ([3dead33](https://github.com/hatayama/unity-cli-loop/commit/3dead3341dc2286031e3287d1ef47da7bfd6ce9c))
* Install uloop natively on macOS ([#1187](https://github.com/hatayama/unity-cli-loop/issues/1187)) ([1c12b49](https://github.com/hatayama/unity-cli-loop/commit/1c12b4991d1da53701ae97f1c1ed6a2fcb032c96))


### Bug Fixes

* Startup no longer freezes during migration checks ([#1181](https://github.com/hatayama/unity-cli-loop/issues/1181)) ([78b5b22](https://github.com/hatayama/unity-cli-loop/commit/78b5b22a2fe7ee00944e2d3b37a0bcd9e31284ae))
* Unity CLI install repairs missing terminal command setup ([#1176](https://github.com/hatayama/unity-cli-loop/issues/1176)) ([c633a8e](https://github.com/hatayama/unity-cli-loop/commit/c633a8e5934bc68aa31f3989aacd9edd735b5c16))
* Unity commands recover reliably after editor reloads ([#1182](https://github.com/hatayama/unity-cli-loop/issues/1182)) ([7c035ec](https://github.com/hatayama/unity-cli-loop/commit/7c035eccb7beb4a173dc75378c588c3a4e5dcb02))

## [3.0.0-beta.14](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.13...v3.0.0-beta.14) (2026-05-19)


### Bug Fixes

* Busy responses no longer create Unity Console errors ([#1168](https://github.com/hatayama/unity-cli-loop/issues/1168)) ([be7aa80](https://github.com/hatayama/unity-cli-loop/commit/be7aa80d0048374b53170c5df34c54600425cb12))
* Prevent stale server recovery after Editor restarts ([#1166](https://github.com/hatayama/unity-cli-loop/issues/1166)) ([5b7835d](https://github.com/hatayama/unity-cli-loop/commit/5b7835d43e72d53cfd7997c97a4f9cf15be3f2e4))
* Unity tool requests no longer overlap during long-running work ([#1164](https://github.com/hatayama/unity-cli-loop/issues/1164)) ([c5a583b](https://github.com/hatayama/unity-cli-loop/commit/c5a583ba457e2c330b8c5150cc101e81b790fb45))
* Windows CLI uninstall no longer leaves stale commands behind ([#1169](https://github.com/hatayama/unity-cli-loop/issues/1169)) ([62a7c88](https://github.com/hatayama/unity-cli-loop/commit/62a7c887af62e31c02d7d0fefdd204f37f8f070b))

## [3.0.0-beta.13](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.12...v3.0.0-beta.13) (2026-05-17)


### Bug Fixes

* Settings no longer shows the CLI as installed after uninstall ([#1154](https://github.com/hatayama/unity-cli-loop/issues/1154)) ([090f0a3](https://github.com/hatayama/unity-cli-loop/commit/090f0a3a180a5d3e7c74dd7b6dbc1b7aab884835))

## [3.0.0-beta.12](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.11...v3.0.0-beta.12) (2026-05-17)


### Bug Fixes

* Windows CLI install no longer fails during binary verification ([#1152](https://github.com/hatayama/unity-cli-loop/issues/1152)) ([04abc42](https://github.com/hatayama/unity-cli-loop/commit/04abc42b69360111907454ac43d38f1836c8bc3d))

## [3.0.0-beta.11](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.10...v3.0.0-beta.11) (2026-05-17)


### Bug Fixes

* Improve Unity reload recovery and skill setup reliability ([#1150](https://github.com/hatayama/unity-cli-loop/issues/1150)) ([4556535](https://github.com/hatayama/unity-cli-loop/commit/4556535e69a15a0e8dc117131d860e5a597a84bd))
* Make Unity tool skill descriptions more concise ([#1148](https://github.com/hatayama/unity-cli-loop/issues/1148)) ([c09a5af](https://github.com/hatayama/unity-cli-loop/commit/c09a5afa01deccea694413bd640787c42f40e54d))

## [3.0.0-beta.10](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.9...v3.0.0-beta.10) (2026-05-17)


### Features

* Code execution waits for reload recovery by default ([#1142](https://github.com/hatayama/unity-cli-loop/issues/1142)) ([15d3ad0](https://github.com/hatayama/unity-cli-loop/commit/15d3ad0b2048e95d2fee876a21ba4fac54444d4e))


### Bug Fixes

* CLI commands recover reliably after Unity reloads ([#1136](https://github.com/hatayama/unity-cli-loop/issues/1136)) ([7e45f1e](https://github.com/hatayama/unity-cli-loop/commit/7e45f1e7ba7f9c96d6503faaf3153ddbfd33b9fd))
* CLI recovery stays reliable during Unity readiness updates ([#1139](https://github.com/hatayama/unity-cli-loop/issues/1139)) ([6dbe57b](https://github.com/hatayama/unity-cli-loop/commit/6dbe57ba3397c5e63f7aab90520ebcac8210b74a))
* Make CLI help consistent for native and Unity commands ([#1146](https://github.com/hatayama/unity-cli-loop/issues/1146)) ([802afa3](https://github.com/hatayama/unity-cli-loop/commit/802afa3e23ea405c3cf4ff944e14afaae82bb55e))
* Unity busy detection no longer relies on obsolete lock files ([#1144](https://github.com/hatayama/unity-cli-loop/issues/1144)) ([ba5746f](https://github.com/hatayama/unity-cli-loop/commit/ba5746f1fbfb602ed10dc99f108e4bc761491ceb))

## [3.0.0-beta.9](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.8...v3.0.0-beta.9) (2026-05-16)


### Features

* uloop can uninstall its global command from terminal and Settings ([#1135](https://github.com/hatayama/unity-cli-loop/issues/1135)) ([4122d57](https://github.com/hatayama/unity-cli-loop/commit/4122d57eb79cbe491c633063b99e22484816d355))


### Bug Fixes

* Setup can update the CLI on older Windows PowerShell ([#1133](https://github.com/hatayama/unity-cli-loop/issues/1133)) ([6601ed3](https://github.com/hatayama/unity-cli-loop/commit/6601ed3af6cb89d18ff7dfee25148b4ad351ea21))

## [3.0.0-beta.8](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.7...v3.0.0-beta.8) (2026-05-15)


### Features

* Help older custom tools migrate to V3 automatically ([#1125](https://github.com/hatayama/unity-cli-loop/issues/1125)) ([8412aa4](https://github.com/hatayama/unity-cli-loop/commit/8412aa449040d0ee8d05fb50b55b944e0cf31570))


### Bug Fixes

* Release PRs resume after branch-scoped releases are published ([#1127](https://github.com/hatayama/unity-cli-loop/issues/1127)) ([141e888](https://github.com/hatayama/unity-cli-loop/commit/141e888c9f89dc6cbb22cab48274527bf1f53897))
* Setup recognizes existing npm CLI installs ([#1131](https://github.com/hatayama/unity-cli-loop/issues/1131)) ([7fbb0d8](https://github.com/hatayama/unity-cli-loop/commit/7fbb0d8ea34b7fe1c85de73240cbc0ca1129fe18))
* Uninstall CLI no longer reinstalls the global command ([#1126](https://github.com/hatayama/unity-cli-loop/issues/1126)) ([2adffbc](https://github.com/hatayama/unity-cli-loop/commit/2adffbc1f97d62b02323b7926e1e1f3e82cd3ec0))

## [3.0.0-beta.7](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.6...v3.0.0-beta.7) (2026-05-12)


### Bug Fixes

* Release PRs keep changelog baselines in sync ([#1104](https://github.com/hatayama/unity-cli-loop/issues/1104)) ([3d0426e](https://github.com/hatayama/unity-cli-loop/commit/3d0426eb560087a702ed756f092897587976e5f1))
* Setup now requires the single-binary CLI before running tools ([#1101](https://github.com/hatayama/unity-cli-loop/issues/1101)) ([98c3cda](https://github.com/hatayama/unity-cli-loop/commit/98c3cda7caeb76635bb14dfd11cf177aa41fbd06))

## [3.0.0-beta.6](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.5...v3.0.0-beta.6) (2026-05-11)


### Features

* Native CLI is distributed as a single uloop binary ([#1100](https://github.com/hatayama/unity-cli-loop/issues/1100)) ([1180fae](https://github.com/hatayama/unity-cli-loop/commit/1180fae9be33c3f1cc6e35044b2ee42130052e93))
* Simplify native CLI packaging and updates ([#1099](https://github.com/hatayama/unity-cli-loop/issues/1099)) ([35ef3c0](https://github.com/hatayama/unity-cli-loop/commit/35ef3c0c61b4bb8d00d2dab8ab8468fa3b5bdab6))


### Bug Fixes

* CLI and Skills reload buttons refresh independently ([#1091](https://github.com/hatayama/unity-cli-loop/issues/1091)) ([95f7c2d](https://github.com/hatayama/unity-cli-loop/commit/95f7c2d941a044f2177f2bde057d650da45547cb))

## [3.0.0-beta.5](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.4...v3.0.0-beta.5) (2026-05-10)


### Bug Fixes

* Release PRs no longer include old changelog entries after publishing ([#1088](https://github.com/hatayama/unity-cli-loop/issues/1088)) ([1a0922b](https://github.com/hatayama/unity-cli-loop/commit/1a0922bea7b28a35833f2e3330a9522a2c4fc50d))
* Repository-level fixes now create beta release PRs ([#1089](https://github.com/hatayama/unity-cli-loop/issues/1089)) ([ca4888a](https://github.com/hatayama/unity-cli-loop/commit/ca4888ae8409fbea4aee22c00d91e05166fb5d26))

## [3.0.0-beta.4](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.3...v3.0.0-beta.4) (2026-05-10)


### Bug Fixes

* Setup now upgrades to the native CLI cleanly ([#1084](https://github.com/hatayama/unity-cli-loop/issues/1084)) ([5d43688](https://github.com/hatayama/unity-cli-loop/commit/5d43688fd3272bd1bfad109dd217762b1077b67a))

## [3.0.0-beta.3](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.2...v3.0.0-beta.3) (2026-05-09)


### Features

* Setup keeps packages smaller while installing Dispatcher on demand ([#1081](https://github.com/hatayama/unity-cli-loop/issues/1081)) ([2896147](https://github.com/hatayama/unity-cli-loop/commit/289614797c011f0c545bfbaf3eeab5dbb51c1e13))

## [3.0.0-beta.2](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.1...v3.0.0-beta.2) (2026-05-08)


### Features

* Git Bash can install and complete uloop on Windows ([#1055](https://github.com/hatayama/unity-cli-loop/issues/1055)) ([7f7c78d](https://github.com/hatayama/unity-cli-loop/commit/7f7c78dddc67a4fbc092aed47fb88864b2df1d3a))
* Improve native CLI maintainability and local validation ([#1042](https://github.com/hatayama/unity-cli-loop/issues/1042)) ([9ab932b](https://github.com/hatayama/unity-cli-loop/commit/9ab932b9c1e104c69682b298c687ec4c2c83efc0))
* Make Unity tools easier to extend and maintain ([#1063](https://github.com/hatayama/unity-cli-loop/issues/1063)) ([c50f54c](https://github.com/hatayama/unity-cli-loop/commit/c50f54c3afe7cb94985c26eb6eaec910f1ae2cce))
* Setup updates the dispatcher only when projects require it ([#1053](https://github.com/hatayama/unity-cli-loop/issues/1053)) ([20aab00](https://github.com/hatayama/unity-cli-loop/commit/20aab004b6a360573416ddf4648cd0728010aa8d))
* Windows users can run terminal-driven E2E checks ([#1054](https://github.com/hatayama/unity-cli-loop/issues/1054)) ([8648984](https://github.com/hatayama/unity-cli-loop/commit/864898472e25bdd485b5f91c481485848ffac441))


### Bug Fixes

* Improve code execution responsiveness after Unity recompiles ([#1070](https://github.com/hatayama/unity-cli-loop/issues/1070)) ([7b972b4](https://github.com/hatayama/unity-cli-loop/commit/7b972b4cc9c40ea10e31f7d808d761fe6a9f6b3f))
* Settings no longer shows obsolete connected client details ([#1060](https://github.com/hatayama/unity-cli-loop/issues/1060)) ([b66790f](https://github.com/hatayama/unity-cli-loop/commit/b66790fb3b2bc89512c8cb595a2698f5bfc7d68b))

## [3.0.0-beta.1](https://github.com/hatayama/unity-cli-loop/compare/v3.0.0-beta.0...v3.0.0-beta.1) (2026-05-03)


### Features

* Setup can install the bundled CLI without downloading it ([#1034](https://github.com/hatayama/unity-cli-loop/issues/1034)) ([11f5882](https://github.com/hatayama/unity-cli-loop/commit/11f5882d604f86e76d58b3455efb7d101c08e689))


### Bug Fixes

* CLI options and skill sync work reliably across platforms ([#1039](https://github.com/hatayama/unity-cli-loop/issues/1039)) ([f080a87](https://github.com/hatayama/unity-cli-loop/commit/f080a87253db8384cbc5e5865eda414ceb0b1acf))
* CLI setup avoids legacy npm checks and shared-install uninstalls ([#1040](https://github.com/hatayama/unity-cli-loop/issues/1040)) ([ec3d91f](https://github.com/hatayama/unity-cli-loop/commit/ec3d91f616b1351c2a886051918f809d985e89a1))
* stabilize Windows native CLI install flow ([#1038](https://github.com/hatayama/unity-cli-loop/issues/1038)) ([d829c16](https://github.com/hatayama/unity-cli-loop/commit/d829c16f14b6841b8d9b4761b08b1f2a6a330ef7))

## [2.1.0](https://github.com/hatayama/unity-cli-loop/compare/v2.0.4...v2.1.0) (2026-04-29)


### Features

* UI automation can see targets clearly and bypass blocked raycasts ([#996](https://github.com/hatayama/unity-cli-loop/issues/996)) ([fe43abe](https://github.com/hatayama/unity-cli-loop/commit/fe43abea6b8e2ce02cc540b3d553b8d07da1ddc0))
* Unity Menu Commands Consolidated to Dynamic Code Execution ([#994](https://github.com/hatayama/unity-cli-loop/issues/994)) ([ea6c95b](https://github.com/hatayama/unity-cli-loop/commit/ea6c95bb0240872f41a8ab63761657fb7f3d4fc4))
* Unity startup recovery does less blocking work ([#990](https://github.com/hatayama/unity-cli-loop/issues/990)) ([63ce4db](https://github.com/hatayama/unity-cli-loop/commit/63ce4db9ff4c6fa15d0a2a11f99c1b0387fc8a1b))


### Bug Fixes

* AI selects the right tool for selected GameObject inspection ([#1003](https://github.com/hatayama/unity-cli-loop/issues/1003)) ([1621d1a](https://github.com/hatayama/unity-cli-loop/commit/1621d1a2d508bf46878340e6c5df76731be872b9))
* Dynamic code starts reliably on Windows PCs ([#1006](https://github.com/hatayama/unity-cli-loop/issues/1006)) ([68893da](https://github.com/hatayama/unity-cli-loop/commit/68893da351df60be7af3300f668d5ab111cd5be2))
* Improve uloop skill guidance and hide internal CLI metadata ([#993](https://github.com/hatayama/unity-cli-loop/issues/993)) ([ec2ba7a](https://github.com/hatayama/unity-cli-loop/commit/ec2ba7a09a9484d4869b1d7aff5338dca9a272d6))
* Make dynamic code compilation easier to maintain ([#1007](https://github.com/hatayama/unity-cli-loop/issues/1007)) ([b966dba](https://github.com/hatayama/unity-cli-loop/commit/b966dbac38bbdaaea87c0d1a62493d9c2b08e195))
* Settings opens faster and tool toggles stay scoped ([#992](https://github.com/hatayama/unity-cli-loop/issues/992)) ([26745ad](https://github.com/hatayama/unity-cli-loop/commit/26745ade840f6cdd6322719fa83cc4de473b1b65))
* Skill improvements for selected Hierarchy inspection ([#1002](https://github.com/hatayama/unity-cli-loop/issues/1002)) ([626f67c](https://github.com/hatayama/unity-cli-loop/commit/626f67c1841c74650185b37c3d94efe6c2ce4367))
* Test runs avoid unsaved editor-change prompts ([#998](https://github.com/hatayama/unity-cli-loop/issues/998)) ([1db7c37](https://github.com/hatayama/unity-cli-loop/commit/1db7c376d8bf78a50e41abb4a4ead4b5bee40077))
* uloop launch docs now explain Unity startup waiting ([#997](https://github.com/hatayama/unity-cli-loop/issues/997)) ([bef8f2f](https://github.com/hatayama/unity-cli-loop/commit/bef8f2fa8cfd69cea58b66c0060baa8801dd1d45))

## [2.0.4](https://github.com/hatayama/unity-cli-loop/compare/v2.0.3...v2.0.4) (2026-04-24)


### Bug Fixes

* Dynamic code execution stays fast with system .NET 6 installed ([#988](https://github.com/hatayama/unity-cli-loop/issues/988)) ([81d4d02](https://github.com/hatayama/unity-cli-loop/commit/81d4d02ebf36f6bbbcea6a01dd9aba845426f13f))

## [2.0.3](https://github.com/hatayama/unity-cli-loop/compare/v2.0.2...v2.0.3) (2026-04-22)


### Bug Fixes

* Setup now keeps third-party skills when switching folder layouts ([#980](https://github.com/hatayama/unity-cli-loop/issues/980)) ([adfc628](https://github.com/hatayama/unity-cli-loop/commit/adfc62852b8f79b46ca02c6ed6f0fc64c1d000db))

## [2.0.2](https://github.com/hatayama/unity-cli-loop/compare/v2.0.1...v2.0.2) (2026-04-22)


### Bug Fixes

* Setup and Settings now clean up grouped skill folders and avoid rerunning skill checks after CLI updates ([#978](https://github.com/hatayama/unity-cli-loop/issues/978)) ([51fe1f5](https://github.com/hatayama/unity-cli-loop/commit/51fe1f5384a7596823fceaaa1c583e788a352196))

## [2.0.1](https://github.com/hatayama/unity-cli-loop/compare/v2.0.0...v2.0.1) (2026-04-22)


### Bug Fixes

* improve `uloop launch` startup behavior by keeping launch progress visible and waiting for the correct Unity project without false warnings ([#965](https://github.com/hatayama/unity-cli-loop/issues/965), [#973](https://github.com/hatayama/unity-cli-loop/issues/973), [#974](https://github.com/hatayama/unity-cli-loop/issues/974), [#975](https://github.com/hatayama/unity-cli-loop/issues/975))
* remove the skill grouping option in Setup and Settings so skills install directly under `skills/`, and stop showing first-run setup screens during updates ([#964](https://github.com/hatayama/unity-cli-loop/issues/964), [#968](https://github.com/hatayama/unity-cli-loop/issues/968), [#977](https://github.com/hatayama/unity-cli-loop/issues/977))

## [2.0.0](https://github.com/hatayama/unity-cli-loop/compare/v1.7.3...v2.0.0) (2026-04-20)


### Features

* execute-dynamic-code now runs more than 6x faster ([#901](https://github.com/hatayama/unity-cli-loop/issues/901)) ([f48cdaa](https://github.com/hatayama/unity-cli-loop/commit/f48cdaaee5e3df0f4035a8281a6b7fe8511df04c))
* Setup Wizard now handles first-time skill installation, grouping skills into a subfolder, target detection, status reporting, and startup behavior more clearly and reliably ([#927](https://github.com/hatayama/unity-cli-loop/issues/927), [#950](https://github.com/hatayama/unity-cli-loop/issues/950), [#951](https://github.com/hatayama/unity-cli-loop/issues/951), [#952](https://github.com/hatayama/unity-cli-loop/issues/952), [#953](https://github.com/hatayama/unity-cli-loop/issues/953), [#954](https://github.com/hatayama/unity-cli-loop/issues/954), [#963](https://github.com/hatayama/unity-cli-loop/issues/963), [#922](https://github.com/hatayama/unity-cli-loop/issues/922))
* Windows users can follow PowerShell-specific PlayMode automation examples ([#947](https://github.com/hatayama/unity-cli-loop/issues/947)) ([59e50b4](https://github.com/hatayama/unity-cli-loop/commit/59e50b4e26f4e49c08761108737ae5a702a22788))


### Bug Fixes

* allow installation without the new Input System package ([#938](https://github.com/hatayama/unity-cli-loop/issues/938)) ([b08d899](https://github.com/hatayama/unity-cli-loop/commit/b08d899856d8c760aae7856b33f6a5bb3cc06d7f))
* compile commands stay more reliable while the Unity server recovers ([#925](https://github.com/hatayama/unity-cli-loop/issues/925)) ([0f63ed5](https://github.com/hatayama/unity-cli-loop/commit/0f63ed5fdd9dc20ddc6b005dc1c7a4d9d1900090))
* Dynamic code commands recover more cleanly after Unity restarts ([#944](https://github.com/hatayama/unity-cli-loop/issues/944)) ([bdbe286](https://github.com/hatayama/unity-cli-loop/commit/bdbe286d710bb2c7415b4f401d3b65e8c98f9e13))
* invalid EditMode test requests now return a clear error during play mode ([#940](https://github.com/hatayama/unity-cli-loop/issues/940)) ([ed0c7ea](https://github.com/hatayama/unity-cli-loop/commit/ed0c7eaebfa5430fbdf95bfbd77f36e3fa500f2c))
* make MCP deprecation easier to notice in the settings window ([#948](https://github.com/hatayama/unity-cli-loop/issues/948)) ([0ace70d](https://github.com/hatayama/unity-cli-loop/commit/0ace70d944fca67172ce24d3bca84b91a76c36a0))
* make the setup and settings windows easier to use ([#932](https://github.com/hatayama/unity-cli-loop/issues/932)) ([6d61a7d](https://github.com/hatayama/unity-cli-loop/commit/6d61a7dccc418b2c8a41cab4132accf27780afd9))
* prevent installation errors when the Unity Test Framework package is missing ([#939](https://github.com/hatayama/unity-cli-loop/issues/939)) ([958e4b5](https://github.com/hatayama/unity-cli-loop/commit/958e4b5050f64a47dff00575c670ebf5a9ad3196))
* `uloop launch` now waits for Unity to finish starting ([#955](https://github.com/hatayama/unity-cli-loop/issues/955)) ([9514cc9](https://github.com/hatayama/unity-cli-loop/commit/9514cc90dc1427452ff3f998bb5b1e956901e86d))

## [1.7.3](https://github.com/hatayama/unity-cli-loop/compare/v1.7.2...v1.7.3) (2026-04-10)


### Bug Fixes

* Avoid false "Unity not running" errors when the editor is still open ([#919](https://github.com/hatayama/unity-cli-loop/issues/919)) ([5376279](https://github.com/hatayama/unity-cli-loop/commit/53762791b70192efcf7fea2fcdf8dc8d91aa0c2d))
* show the setup wizard when the package version changes ([#920](https://github.com/hatayama/unity-cli-loop/issues/920)) ([4f99cbc](https://github.com/hatayama/unity-cli-loop/commit/4f99cbc777d5eb1867815a3f22965205f0e01a69))
* stabilize npm publishing and remove CLI bin warning ([#918](https://github.com/hatayama/unity-cli-loop/issues/918)) ([1b7a7f1](https://github.com/hatayama/unity-cli-loop/commit/1b7a7f12865767f5faf27529c5aa7a8502cb9a42))

## [1.7.2](https://github.com/hatayama/unity-cli-loop/compare/v1.7.1...v1.7.2) (2026-04-09)


### Bug Fixes

* remove deprecation warning from uloop update ([#913](https://github.com/hatayama/unity-cli-loop/issues/913)) ([61ed144](https://github.com/hatayama/unity-cli-loop/commit/61ed144ffa1c0b8e2b6a10cb9eb587dada3fc1c6))

## [1.7.1](https://github.com/hatayama/unity-cli-loop/compare/v1.7.0...v1.7.1) (2026-04-09)


### Bug Fixes

* avoid misleading Unity editor availability errors ([#911](https://github.com/hatayama/unity-cli-loop/issues/911)) ([4c2b7a6](https://github.com/hatayama/unity-cli-loop/commit/4c2b7a63bd4a31f0e84fa0964a28c268b33eb9c3))
* require skills directories for auto-install detection ([#912](https://github.com/hatayama/unity-cli-loop/issues/912)) ([8832050](https://github.com/hatayama/unity-cli-loop/commit/8832050f7f4d9b94072ee33be2be0aeba90edf44))
* unblock TypeScript server dependency updates by resolving npm audit findings ([#907](https://github.com/hatayama/unity-cli-loop/issues/907)) ([ffa3863](https://github.com/hatayama/unity-cli-loop/commit/ffa386365f31a8e908d2059e986218e1b113bd70))

## [1.7.0](https://github.com/hatayama/unity-cli-loop/compare/v1.6.4...v1.7.0) (2026-04-07)


### Features

* Improve execute-dynamic-code performance by pre-resolving using directives ([#889](https://github.com/hatayama/unity-cli-loop/issues/889)) ([ba94c26](https://github.com/hatayama/unity-cli-loop/commit/ba94c268edaa948d53952ae76baa2c99b8ba1d85))


### Bug Fixes

* restore Unity settings after interrupted atomic writes ([#898](https://github.com/hatayama/unity-cli-loop/issues/898)) ([887800d](https://github.com/hatayama/unity-cli-loop/commit/887800dc18caa695ee3926827ac51dfe7a18183a))

## [1.6.4](https://github.com/hatayama/unity-cli-loop/compare/v1.6.3...v1.6.4) (2026-04-04)


### Bug Fixes

* Deduplicate assembly references by name and add architecture overview to CLAUDE.md ([#887](https://github.com/hatayama/unity-cli-loop/issues/887)) ([cb0415e](https://github.com/hatayama/unity-cli-loop/commit/cb0415ed913be4fcf3cb8b90a3d54e3622cc9489))

## [1.6.3](https://github.com/hatayama/unity-cli-loop/compare/v1.6.2...v1.6.3) (2026-04-01)


### Bug Fixes

* Detect and auto-recover from silent MCP server loop exit ([#871](https://github.com/hatayama/unity-cli-loop/issues/871)) ([d0430c8](https://github.com/hatayama/unity-cli-loop/commit/d0430c8e0ff1d71e37dabef9099c654565368f61))
* Hide --port option from help, docs, and skill descriptions ([#873](https://github.com/hatayama/unity-cli-loop/issues/873)) ([eec4831](https://github.com/hatayama/unity-cli-loop/commit/eec48313e3c17d12de424d1eeab3b1a967b1c346))
* Prevent CLI from connecting to wrong Unity instance via stale port ([#875](https://github.com/hatayama/unity-cli-loop/issues/875)) ([2e577c8](https://github.com/hatayama/unity-cli-loop/commit/2e577c834e23706bc692d2303d3db417c6ef6098))

## [1.6.2](https://github.com/hatayama/unity-cli-loop/compare/v1.6.1...v1.6.2) (2026-03-30)


### Bug Fixes

* Prevent SetupWizardWindow from showing on package upgrade ([#861](https://github.com/hatayama/unity-cli-loop/issues/861)) ([358a32f](https://github.com/hatayama/unity-cli-loop/commit/358a32f8b8821d02e529be104762a3fc59de45a6))

## [1.6.1](https://github.com/hatayama/unity-cli-loop/compare/v1.6.0...v1.6.1) (2026-03-30)


### Bug Fixes

* Prevent SetupWizardWindow from showing for existing users on upgrade ([#857](https://github.com/hatayama/unity-cli-loop/issues/857)) ([c9d4346](https://github.com/hatayama/unity-cli-loop/commit/c9d43466dfb52d074e609631eac8b9b1876565e8))

## [1.6.0](https://github.com/hatayama/unity-cli-loop/compare/v1.5.1...v1.6.0) (2026-03-29)


### Features

* Add SetupWizardWindow for step-by-step onboarding ([#855](https://github.com/hatayama/unity-cli-loop/issues/855)) ([a723059](https://github.com/hatayama/unity-cli-loop/commit/a723059b0eebeeaf2b58663ba39293b9453afcca))
* Extract server status/controls UI into standalone ServerEditorWindow ([#853](https://github.com/hatayama/unity-cli-loop/issues/853)) ([7934fba](https://github.com/hatayama/unity-cli-loop/commit/7934fba02f42e5e042f891b25a0322ea310889fd))


### Bug Fixes

* correct skill directory mapping to match CLI target-config ([#852](https://github.com/hatayama/unity-cli-loop/issues/852)) ([4818f52](https://github.com/hatayama/unity-cli-loop/commit/4818f528102def6b7fd4d3071bd88e6400f44a12))

## [1.5.1](https://github.com/hatayama/unity-cli-loop/compare/v1.5.0...v1.5.1) (2026-03-27)


### Bug Fixes

* clarify execute-dynamic-code skill parameters ([#847](https://github.com/hatayama/unity-cli-loop/issues/847)) ([89bbff8](https://github.com/hatayama/unity-cli-loop/commit/89bbff8fbe9107a20981d239a19f7dccf5e5ae34))

## [1.5.0](https://github.com/hatayama/unity-cli-loop/compare/v1.4.0...v1.5.0) (2026-03-25)


### Features

* Remove 3 redundant MCP tools and add Design Philosophy section ([#837](https://github.com/hatayama/unity-cli-loop/issues/837)) ([11412b6](https://github.com/hatayama/unity-cli-loop/commit/11412b6de429023b630a24cd3fbf685ae7274048))


### Bug Fixes

* replay progress bar always appearing at 100% ([#839](https://github.com/hatayama/unity-cli-loop/issues/839)) ([2880453](https://github.com/hatayama/unity-cli-loop/commit/2880453c747fd66092081f97982867368fdb8997))

## [1.4.0](https://github.com/hatayama/unity-cli-loop/compare/v1.3.0...v1.4.0) (2026-03-25)


### Features

* Migrate dynamic code compilation from Roslyn to AssemblyBuilder with enhanced security ([#829](https://github.com/hatayama/unity-cli-loop/issues/829)) ([0ab2b87](https://github.com/hatayama/unity-cli-loop/commit/0ab2b8768ea286e3aecae8bd866ee72e2550ce48))


### Bug Fixes

* refine MCP tool settings UI ([#836](https://github.com/hatayama/unity-cli-loop/issues/836)) ([16c3c87](https://github.com/hatayama/unity-cli-loop/commit/16c3c87e3b34ca1c3750f0923ec2ecbbfe27d82f))
* suppress idle overlay reactivation after mouse release during input replay ([#827](https://github.com/hatayama/unity-cli-loop/issues/827)) ([7133e9c](https://github.com/hatayama/unity-cli-loop/commit/7133e9c1a53473b25bcdf6f5712d5806c2147da6))

## [1.3.0](https://github.com/hatayama/unity-cli-loop/compare/v1.2.1...v1.3.0) (2026-03-23)


### Features

* add mouse input visualization overlay with prefab workflow ([#806](https://github.com/hatayama/unity-cli-loop/issues/806)) ([c531459](https://github.com/hatayama/unity-cli-loop/commit/c531459ac9e40c5e72f8fa250a909ec166ac5b50))
* Input recording/replay system  ([#814](https://github.com/hatayama/unity-cli-loop/issues/814)) ([d7a7f58](https://github.com/hatayama/unity-cli-loop/commit/d7a7f58096020a76caa4fe04392f96558a91f6c0))
* Replace runtime overlay generation with Prefab-based architecture and improve visualization ([#811](https://github.com/hatayama/unity-cli-loop/issues/811)) ([3ff8b09](https://github.com/hatayama/unity-cli-loop/commit/3ff8b090041360483b6637eae5157e4084121a9c))


### Bug Fixes

* clean up keyboard overlay preview badges ([#813](https://github.com/hatayama/unity-cli-loop/issues/813)) ([4caf06a](https://github.com/hatayama/unity-cli-loop/commit/4caf06a3b7860cd63f0285aae2d39054a3ea7269))
* Remove HideFlags.DontSave from overlay canvas to fix PlayMode exit cleanup ([#812](https://github.com/hatayama/unity-cli-loop/issues/812)) ([3957641](https://github.com/hatayama/unity-cli-loop/commit/395764134e80c131b6d70a63ce7806c2fd578032))

## [1.2.1](https://github.com/hatayama/unity-cli-loop/compare/v1.2.0...v1.2.1) (2026-03-19)


### Bug Fixes

* narrow EditorDialog preprocessor guard to UNITY_6000_3_OR_NEWER ([#804](https://github.com/hatayama/unity-cli-loop/issues/804)) ([65fce9e](https://github.com/hatayama/unity-cli-loop/commit/65fce9e0ce67fc40cbc818322c175de0aeefd889))
* Remove redundant .meta files causing import warnings ([#802](https://github.com/hatayama/unity-cli-loop/issues/802)) ([7d662cd](https://github.com/hatayama/unity-cli-loop/commit/7d662cd9d5de78204339903ee8e0c7521cba40dc))

## [1.2.0](https://github.com/hatayama/unity-cli-loop/compare/v1.1.0...v1.2.0) (2026-03-18)


### Features

* add simulate-mouse-input tool and split simulate-mouse into UI/Input System tools ([#799](https://github.com/hatayama/unity-cli-loop/issues/799)) ([a465640](https://github.com/hatayama/unity-cli-loop/commit/a465640ffa16a0d136956937e25dedaa61998b7a))


### Bug Fixes

* Use informational dialog icon for skill installation success on Unity 6+ ([#797](https://github.com/hatayama/unity-cli-loop/issues/797)) ([0326b38](https://github.com/hatayama/unity-cli-loop/commit/0326b38b1bd3e0089d17744a043b1fb38a7943fa))

## [1.1.0](https://github.com/hatayama/unity-cli-loop/compare/v1.0.2...v1.1.0) (2026-03-17)


### Features

* keyboard simulation ([#783](https://github.com/hatayama/unity-cli-loop/issues/783)) ([8d632c4](https://github.com/hatayama/unity-cli-loop/commit/8d632c4fa55b03b72fdf4ce75feca11e3ffb1060))


### Bug Fixes

* Fix submenu misrender in SkillsTarget dropdown ([#787](https://github.com/hatayama/unity-cli-loop/issues/787)) ([28731df](https://github.com/hatayama/unity-cli-loop/commit/28731df6c48681d445e47e9bc38eb521b9fd7b23))
* Windows CLI build support ([#794](https://github.com/hatayama/unity-cli-loop/issues/794)) ([ba7d382](https://github.com/hatayama/unity-cli-loop/commit/ba7d3823762b8bc11ebe57e64caf84d1b86a5faa))

## [1.0.2](https://github.com/hatayama/unity-cli-loop/compare/v1.0.1...v1.0.2) (2026-03-16)


### Bug Fixes

* update repository URLs from uLoopMCP to unity-cli-loop ([#779](https://github.com/hatayama/unity-cli-loop/issues/779)) ([35e56a0](https://github.com/hatayama/unity-cli-loop/commit/35e56a0751f0ec0a57b025f9a539d5918328ba0b))

## [1.0.1](https://github.com/hatayama/unity-cli-loop/compare/v1.0.0...v1.0.1) (2026-03-16)


### Bug Fixes

* Add missing .meta files for playmode skill references ([#773](https://github.com/hatayama/unity-cli-loop/issues/773)) ([19dcf5d](https://github.com/hatayama/unity-cli-loop/commit/19dcf5d0b3aa9eeef7de62c9f7003b3457beab7a))

## [0.70.1](https://github.com/hatayama/uLoopMCP/compare/v0.70.0...v0.70.1) (2026-03-15)


### Bug Fixes

* Classify csc.rsp compiler diagnostics correctly in get-logs LogType filter ([#761](https://github.com/hatayama/uLoopMCP/issues/761)) ([#767](https://github.com/hatayama/uLoopMCP/issues/767)) ([7069c5f](https://github.com/hatayama/uLoopMCP/commit/7069c5f5a0b7d646060200373515d65fa8d24809))

## [0.70.0](https://github.com/hatayama/uLoopMCP/compare/v0.69.6...v0.70.0) (2026-03-15)


### Features

* Add simulate-mouse tool for PlayMode UI interaction ([#759](https://github.com/hatayama/uLoopMCP/issues/759)) ([5679f34](https://github.com/hatayama/uLoopMCP/commit/5679f342932a67aecefbff804bd7265fdd6ec00d))

## [0.69.6](https://github.com/hatayama/uLoopMCP/compare/v0.69.5...v0.69.6) (2026-03-06)


### Bug Fixes

* apply context: fork to uloop-execute-dynamic-code skill and add wiring references ([#743](https://github.com/hatayama/uLoopMCP/issues/743)) ([4ab452b](https://github.com/hatayama/uLoopMCP/commit/4ab452ba9efde76704b18d58d403761df2128941))

## [0.69.5](https://github.com/hatayama/uLoopMCP/compare/v0.69.4...v0.69.5) (2026-03-06)


### Bug Fixes

* isolate Roslyn dependencies via shared registry ([#741](https://github.com/hatayama/uLoopMCP/issues/741)) ([c96a3a2](https://github.com/hatayama/uLoopMCP/commit/c96a3a2e06a268cc4daa5cb0eb9936b638abf5bb))

## [0.69.4](https://github.com/hatayama/uLoopMCP/compare/v0.69.3...v0.69.4) (2026-03-05)


### Bug Fixes

* Standardize SKILL.md descriptions and reduce verbosity ([#733](https://github.com/hatayama/uLoopMCP/issues/733)) ([a743607](https://github.com/hatayama/uLoopMCP/commit/a743607a9bfa6ecdf5c31946f3776f662f4e0e15))
* Sync lint-staged version in package.json with package-lock.json ([#735](https://github.com/hatayama/uLoopMCP/issues/735)) ([60eff43](https://github.com/hatayama/uLoopMCP/commit/60eff43cf8762f1075b3cb8e214d483aaf55af6e))

## [0.69.3](https://github.com/hatayama/uLoopMCP/compare/v0.69.2...v0.69.3) (2026-03-05)


### Bug Fixes

* Handle Win32Exception in skills install process start ([#730](https://github.com/hatayama/uLoopMCP/issues/730)) ([cd7a4a3](https://github.com/hatayama/uLoopMCP/commit/cd7a4a3a19ab1d4830d1131074caeab4e85969e1))
* Update hono and @hono/node-server to resolve high severity vulnerabilities ([#731](https://github.com/hatayama/uLoopMCP/issues/731)) ([135044a](https://github.com/hatayama/uLoopMCP/commit/135044ae761ef50144fb3a23c5118d6e53367ffe))

## [0.69.2](https://github.com/hatayama/uLoopMCP/compare/v0.69.1...v0.69.2) (2026-03-03)


### Bug Fixes

* Prevent rename migration from shadowing legacy settings migration ([#725](https://github.com/hatayama/uLoopMCP/issues/725)) ([b03337b](https://github.com/hatayama/uLoopMCP/commit/b03337be8892cc807e8f6a47beab023c7d985bc9))

## [0.69.1](https://github.com/hatayama/uLoopMCP/compare/v0.69.0...v0.69.1) (2026-03-03)


### Bug Fixes

* Add GetVersionTool to core package and improve CLI error handling ([#723](https://github.com/hatayama/uLoopMCP/issues/723)) ([21afcc8](https://github.com/hatayama/uLoopMCP/commit/21afcc899d7b8857737a7bda9480ccb447f9083c))

## [0.69.0](https://github.com/hatayama/uLoopMCP/compare/v0.68.3...v0.69.0) (2026-03-03)


### Features

* Add delete button for MCP configuration ([#718](https://github.com/hatayama/uLoopMCP/issues/718)) ([3e4c4fb](https://github.com/hatayama/uLoopMCP/commit/3e4c4fb907b1fc446e19f3eba98bf6afc174a3ee))


### Bug Fixes

* Prevent CLI from sending commands to wrong Unity instance ([#719](https://github.com/hatayama/uLoopMCP/issues/719)) ([d0e47b3](https://github.com/hatayama/uLoopMCP/commit/d0e47b392677af36dfba740e9c7e80579877bad8))
* Prevent toggle ChangeEvent from collapsing parent Foldout ([#721](https://github.com/hatayama/uLoopMCP/issues/721)) ([f6caf9b](https://github.com/hatayama/uLoopMCP/commit/f6caf9b7066f5f4587788c7e3b2d9e8ce0062aa3))
* Rename settings.security.json to settings.permissions.json ([#713](https://github.com/hatayama/uLoopMCP/issues/713)) ([ae1a21a](https://github.com/hatayama/uLoopMCP/commit/ae1a21af2a575a94fd96476feb2fe05bfbb77f88))

## [0.68.3](https://github.com/hatayama/uLoopMCP/compare/v0.68.2...v0.68.3) (2026-03-02)


### Bug Fixes

* Group help commands by category in uloop -h ([#708](https://github.com/hatayama/uLoopMCP/issues/708)) ([dbfe539](https://github.com/hatayama/uLoopMCP/commit/dbfe5394172a80f550304b95787d36d4046d0404))

## [0.68.2](https://github.com/hatayama/uLoopMCP/compare/v0.68.1...v0.68.2) (2026-03-01)


### Bug Fixes

* Hide disabled tools from CLI help and shell completion output ([#705](https://github.com/hatayama/uLoopMCP/issues/705)) ([3f49750](https://github.com/hatayama/uLoopMCP/commit/3f4975078e324b56e4363c510c6081b7373afa63))

## [0.68.1](https://github.com/hatayama/uLoopMCP/compare/v0.68.0...v0.68.1) (2026-03-01)


### Bug Fixes

* stabilize Tool Settings toggle interaction during UI refresh ([#702](https://github.com/hatayama/uLoopMCP/issues/702)) ([6b4ba25](https://github.com/hatayama/uLoopMCP/commit/6b4ba25d2d7821abecf0a990c7021a9c5de64518))

## [0.68.0](https://github.com/hatayama/uLoopMCP/compare/v0.67.5...v0.68.0) (2026-02-28)


### Features

* Add per-tool enable/disable toggle for MCP tools ([#698](https://github.com/hatayama/uLoopMCP/issues/698)) ([5ca8b4c](https://github.com/hatayama/uLoopMCP/commit/5ca8b4ca99ed618148a93d74a9dd76fb6f0cff60))
* Migrate security settings to project-scoped .uloop/settings.security.json ([#696](https://github.com/hatayama/uLoopMCP/issues/696)) ([222d46e](https://github.com/hatayama/uLoopMCP/commit/222d46e485b5b0006f8ed9e74e19e191938f2010))


### Bug Fixes

* Improve tool settings UI message to mention context window benefit ([#700](https://github.com/hatayama/uLoopMCP/issues/700)) ([040c8bd](https://github.com/hatayama/uLoopMCP/commit/040c8bd8687d8925219285f3b401c3d6900a5f3e))
* Rename capture-window MCP tool to screenshot ([#701](https://github.com/hatayama/uLoopMCP/issues/701)) ([b178bc8](https://github.com/hatayama/uLoopMCP/commit/b178bc899a87c9ad4fce86adc27611c56a9f2811))

## [0.67.5](https://github.com/hatayama/uLoopMCP/compare/v0.67.4...v0.67.5) (2026-02-26)


### Bug Fixes

* add meta ([#692](https://github.com/hatayama/uLoopMCP/issues/692)) ([34b29de](https://github.com/hatayama/uLoopMCP/commit/34b29de1ea497e8755f6c8cf711eebf7b1378f15))

## [0.67.4](https://github.com/hatayama/uLoopMCP/compare/v0.67.3...v0.67.4) (2026-02-26)


### Bug Fixes

* correct SKILL.md parameter docs to match C# implementations ([#689](https://github.com/hatayama/uLoopMCP/issues/689)) ([e76ab29](https://github.com/hatayama/uLoopMCP/commit/e76ab29372c28f6513016d11b9fb7cb18e6f025f))
* Fix incomplete property serialization in ComponentPropertySerializer ([#691](https://github.com/hatayama/uLoopMCP/issues/691)) ([2db6eb3](https://github.com/hatayama/uLoopMCP/commit/2db6eb3f63865ab6e56c41cabbbe3a37d183b164))

## [0.67.3](https://github.com/hatayama/uLoopMCP/compare/v0.67.2...v0.67.3) (2026-02-26)


### Bug Fixes

* update READMEs with --project-path option and comprehensive CLI reference ([#687](https://github.com/hatayama/uLoopMCP/issues/687)) ([7829c9d](https://github.com/hatayama/uLoopMCP/commit/7829c9dc6e21bc117b353251b71eab7bbe95b942))
