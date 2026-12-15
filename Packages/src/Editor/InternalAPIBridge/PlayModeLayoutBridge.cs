using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Reaches the state by which Unity decides whether Play Mode still needs its window layout: focusing a Play Mode
    /// view, or opening a Game view when there is none.
    /// </summary>
    public static class PlayModeLayoutBridge
    {
        /// <summary>
        /// Tells Unity that the windows are already laid out for Play Mode, so it skips that step until Play Mode
        /// pauses or stops.
        /// </summary>
        public static void MarkLaidOutForPlayMode()
        {
            WindowFocusState.instance.m_CurrentlyInPlayMode = true;
        }
    }
}
