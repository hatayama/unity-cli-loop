using UnityEditor;
using UnityEditor.Scripting.ScriptCompilation;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Tells a script compile that is running apart from one Unity has accepted but not started.
    /// Why internal API: EditorApplication.isCompiling is true for both, and only Unity's compilation
    /// interface reports whether a compile task has actually started.
    /// </summary>
    public static class CompilationProgressBridge
    {
        /// <summary>
        /// True when Unity reports a compile that has not started yet: requested, and no compile task or
        /// assembly builder is running. A compile requested in Play Mode stays here until Play Mode ends when
        /// Script Changes While Playing is Recompile After Finished Playing.
        /// </summary>
        public static bool IsCompilePendingStart()
        {
            return EditorApplication.isCompiling && !EditorCompilationInterface.IsCompilationInProgress();
        }
    }
}
