using UnityEditor;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    // Owns the EditorApplication event subscriptions that used to live in Application, so Application
    // stays free of UnityEditor while UnityCliLoopEditorStateSnapshot keeps caching the latest play and
    // compile state.
    /// <summary>
    /// Keeps <see cref="UnityCliLoopEditorStateSnapshot"/> refreshed from Editor update and play-mode events.
    /// </summary>
    internal static class EditorRuntimeStateSnapshotSubscriber
    {
        private static bool _wasCompiling;
        private static bool _wasCompilationFailed;

        internal static void InitializeForEditorStartup()
        {
            // Why read at startup: a compile that failed before this domain loaded raised no compile event here,
            // and its errors are only in the Console.
            _wasCompiling = EditorApplication.isCompiling;
            _wasCompilationFailed = EditorUtility.scriptCompilationFailed;
            RecountCompileErrors(_wasCompilationFailed);
            EditorApplication.update -= RefreshFromEditor;
            EditorApplication.update += RefreshFromEditor;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            RefreshFromEditor();
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            RefreshFromEditor();
        }

        private static void RefreshFromEditor()
        {
            UnityCliLoopEditorStateSnapshot.SetPlayState(
                EditorApplication.isPlaying,
                EditorApplication.isPaused);
            bool isCompiling = EditorApplication.isCompiling;
            UnityCliLoopEditorStateSnapshot.SetCompileState(
                isCompiling,
                PlayModeHeldCompile.IsHeld(),
                EditorApplication.isUpdating);

            bool isCompilationFailed = EditorUtility.scriptCompilationFailed;
            if (CompileErrorRecountPolicy.ShouldRecount(_wasCompiling, isCompiling, _wasCompilationFailed, isCompilationFailed))
            {
                RecountCompileErrors(isCompilationFailed);
            }

            _wasCompiling = isCompiling;
            _wasCompilationFailed = isCompilationFailed;
        }

        private static void RecountCompileErrors(bool isCompilationFailed)
        {
            int count = isCompilationFailed ? new ConsoleLogRetriever().CountScriptCompileErrors() : 0;
            UnityCliLoopEditorStateSnapshot.SetCompileErrorCount(count);
        }
    }
}
