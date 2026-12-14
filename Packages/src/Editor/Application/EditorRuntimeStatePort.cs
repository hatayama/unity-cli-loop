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
        /// True when Unity holds an accepted script compile until Play Mode ends: Unity is playing, the compile has
        /// not started, and Script Changes While Playing is Recompile After Finished Playing (IsCompiling is also true).
        /// </summary>
        bool IsCompileHeldUntilPlayModeEnds { get; }
        bool IsUpdating { get; }
        bool IsPlaying { get; }
        bool IsPaused { get; }
    }
}
