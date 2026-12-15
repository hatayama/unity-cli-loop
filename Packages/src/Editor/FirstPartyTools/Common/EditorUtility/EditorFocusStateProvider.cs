using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads whether the Unity Editor is the active application, and what decides whether losing focus slows it:
    /// batch mode and Run In Background.
    /// </summary>
    public interface IEditorFocusStateProvider
    {
        bool IsFocused { get; }

        bool IsBatchMode { get; }

        bool RunsInBackground { get; }
    }

    /// <summary>
    /// Reads the current focus state from the Unity Editor API.
    /// </summary>
    public sealed class EditorFocusStateProvider : IEditorFocusStateProvider
    {
        public bool IsFocused => EditorApplication.isFocused;

        public bool IsBatchMode => UnityEngine.Application.isBatchMode;

        public bool RunsInBackground => UnityEngine.Application.runInBackground;
    }
}
