namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The audio side of one recording: keeps the capture attached, lines its audio up with the frames,
    /// and holds the summary once the recording stops.
    /// </summary>
    internal sealed class RecordingAudio
    {
        private readonly IPlayModeAudioCapture _capture;
        private readonly RecordingAudioTimeline _timeline;
        private readonly RecordingAudioLoudness _loudness;

        internal RecordingAudio(
            IPlayModeAudioCapture capture,
            RecordingAudioTimeline timeline,
            RecordingAudioLoudness loudness)
        {
            _capture = capture;
            _timeline = timeline;
            _loudness = loudness;
        }

        /// <summary>
        /// Null until Finish: the sound is measured when the recording stops, and an unfinished summary would
        /// claim there was none.
        /// </summary>
        internal RecordedAudioSummary Summary { get; private set; }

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
            if (Summary != null)
            {
                return;
            }

            _capture.Stop();
            _timeline.Finish();
            Summary = _loudness.Summarize(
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
