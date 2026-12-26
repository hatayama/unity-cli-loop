using System.Collections.Generic;
using Newtonsoft.Json;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Carries the response data returned by the record-video tool.
    /// </summary>
    public sealed class RecordVideoResponse : UnityCliLoopToolResponse
    {
        public string Message { get; set; } = "";

        public string Action { get; set; } = "";

        public bool IsRecording { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string OutputPath { get; set; }

        public int Width { get; set; }

        public int Height { get; set; }

        public int FrameRate { get; set; }

        public int EncodedFrameCount { get; set; }

        public int SkippedFrameCount { get; set; }

        public double ElapsedSeconds { get; set; }

        /// <summary>
        /// Set by a successful start only: whether Unity updates too slowly behind other windows to keep the frame rate.
        /// The one-shot of the CLI reads it to decide whether to bring Unity to the front.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? ThrottledInBackground { get; set; }

        /// <summary>
        /// Set by a successful start only, when an odd-sized source was padded to the even size H.264 needs.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string SizeNote { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string StoppedBy { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Quality { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string AnalysisPath { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string BurstSheetPath { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? BurstSheetColumns { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string BurstAnchor { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<SheetFrame> BurstFrames { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string TimelineSheetPath { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? TimelineSheetColumns { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<SheetFrame> TimelineFrames { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<double> MarkSeconds { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public FrameChangeSummary FrameChange { get; set; }

        /// <summary>
        /// The recorded audio; only present when the recording was started with --audio.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RecordedAudioSummary Audio { get; set; }

        /// <summary>
        /// Pixels the --track band adds below the game image; Height includes them. Only with --track.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? TrackBandHeight { get; set; }

        /// <summary>
        /// One summary per --track spec of a stopped recording, in order. Only with --track.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<RecordingTrackSummary> Tracks { get; set; }
    }
}
