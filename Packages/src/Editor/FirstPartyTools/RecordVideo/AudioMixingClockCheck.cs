using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// How Unity's audio mixer is running compared with the wall clock.
    /// </summary>
    internal enum AudioMixingClockState
    {
        Realtime,
        Stopped,
        FasterThanRealtime
    }

    /// <summary>
    /// Measures whether Unity mixes audio in real time, which a recording needs to line sound up with video.
    /// </summary>
    internal static class AudioMixingClockCheck
    {
        private const int MeasureMilliseconds = 200;

        // Linux was seen starting at 0.71 of real time; only a clock that barely moves counts as stopped.
        private const double StoppedBelowRatio = 0.25;

        // Without a sound device Linux mixes about 330 times faster, far past any scheduling jitter.
        private const double FasterAboveRatio = 3.0;

        internal static AudioMixingClockState Classify(double dspElapsedSeconds, double wallElapsedSeconds)
        {
            Debug.Assert(wallElapsedSeconds > 0, "The wall clock must advance while measuring.");
            double ratio = dspElapsedSeconds / wallElapsedSeconds;
            if (ratio < StoppedBelowRatio)
            {
                return AudioMixingClockState.Stopped;
            }

            if (ratio > FasterAboveRatio)
            {
                return AudioMixingClockState.FasterThanRealtime;
            }

            return AudioMixingClockState.Realtime;
        }

        /// <summary>
        /// Reads both clocks on the main thread, waits, and reads them again there. Ends on the main thread.
        /// </summary>
        internal static async Task<AudioMixingClockState> MeasureAsync(
            Func<double> dspClock,
            Func<double> wallClock,
            CancellationToken ct)
        {
            double dspStart = dspClock();
            double wallStart = wallClock();
            await TimerDelay.Wait(MeasureMilliseconds, ct).ConfigureAwait(false);
            await MainThreadSwitcher.SwitchToMainThread(ct);

            // The wall clock is read again here, so a late return to the main thread does not skew the ratio.
            return Classify(dspClock() - dspStart, wallClock() - wallStart);
        }
    }
}
