using System;
using System.Threading;

using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Wakes the Editor once per output frame until disposed, so a recording keeps its frame rate while Unity is
    /// behind other applications.
    /// Why needed: an unfocused Editor runs its update about 10 times a second in Edit Mode, and in Play Mode with
    /// Run In Background off, so a 30 fps recording would capture every third frame and miss short glitches.
    /// Why a timer thread: a wake-up sent from the main thread does not bring the next update forward.
    /// Why not bring Unity to the front instead: that takes the screen away from what the user is doing.
    /// </summary>
    internal sealed class RecordingEditorWaker : IDisposable
    {
        private readonly Timer _timer;

        internal RecordingEditorWaker(int frameRate, Action wakeEditor)
        {
            Debug.Assert(wakeEditor != null, "wakeEditor must not be null");

            int intervalMilliseconds = IntervalMilliseconds(frameRate);
            _timer = new Timer(_ => wakeEditor(), null, intervalMilliseconds, intervalMilliseconds);
        }

        internal static int IntervalMilliseconds(int frameRate)
        {
            Debug.Assert(frameRate > 0 && frameRate <= 1000, "frameRate must be between 1 and 1000");

            return 1000 / frameRate;
        }

        public void Dispose()
        {
            _timer.Dispose();
        }
    }
}
