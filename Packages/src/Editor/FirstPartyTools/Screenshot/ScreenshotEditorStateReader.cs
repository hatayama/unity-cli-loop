using UnityEditor;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads Editor Play Mode state for capture-mode auto resolution and the paused-capture Warning.
    /// </summary>
    internal interface IScreenshotEditorStateReader
    {
        bool IsPlaying { get; }
        bool IsPaused { get; }
        bool IsBatchMode { get; }
        bool HasPlayModeView { get; }
    }

    /// <summary>
    /// Reads the state of the running Editor.
    /// </summary>
    internal sealed class ScreenshotEditorStateReader : IScreenshotEditorStateReader
    {
        public bool IsPlaying => EditorApplication.isPlaying;
        public bool IsPaused => EditorApplication.isPaused;
        public bool IsBatchMode => UnityEngine.Application.isBatchMode;
        public bool HasPlayModeView => PlayModeViewSwitchBridge.GetMainViewKind() != PlayModeViewKind.None;
    }
}
