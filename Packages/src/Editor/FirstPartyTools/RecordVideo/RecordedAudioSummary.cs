using System.Collections.Generic;
using Newtonsoft.Json;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Describes the audio a record-video run wrote, so a caller that cannot listen can tell when sound played.
    /// </summary>
    public sealed class RecordedAudioSummary
    {
        public int SampleRate { get; set; }

        public int Channels { get; set; }

        public bool Silent { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public double? PeakDbfs { get; set; }

        public List<AudioSoundRange> SoundRanges { get; set; } = new List<AudioSoundRange>();

        public bool SoundRangesTruncated { get; set; }

        public double SilenceInsertedSeconds { get; set; }

        public double RejectedSeconds { get; set; }

        public double DiscardedSeconds { get; set; }
    }

    /// <summary>
    /// One stretch of the recording where sound played, in seconds since the recording started.
    /// </summary>
    public sealed class AudioSoundRange
    {
        public double StartSeconds { get; set; }

        public double EndSeconds { get; set; }

        public double PeakDbfs { get; set; }
    }
}
