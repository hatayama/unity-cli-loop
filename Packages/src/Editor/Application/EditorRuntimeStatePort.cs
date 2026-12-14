namespace io.github.hatayama.UnityCliLoop.Application
{
    /// <summary>
    /// Reads live Unity Editor runtime state so Application code can consult compile/update/play-mode
    /// state without depending on Editor platform types directly.
    /// </summary>
    public interface IEditorRuntimeStatePort
    {
        bool IsCompiling { get; }

        /// <summary>
        /// True when Unity has accepted a script compile that has not started yet (IsCompiling is also true).
        /// </summary>
        bool IsCompilePendingStart { get; }
        bool IsUpdating { get; }
        bool IsPlaying { get; }
        bool IsPaused { get; }
    }
}
