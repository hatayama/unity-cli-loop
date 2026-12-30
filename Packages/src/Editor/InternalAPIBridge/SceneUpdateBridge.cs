using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Updates the open scenes outside Play Mode at once, while Unity itself does it some time after it was asked to.
    /// </summary>
    public static class SceneUpdateBridge
    {
        /// <summary>
        /// Runs one update: Screen takes the size of the Game view, components that run in Edit Mode get their Update, and the
        /// UI of cameras becomes drawable. Must run on the editor main thread, outside Play Mode, where it would be a frame of
        /// the game, and outside another update, in which Unity ignores it.
        /// </summary>
        public static void UpdateOpenScenes()
        {
            // Why ask first: the second call does nothing when no update is due.
            EditorApplication.QueuePlayerLoopUpdate();
            EditorApplication.UpdateSceneIfNeeded();
        }
    }
}
