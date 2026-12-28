using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A finished measurement of frames: the numbers and how they came about. This is what is kept for --compare.
    /// </summary>
    internal sealed class ProfileMeasurement
    {
        public string MeasuredAt { get; set; }

        public ProfileConditions Conditions { get; set; }

        public ProfileNumbers Numbers { get; set; }
    }

    /// <summary>
    /// What a reader has to know about how the measurement ran, beside the numbers.
    /// </summary>
    internal sealed class ProfileRun
    {
        internal ProfileRun(double measuredSeconds, ProfileCoverage coverage, IReadOnlyList<string> notes)
        {
            MeasuredSeconds = measuredSeconds;
            Coverage = coverage ?? throw new ArgumentNullException(nameof(coverage));
            Notes = notes ?? throw new ArgumentNullException(nameof(notes));
        }

        internal double MeasuredSeconds { get; }

        internal ProfileCoverage Coverage { get; }

        /// <summary>Whole sentences about what happened to the measurement.</summary>
        internal IReadOnlyList<string> Notes { get; }
    }

    /// <summary>
    /// How much of the measured time the read frames cover. The Profiler keeps a limited number of frames, and hands the
    /// last ones over late.
    /// </summary>
    internal sealed class ProfileCoverage
    {
        // A few frames at either end are always missing, so only a clear gap is worth a word.
        private const double CompleteShare = 0.95;
        private const int FramesMissingAtTheEnds = 3;

        private ProfileCoverage(double seconds, double missingAtStart, double missingAtEnd, bool isComplete)
        {
            Seconds = seconds;
            IsComplete = isComplete;
            HasTheLastFrames = missingAtStart >= missingAtEnd;
        }

        internal double Seconds { get; }

        internal bool IsComplete { get; }

        /// <summary>Whether the first frames are the missing ones.</summary>
        internal bool HasTheLastFrames { get; }

        /// <summary>
        /// Compares the read frames with the measured span. All times are in seconds of the same clock.
        /// </summary>
        internal static ProfileCoverage Of(
            (double start, double end) measured, (double start, double end) read, int gameFrames, int readFrames)
        {
            double seconds = read.end - read.start;
            bool isComplete = readFrames + FramesMissingAtTheEnds >= gameFrames
                || seconds >= (measured.end - measured.start) * CompleteShare;
            return new ProfileCoverage(seconds, read.start - measured.start, measured.end - read.end, isComplete);
        }
    }
}
