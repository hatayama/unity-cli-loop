using System.Threading;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.ToolContracts
{
    /// <summary>
    /// Editor-domain coordination point that lets a command run on the scripts as they were saved
    /// last. The hot-reload tool owns it, and the code that executes the other tools asks through
    /// it, because it must not reference that tool.
    /// </summary>
    public static class SavedEditsCoordination
    {
        /// <summary>
        /// Set by the hot-reload startup. Null means the hot-reload tool has not initialized in
        /// this domain, so no save goes live by itself and there is nothing to wait for.
        /// </summary>
        public static ISavedEditsGate Gate { get; set; }
    }

    /// <summary>
    /// Brings saved script edits live before a command runs, and says in the response of the
    /// command what became of them.
    /// </summary>
    public interface ISavedEditsGate
    {
        /// <summary>
        /// Completes once the edits saved before this call are live or refused, and at once while
        /// saves do not go live by themselves. Call it on the Unity main thread before the code of
        /// the tool runs. Cancelling <paramref name="ct"/> ends the wait only: a reload that has
        /// started goes on.
        /// </summary>
        Task BringSavedEditsLiveAsync(string toolName, CancellationToken ct);

        /// <summary>
        /// What the response of <paramref name="toolName"/> has to say about saved edits, or null
        /// when there is nothing to say. Any thread may call it. Everything is said once, except
        /// for the edits that are still not live.
        /// </summary>
        SavedEditsReport TakeReport(string toolName);
    }
}
