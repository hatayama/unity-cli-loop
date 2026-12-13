using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads whether the Unity Editor is the active application, and whether it runs in batch mode, where focus
    /// does not apply.
    /// </summary>
    public interface IEditorFocusStateProvider
    {
        bool IsFocused { get; }

        bool IsBatchMode { get; }
    }

    /// <summary>
    /// Reads the current focus state from the Unity Editor API.
    /// </summary>
    public sealed class EditorFocusStateProvider : IEditorFocusStateProvider
    {
        public bool IsFocused => EditorApplication.isFocused;

        public bool IsBatchMode => UnityEngine.Application.isBatchMode;
    }
}
