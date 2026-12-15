using System;
using System.Threading.Tasks;

using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Tells whether a recording that has just started will miss frames because Unity updates too slowly behind other
    /// windows. The caller can then bring Unity to the front for that recording only.
    /// Why measured on every recording: the wake-ups of RecordingEditorWaker are enough on some Unity versions and have
    /// no effect on others, and Run In Background can be on while the game still runs slowly.
    /// </summary>
    internal static class RecordingBackgroundThrottle
    {
        private const int WindowMilliseconds = 250;

        // More than one window, so a single slow moment such as the encoder's first frame does not decide.
        private const int WindowCount = 4;

        // Below 1 because a woken Editor reaches 97 to 98 percent of the frame rate, and not much lower because a slowed
        // one reaches about a third of 30 fps.
        private const double RequiredShareOfFrameRate = 0.8;

        /// <summary>
        /// <paramref name="gameFrameRateLimit"/> is the limit the running game set for itself, zero or less for none.
        /// <paramref name="waitForUpdates"/> gets a number of Editor updates and a time limit in milliseconds, and tells
        /// whether the updates came in time.
        /// </summary>
        internal static async Task<bool> IsThrottledAsync(
            IEditorFocusStateProvider focusState,
            int frameRate,
            int gameFrameRateLimit,
            Func<int, int, Task<bool>> waitForUpdates)
        {
            Debug.Assert(focusState != null, "focusState must not be null");
            Debug.Assert(frameRate > 0, "frameRate must be positive");
            Debug.Assert(waitForUpdates != null, "waitForUpdates must not be null");

            if (focusState.IsFocused || focusState.IsBatchMode)
            {
                return false;
            }

            int reachableFrameRate = gameFrameRateLimit > 0 ? Math.Min(frameRate, gameFrameRateLimit) : frameRate;
            // One more than the intervals to measure: the first update can come right after the wait starts.
            int updates = (int)Math.Ceiling(
                reachableFrameRate * RequiredShareOfFrameRate * WindowMilliseconds / 1000.0) + 1;
            for (int window = 0; window < WindowCount; window++)
            {
                if (await waitForUpdates(updates, WindowMilliseconds).ConfigureAwait(false))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
