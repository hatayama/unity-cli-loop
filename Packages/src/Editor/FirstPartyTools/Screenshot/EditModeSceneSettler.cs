using System.Threading;
using System.Threading.Tasks;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;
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
        /// Lets the components that run in Edit Mode take the Game view's size and the latest edits, and gives Editor scripts
        /// some ticks to react to that. Must start on the editor main thread, outside Play Mode; the caller switches back to
        /// that thread afterwards.
        /// </summary>
        /// <returns>False when the Editor frames for it did not come in time</returns>
        internal static async Task<bool> SettleAsync(int frameWaitTimeoutMilliseconds, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            SynchronizationContext editorContext =
                CapturedEditorSynchronizationContext.RequireCurrent("Edit Mode scene settling");
            // Why the size first and then an update: outside Play Mode components such as CanvasScaler take a new screen size or
            // an edit only in an update of the scenes.
            // Why not ask Unity for the update: an Editor whose window is in the background may not run it before the capture,
            // and the UI of a camera in a scene that was not updated since it was opened is not drawn at all.
            OffscreenGameRender.PrepareLayoutSize();
            SceneUpdateBridge.UpdateOpenScenes();
            bool framesReady = await EditorFrameWaiter.WaitFramesOrTimeoutAsync(
                WaitFrames,
                frameWaitTimeoutMilliseconds,
                ct).ConfigureAwait(false);
            if (!framesReady)
            {
                return false;
            }

            await CapturedEditorSynchronizationContext.SwitchTo(editorContext, ct);
            // Why again: what the scripts did in these ticks reaches the picture only with another update.
            // Why not once the game runs: the update would be a frame of it, and it keeps its scenes up to date by itself.
            if (!EditorApplication.isPlaying)
            {
                SceneUpdateBridge.UpdateOpenScenes();
            }

            return true;
        }
    }
}
