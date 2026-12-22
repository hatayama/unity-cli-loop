using Newtonsoft.Json;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What one --track spec read over a whole recording. Value fields are omitted when no frame had a value;
    /// Min/Max exist only for integer and number tracks with at least one finite value. Values use the same
    /// wire form as the per-frame Values (non-finite numbers and integers beyond 2^53-1 as strings).
    /// </summary>
    public sealed class RecordingTrackSummary
    {
        public string Spec { get; set; }

        public string Label { get; set; }

        /// <summary>"integer", "number", "bool", "enum" or "string".</summary>
        public string ValueType { get; set; }

        public int ValueFrames { get; set; }

        public int MissingFrames { get; set; }

        public int NullFrames { get; set; }

        public int AmbiguousFrames { get; set; }

        public int ErrorFrames { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public object First { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public double? FirstSeconds { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public object Last { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public double? LastSeconds { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public object Min { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public double? MinSeconds { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public object Max { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public double? MaxSeconds { get; set; }

        /// <summary>The first read failure; present whenever ErrorFrames is above zero.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string FirstError { get; set; }
    }
}
