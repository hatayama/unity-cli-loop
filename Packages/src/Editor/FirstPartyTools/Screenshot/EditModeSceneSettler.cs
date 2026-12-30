using System.Threading;
using System.Threading.Tasks;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Brings the open scenes up to date with edits made outside Play Mode, so that a capture shows them.
    /// </summary>
    internal static class EditModeSceneSettler
    {
        private const int WaitFrames = 2;

        /// <summary>
        /// Lets the components that run in Edit Mode take the Game view's size and the latest edits. Must start on the
        /// editor main thread; the caller switches back to it afterwards.
        /// </summary>
        /// <returns>False when the Editor frames for it did not come in time</returns>
        internal static async Task<bool> SettleAsync(int frameWaitTimeoutMilliseconds, CancellationToken ct)
        {
            // Why the size first and then a player loop update: outside Play Mode components such as CanvasScaler take a new
            // screen size or an edit only in an update, which Unity runs on request there.
            OffscreenGameRender.PrepareLayoutSize();
            EditorApplication.QueuePlayerLoopUpdate();
            return await EditorFrameWaiter.WaitFramesOrTimeoutAsync(
                WaitFrames,
                frameWaitTimeoutMilliseconds,
                ct).ConfigureAwait(false);
        }
    }
}
