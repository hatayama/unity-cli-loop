namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Takes interleaved stereo samples for the recording's audio track.
    /// </summary>
    internal interface IAudioSampleSink
    {
        /// <summary>
        /// Writes the first frameCount stereo frames of interleaved; returns false when the track refused them.
        /// </summary>
        bool AddSamples(float[] interleaved, int frameCount);
    }
}
