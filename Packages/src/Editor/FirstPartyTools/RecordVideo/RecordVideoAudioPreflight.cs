namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Decides whether a record-video start with --audio can record sound, and says why not when it cannot.
    /// Every check runs before the output file exists, so a refusal leaves nothing behind.
    /// </summary>
    internal static class RecordVideoAudioPreflight
    {
        internal const string WindowRecordingMessage =
            "--audio records the Play Mode audio, so it cannot be combined with --window-name.";

        internal const string MissingModuleMessage =
            "--audio needs Unity's Audio module (com.unity.modules.audio). "
            + "Enable it in the Package Manager under Built-in, or record without --audio.";

        internal const string NoListenerMessage =
            "--audio found no enabled AudioListener in the loaded scenes, so there is no Play Mode audio to record.";

        internal const string PausedMessage =
            "--audio cannot start while Play Mode is paused, because Unity's audio stands still with it. "
            + "Resume first with control-play-mode --action Resume.";

        internal const string StoppedMixerMessage =
            "--audio found Unity's audio stopped: its clock did not advance. "
            + "Check that Disable Unity Audio is off in Project Settings > Audio.";

        internal const string FasterThanRealtimeMessage =
            "--audio found Unity mixing audio faster than real time, which it does when there is no sound device "
            + "(as in a Linux container), so the sound could not line up with the video. "
            + "Start a virtual sound device first, for example a PulseAudio null sink.";

        /// <summary>
        /// Checks what the arguments and the build decide; null when recording audio can go on.
        /// Runs before the Play Mode check, because neither answer depends on Play Mode.
        /// </summary>
        internal static string CheckParameters(bool audio, bool isWindowRecording, bool audioModuleAvailable)
        {
            if (!audio)
            {
                return null;
            }

            if (isWindowRecording)
            {
                return WindowRecordingMessage;
            }

            if (!audioModuleAvailable)
            {
                return MissingModuleMessage;
            }

            return null;
        }

        internal static string DescribeListenerWithSource(string gameObjectName)
        {
            return $"--audio cannot record from '{gameObjectName}': that GameObject has both an AudioListener "
                + "and an AudioSource, and Unity refuses an audio filter on such an object. "
                + "Move the AudioSource to a child object, or record without --audio.";
        }

        internal static string DescribeClockState(AudioMixingClockState state, bool isPlayModePaused)
        {
            switch (state)
            {
                case AudioMixingClockState.Stopped:
                    return isPlayModePaused ? PausedMessage : StoppedMixerMessage;
                case AudioMixingClockState.FasterThanRealtime:
                    return FasterThanRealtimeMessage;
                default:
                    return null;
            }
        }
    }
}
