using System;
using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Holds the one measurement host of this Editor domain and connects it to the Editor.
    /// </summary>
    internal static class ProfileService
    {
        private static ProfileSessionHost HostValue;

        /// <summary>
        /// The host of this domain. Only valid after the Editor startup.
        /// </summary>
        internal static ProfileSessionHost Host =>
            HostValue ?? throw new InvalidOperationException("The profile tool was not initialized at the Editor startup.");

        /// <summary>
        /// Whether a measurement goes on. Any time, also before the Editor startup.
        /// </summary>
        internal static bool IsMeasuring => HostValue != null && HostValue.IsBusy;

        internal static void InitializeForEditorStartup(Func<IDisposable> holdFullSpeed)
        {
            ProfileSessionHost host = new ProfileSessionHost(new ProfileEditor(holdFullSpeed), new SessionProfileAnswerStore());
            HostValue = host;
            EditorApplication.update += host.OnEditorUpdate;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode)
                {
                    host.OnPlayModeExit();
                }
            };
            AssemblyReloadEvents.beforeAssemblyReload += () => host.OnDomainEnd(ProfileEndReason.ScriptReload);
            EditorApplication.quitting += () => host.OnDomainEnd(ProfileEndReason.EditorQuit);
        }
    }
}
