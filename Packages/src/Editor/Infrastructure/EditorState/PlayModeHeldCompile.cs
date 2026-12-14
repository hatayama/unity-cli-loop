using UnityEditor;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Tells whether Unity holds an accepted script compile until Play Mode ends.
    /// </summary>
    internal static class PlayModeHeldCompile
    {
        // Unity's EditorPrefs entry behind Preferences > General > Script Changes While Playing, and its value for
        // Recompile After Finished Playing. Restated from the compile tool because Infrastructure may not reference
        // a tool assembly.
        private const string ScriptCompilationDuringPlayEditorPrefsKey = "ScriptCompilationDuringPlay";
        private const int RecompileAfterFinishedPlaying = 1;

        /// <summary>
        /// Answers for the current Editor.
        /// </summary>
        internal static bool IsHeld()
        {
            return IsHeldForState(
                EditorApplication.isPlaying,
                CompilationProgressBridge.IsCompilePendingStart(),
                EditorPrefs.GetInt(ScriptCompilationDuringPlayEditorPrefsKey, 0));
        }

        /// <summary>
        /// Answers for the given Editor state. <paramref name="scriptCompilationDuringPlay"/> is the stored value of
        /// Script Changes While Playing.
        /// </summary>
        internal static bool IsHeldForState(bool isPlaying, bool isCompilePendingStart, int scriptCompilationDuringPlay)
        {
            // Why the setting and not only "accepted but not started": under the other two settings a compile
            // requested in Play Mode starts at once or ends Play Mode itself, so one that has not started there is
            // about to, and only Recompile After Finished Playing keeps it waiting for the rest of the Play session.
            return isPlaying
                && isCompilePendingStart
                && scriptCompilationDuringPlay == RecompileAfterFinishedPlaying;
        }
    }
}
