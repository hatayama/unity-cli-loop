namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The audio side of one recording: keeps the capture attached, lines its audio up with the frames,
    /// and holds the summary once the recording stops.
    /// </summary>
    internal sealed class RecordingAudio
    {
        private const int Channels = 2;

        private readonly int _sampleRate;
        private readonly IPlayModeAudioCapture _capture;
        private readonly RecordingAudioTimeline _timeline;
        private readonly RecordingAudioLoudness _loudness;
        private RecordedAudioSummary _finishedSummary;

        internal RecordingAudio(
            int sampleRate,
            IPlayModeAudioCapture capture,
            RecordingAudioTimeline timeline,
            RecordingAudioLoudness loudness)
        {
            _sampleRate = sampleRate;
            _capture = capture;
            _timeline = timeline;
            _loudness = loudness;
        }

        /// <summary>
        /// The final summary after Finish; while recording, only the track's sample rate and channels,
        /// because the sound stretches are worked out when the recording stops.
        /// </summary>
        internal RecordedAudioSummary Summary => _finishedSummary ?? new RecordedAudioSummary
        {
            SampleRate = _sampleRate,
            Channels = Channels
        };

        internal void Tick()
        {
            _capture.Tick();
        }

        internal void OnSlot(bool encoded)
        {
            _timeline.OnSlot(encoded);
        }

        internal void Advance(double elapsedSeconds)
        {
            _timeline.Pump(elapsedSeconds);
        }

        /// <summary>
        /// Detaches the capture and writes the rest of the encoded frames' audio. Call before the encoder closes.
        /// </summary>
        internal void Finish()
        {
            if (_finishedSummary != null)
            {
                return;
            }

            _capture.Stop();
            _timeline.Finish();
            _finishedSummary = _loudness.Summarize(
                _timeline.SilenceInsertedSeconds,
                _timeline.RejectedSeconds,
                _timeline.DiscardedSeconds);
        }

        /// <summary>
        /// Detaches the capture when a start fails before any session owns this audio.
        /// </summary>
        internal void Abandon()
        {
            _capture.Stop();
        }
    }
}
