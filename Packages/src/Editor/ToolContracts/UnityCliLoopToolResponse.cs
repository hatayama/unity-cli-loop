namespace io.github.hatayama.UnityCliLoop.ToolContracts
{
    /// <summary>
    /// Base response class for Unity CLI tool responses.
    /// </summary>
    public abstract class UnityCliLoopToolResponse
    {
        /// <summary>
        /// What became of saved script edits, set by the code that executes the tool and not by the
        /// tool. Left out when there is nothing to say.
        /// </summary>
        public SavedEditsReport SavedEdits { get; set; }

        public bool Success { get; set; } = true;

        public bool ShouldSerializeSavedEdits()
        {
            return SavedEdits != null;
        }
    }

    public interface IUnityCliLoopTimingResponse
    {
        bool EmitsTimingsInJsonResponse { get; }

        void AddTiming(string timing);
    }
}
