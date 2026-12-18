namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Keeps a recording attached to the Play Mode audio while the AudioListener can change.
    /// </summary>
    internal interface IPlayModeAudioCapture
    {
        /// <summary>
        /// Called every recording tick: reattaches to the active AudioListener when the one in use is gone or disabled.
        /// </summary>
        void Tick();

        /// <summary>
        /// Detaches from the AudioListener; nothing more is captured.
        /// </summary>
        void Stop();
    }
}
