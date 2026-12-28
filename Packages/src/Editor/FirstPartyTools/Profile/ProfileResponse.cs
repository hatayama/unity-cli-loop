using System.Collections.Generic;
using Newtonsoft.Json;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Carries the response data returned by the profile tool.
    /// </summary>
    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public sealed class ProfileResponse : UnityCliLoopToolResponse
    {
        public string Message { get; set; } = "";

        /// <summary>
        /// Set by a start only, when Unity updates too slowly behind other windows. The one-shot of the CLI reads it to
        /// decide whether to bring Unity to the front.
        /// </summary>
        public bool? ThrottledInBackground { get; set; }

        public double? MedianMs { get; set; }

        public double? P95Ms { get; set; }

        public double? WorstMs { get; set; }

        /// <summary>The average garbage per frame of the whole game, on the main thread.</summary>
        public long? GarbageBytesPerFrame { get; set; }

        /// <summary>The previous measurement. Only with --compare.</summary>
        public ProfileBefore Before { get; set; }

        public List<SlowFrameEntry> SlowFrames { get; set; }

        public List<TimeEntry> MostTimePerFrame { get; set; }

        public List<GarbageEntry> MostGarbagePerFrame { get; set; }

        /// <summary>The lines of the measured method. Only with --lines, in place of the frame numbers.</summary>
        public List<LineEntry> Lines { get; set; }
    }

    /// <summary>
    /// The numbers of the measurement that --compare compares with.
    /// </summary>
    public sealed class ProfileBefore
    {
        public string MeasuredAt { get; set; }

        public int Frames { get; set; }

        public int SlowFrameCount { get; set; }

        public double MedianMs { get; set; }

        public double P95Ms { get; set; }

        public double WorstMs { get; set; }

        public long GarbageBytesPerFrame { get; set; }
    }

    /// <summary>
    /// The slow frames with the same cause. The Before values are those of the previous measurement; an entry with zero
    /// Frames was slow then and is not any more.
    /// </summary>
    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public sealed class SlowFrameEntry
    {
        public string Cause { get; set; }

        public int Frames { get; set; }

        public double? MedianMs { get; set; }

        public double? WorstMs { get; set; }

        public int? BeforeFrames { get; set; }

        public double? BeforeMedianMs { get; set; }

        public double? BeforeWorstMs { get; set; }
    }

    /// <summary>
    /// The average time per frame an item took itself.
    /// </summary>
    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public sealed class TimeEntry
    {
        public string Name { get; set; }

        public double Ms { get; set; }

        public double? BeforeMs { get; set; }
    }

    /// <summary>
    /// The average garbage per frame of a method. At is the place that allocates, only with --allocations.
    /// </summary>
    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public sealed class GarbageEntry
    {
        public string Name { get; set; }

        public string At { get; set; }

        public long Bytes { get; set; }
    }

    /// <summary>
    /// The time of one source line over the whole measurement.
    /// </summary>
    public sealed class LineEntry
    {
        public string At { get; set; }

        public string Code { get; set; }

        /// <summary>Percent of the time of all measured lines.</summary>
        public double Share { get; set; }

        public double Ms { get; set; }

        public long Runs { get; set; }
    }
}
