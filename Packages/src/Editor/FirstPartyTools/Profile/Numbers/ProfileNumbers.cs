using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The numbers of a finished measurement, not rounded and not cut to a few entries. It is also what the next
    /// measurement compares with, so it can be written to and read from a file.
    /// </summary>
    internal sealed class ProfileNumbers
    {
        public int Frames { get; set; }

        public int SlowFrameCount { get; set; }

        public double MedianMs { get; set; }

        public double P95Ms { get; set; }

        public double WorstMs { get; set; }

        /// <summary>The average garbage per frame of everything together.</summary>
        public double GarbageBytes { get; set; }

        /// <summary>Most time first.</summary>
        public List<SlowFrameCause> SlowFrames { get; set; } = new List<SlowFrameCause>();

        /// <summary>Most time first.</summary>
        public List<TimePerFrame> Times { get; set; } = new List<TimePerFrame>();

        /// <summary>Most garbage first.</summary>
        public List<GarbagePerFrame> Garbage { get; set; } = new List<GarbagePerFrame>();
    }

    /// <summary>
    /// The slow frames that spent their time in the same place.
    /// </summary>
    internal sealed class SlowFrameCause
    {
        public string Cause { get; set; }

        /// <summary>The innermost method of the project in the cause, as <c>--lines</c> takes it, or null.</summary>
        public string LinesTarget { get; set; }

        public int Frames { get; set; }

        public double MedianMs { get; set; }

        public double WorstMs { get; set; }

        public double TotalMs { get; set; }
    }

    /// <summary>
    /// The average time per frame an item took itself, without what it called.
    /// </summary>
    internal sealed class TimePerFrame
    {
        public string Name { get; set; }

        public double Milliseconds { get; set; }
    }

    /// <summary>
    /// The average garbage per frame of a method, or of one place in it when the places were recorded.
    /// </summary>
    internal sealed class GarbagePerFrame
    {
        public string Name { get; set; }

        /// <summary>The number the samples gave for the place, or zero.</summary>
        public ulong Site { get; set; }

        public double Bytes { get; set; }
    }
}
