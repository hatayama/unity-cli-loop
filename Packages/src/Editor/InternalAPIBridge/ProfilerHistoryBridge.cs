using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// How many frames the Profiler keeps. The user's setting has an upper bound of its own; the history takes more.
    /// </summary>
    public static class ProfilerHistoryBridge
    {
        /// <summary>
        /// The number of frames the user set in the Preferences.
        /// </summary>
        public static int UserFrameLimit => ProfilerUserSettings.frameCount;

        /// <summary>
        /// Changes the number of kept frames for this Editor session without touching the user's setting. Frames over a
        /// lower limit go when the next frame is recorded.
        /// </summary>
        public static void SetFrameLimit(int frameCount)
        {
            Debug.Assert(frameCount > 0, "frameCount must be positive");

            ProfilerDriver.SetMaxFrameHistoryLength(frameCount);
        }
    }
}
