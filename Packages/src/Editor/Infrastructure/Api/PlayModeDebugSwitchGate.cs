using UnityEditor;
using UnityEditor.Compilation;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Decides whether a switch to Debug Code Optimization must be refused because of Play Mode.
    /// </summary>
    internal static class PlayModeDebugSwitchGate
    {
        // Unity stores the 'Script Changes While Playing' preference under this EditorPrefs key, and
        // 0 is its 'Recompile And Continue Playing' choice, also Unity's default.
        private const string ScriptChangesWhilePlayingPrefsKey = "ScriptCompilationDuringPlay";
        private const int RecompileAndContinuePlayingValue = 0;

        internal static bool RefusesSwitchNow()
        {
            return RefusesSwitch(
                EditorApplication.isPlaying,
                EditorPrefs.GetInt(ScriptChangesWhilePlayingPrefsKey, RecompileAndContinuePlayingValue)
                    == RecompileAndContinuePlayingValue,
                CompilationPipeline.codeOptimization);
        }

        // Why refuse: the switch itself asks Unity to recompile, and the other settings either hold
        // that recompile until Play ends, keeping the Editor busy, or stop Play right away.
        internal static bool RefusesSwitch(bool isPlaying, bool recompilesWhilePlaying, CodeOptimization current)
        {
            return isPlaying && !recompilesWhilePlaying && current == CodeOptimization.Release;
        }
    }
}
