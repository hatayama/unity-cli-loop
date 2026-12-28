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
    /// How much of the measured time the read frames cover. The Profiler hands the last ones over late.
    /// </summary>
    internal sealed class ProfileCoverage
    {
        // A few frames at either end are always missing, so only a clear gap is worth a word.
        private const double CompleteShare = 0.95;
        private const int FramesMissingAtTheEnds = 3;

        private ProfileCoverage(double seconds, bool isComplete)
        {
            Seconds = seconds;
            IsComplete = isComplete;
        }

        internal double Seconds { get; }

        internal bool IsComplete { get; }

        /// <summary>
        /// Compares the read frames with the measured time.
        /// </summary>
        internal static ProfileCoverage Of(double measuredSeconds, double readSeconds, int gameFrames, int readFrames)
        {
            bool isComplete = readFrames + FramesMissingAtTheEnds >= gameFrames
                || readSeconds >= measuredSeconds * CompleteShare;
            return new ProfileCoverage(readSeconds, isComplete);
        }
    }
}
