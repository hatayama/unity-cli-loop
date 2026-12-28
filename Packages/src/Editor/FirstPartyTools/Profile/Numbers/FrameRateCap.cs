using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Says how long to wait after a frame so that the frames do not come faster than a limit on average, nor faster than
    /// what consumes them can take.
    /// </summary>
    internal sealed class FrameRateCap
    {
        // Slow frames may be followed by faster ones to catch up, but only for a moment: the limit protects what consumes
        // the frames, and that cannot save up time.
        private const double MostCatchUpSeconds = 0.1;

        // Two or three frames are always on their way.
        private const int FramesOnTheWay = 30;

        // The wait grows with every further frame, so it finds the pace of any consumer. It stays short enough for the
        // Editor to answer, also when nothing is consumed any more.
        private const int WaitMillisecondsPerFrameBehind = 10;
        private const int LongestWaitMilliseconds = 100;

        private readonly double _secondsPerFrame;
        private double _nextFrameSeconds;

        internal FrameRateCap(double framesPerSecond, double nowSeconds)
        {
            if (!(framesPerSecond > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(framesPerSecond), framesPerSecond, "The limit must be positive.");
            }

            _secondsPerFrame = 1.0 / framesPerSecond;
            _nextFrameSeconds = nowSeconds;
        }

        /// <summary>
        /// Counts a frame that ends now and returns the whole milliseconds to wait before the next one. A shorter wait is
        /// left for later, because a thread cannot sleep that short. <paramref name="framesBehind"/> is the number of frames
        /// that are not consumed yet.
        /// </summary>
        internal int CountFrame(double nowSeconds, int framesBehind)
        {
            _nextFrameSeconds = Math.Max(_nextFrameSeconds, nowSeconds - MostCatchUpSeconds) + _secondsPerFrame;
            int waitForTheLimit = (int)((_nextFrameSeconds - nowSeconds) * 1000.0);
            int waitForTheConsumer = Math.Min(
                LongestWaitMilliseconds, (framesBehind - FramesOnTheWay) * WaitMillisecondsPerFrameBehind);
            return Math.Max(0, Math.Max(waitForTheLimit, waitForTheConsumer));
        }
    }
}
