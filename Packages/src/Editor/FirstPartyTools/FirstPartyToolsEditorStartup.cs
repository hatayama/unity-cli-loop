using System;
using System.Collections.Generic;

using UnityEditor;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    // Keeps bundled tool initialization inside the bundled-tool assembly.
    /// <summary>
    /// Initializes First Party Tools Editor editor startup behavior.
    /// </summary>
    public static class FirstPartyToolsEditorStartup
    {
        /// <summary>
        /// Initializes every first-party tool's Editor startup work. <paramref name="isToolEnabled"/>
        /// answers whether the user enabled a tool in the tool settings, by its settings name.
        /// <paramref name="holdFullSpeed"/> keeps the operating system from slowing the Editor down until the
        /// returned handle is disposed, for work that goes on after its command has answered or that no command
        /// asked for. <paramref name="isCommandRunning"/> answers whether a uloop command is running, and
        /// <paramref name="isCompileHeldUntilPlayModeEnds"/> whether Unity holds a compile back until Play Mode ends.
        /// <paramref name="readHotReloadOnSave"/> and <paramref name="storeHotReloadOnSave"/> reach the
        /// setting of the project that says whether saved scripts go live by themselves.
        /// </summary>
        public static void Initialize(
            Func<string, bool> isToolEnabled,
            Func<IDisposable> holdFullSpeed,
            Func<bool> isCommandRunning,
            Func<bool> isCompileHeldUntilPlayModeEnds,
            Func<bool> readHotReloadOnSave,
            Action<bool> storeHotReloadOnSave)
        {
            DomainReloadDisableScopeRecovery.RestoreForEditorStartup();
            // Why every domain load: a Domain Reload can end a run before its finally runs, and a run
            // that survives one is not tracked to its end, so stack traces must not stay off past it.
            RunTestsLogStackTraceSuppressor.CreateDefault().RestoreIfSaved();
            ExternalSceneChangeTracker.Initialize();
            ControlPlayModeEditorStartup.Initialize();
            PausePointEditorStartup.Initialize();
            CompileEditorStartup.Initialize();
            HotReloadEditorStartup.Initialize(
                isToolEnabled,
                new HotReloadOnSavePorts(
                    readHotReloadOnSave,
                    storeHotReloadOnSave,
                    isCommandRunning,
                    isCompileHeldUntilPlayModeEnds,
                    () => UnityTestFrameworkExecutionServiceRegistry.Current.IsAnyRunActive(),
                    ListHotReloadOnSaveSessions(),
                    holdFullSpeed));
            WatchEditorStartup.Initialize();
            ExecuteDynamicCodeEditorStartup.Initialize();
            GetLogsEditorStartup.Initialize();
            ScreenshotEditorStartup.Initialize();
            WindowlessPlayModeViewSize.InitializeForEditorStartup();
            BatchResumeGameViewGuard.InitializeForEditorStartup();
            RecordVideoEditorStartup.Initialize();
            ProfileEditorStartup.Initialize(holdFullSpeed);
#if ULOOP_HAS_TEST_FRAMEWORK
            RunTestsTestFrameworkStartup.Initialize();
#endif
#if ULOOP_HAS_INPUT_SYSTEM
            BatchEditorInputDevices.InitializeForEditorStartup();
            RecordInputEditorStartup.Initialize();
            ReplayInputEditorStartup.Initialize();
            SimulateKeyboardEditorStartup.Initialize();
            SimulateMouseInputEditorStartup.Initialize();
            SimulateMouseUiEditorStartup.Initialize();
#endif
        }

        // What must not see other code in the middle: what it records, measures or replays would then
        // belong to neither the old code nor the new one.
        private static IReadOnlyList<HotReloadOnSaveSession> ListHotReloadOnSaveSessions()
        {
            return new[]
            {
                new HotReloadOnSaveSession(UnityCliLoopConstants.TOOL_NAME_RECORD_VIDEO, () => RecordVideoService.IsRecording),
#if ULOOP_HAS_INPUT_SYSTEM
                new HotReloadOnSaveSession(UnityCliLoopConstants.TOOL_NAME_REPLAY_INPUT, () => InputReplayer.IsReplaying),
#endif
                new HotReloadOnSaveSession(UnityCliLoopConstants.TOOL_NAME_PROFILE, () => ProfileService.IsMeasuring)
            };
        }

        /// <summary>
        /// Starts the first-party tool work that has to begin before this domain answers its first
        /// uloop command: the source snapshot capture, which then runs in the background. Called
        /// once, at the end of the Editor startup. <paramref name="isToolEnabled"/>
        /// answers whether the user enabled a tool in the tool settings, by its settings name.
        /// </summary>
        public static void PrepareBeforeServingCommands(Func<string, bool> isToolEnabled)
        {
            // Why not in an import worker: it never serves commands (the server does not start
            // there) and it shares Library with the main Editor, so a capture there would only
            // race the main Editor's own.
            if (AssetDatabase.IsAssetImportWorkerProcess())
            {
                return;
            }

            HotReloadEditorStartup.StartSourceSnapshotCaptureBeforeServingCommands(isToolEnabled);
        }

        public static void ResetServerScopedServices()
        {
            ExecuteDynamicCodeEditorStartup.ResetServerScopedServices();
        }

        public static void ResetServerScopedServicesBeforeDomainReload()
        {
            ExecuteDynamicCodeEditorStartup.ResetServerScopedServicesBeforeDomainReload();
        }
    }
}
