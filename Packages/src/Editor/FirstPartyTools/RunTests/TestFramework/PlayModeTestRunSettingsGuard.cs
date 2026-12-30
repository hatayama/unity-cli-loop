#if ULOOP_HAS_TEST_FRAMEWORK
using System.Linq;
using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Keeps the project settings that a PlayMode test run changes for its own time out of the files of the project.
    /// Why: the Test Framework saves all changed assets before it enters Play Mode. The files would keep the changed
    /// settings after the run, as an edit that nobody made and that counts as a change for the next affected run.
    /// </summary>
    internal sealed class PlayModeTestRunSettingsGuard : AssetModificationProcessor
    {
        private static readonly string[] SettingsFiles =
        {
            // The Enter Play Mode options, which DomainReloadDisableScope changes.
            "ProjectSettings/EditorSettings.asset",
            // Run In Background, which the Test Framework changes; older versions do so ahead of that save.
            "ProjectSettings/ProjectSettings.asset"
        };

        /// <summary>
        /// Whether such a run is going on. A domain reload ends it early, which is fine: Unity reloads only when it
        /// enters Play Mode, and that comes after the save.
        /// </summary>
        // Why static: Unity creates no instance of this class, it only calls the method below.
        internal static bool IsActive { get; set; }

        /// <summary>
        /// Unity calls this before a save, with the files it is about to write, and writes those that come back. The
        /// others wait for the next save.
        /// </summary>
        internal static string[] OnWillSaveAssets(string[] paths)
        {
            return IsActive ? paths.Except(SettingsFiles).ToArray() : paths;
        }
    }
}
#endif
