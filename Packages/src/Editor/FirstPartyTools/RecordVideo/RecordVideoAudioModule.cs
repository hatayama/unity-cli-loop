using System;
using System.Threading;
using System.Threading.Tasks;
#if ULOOP_HAS_AUDIO_MODULE
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;
#endif

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The only door from record-video to Unity's Audio module, so the rest compiles in projects without it.
    /// Without the module every member but IsAvailable throws: callers check IsAvailable first.
    /// </summary>
    internal static class RecordVideoAudioModule
    {
#if ULOOP_HAS_AUDIO_MODULE
        internal static bool IsAvailable => true;

        internal static int ReadOutputSampleRate()
        {
            return AudioSettings.outputSampleRate;
        }

        /// <summary>
        /// Builds the audio side of a recording whose encoded frames' audio goes to sink.
        /// </summary>
        internal static RecordingAudio CreateRecordingAudio(int sampleRate, int frameRate, IAudioSampleSink sink)
        {
            // Two seconds absorbs an Editor stall; one frame's audio is at most one second.
            AudioSampleRing ring = new AudioSampleRing(sampleRate * 2);
            RecordingAudioLoudness loudness = new RecordingAudioLoudness(sampleRate);
            RecordingAudioTimeline timeline = new RecordingAudioTimeline(sampleRate, frameRate, ring, sink, loudness);
            return new RecordingAudio(sampleRate, new PlayModeAudioCapture(ring), timeline, loudness);
        }

        /// <summary>
        /// Checks the Play Mode state that recording audio needs; null when it can go on. Ends on the main thread.
        /// </summary>
        internal static async Task<string> CheckPlayModeAudioAsync(CancellationToken ct)
        {
            AudioListener listener = PlayModeAudioCapture.FindActiveListener();
            if (listener == null)
            {
                return RecordVideoAudioPreflight.NoListenerMessage;
            }

            if (PlayModeAudioCapture.SharesObjectWithSource(listener))
            {
                return RecordVideoAudioPreflight.DescribeListenerWithSource(listener.gameObject.name);
            }

            AudioMixingClockState state = await AudioMixingClockCheck.MeasureAsync(
                () => AudioSettings.dspTime,
                () => EditorApplication.timeSinceStartup,
                ct).ConfigureAwait(false);
            await MainThreadSwitcher.SwitchToMainThread(ct);
            return RecordVideoAudioPreflight.DescribeClockState(state, EditorApplication.isPaused);
        }
#else
        private const string UnavailableMessage =
            "Unity's Audio module is not in this project; check RecordVideoAudioModule.IsAvailable first.";

        internal static bool IsAvailable => false;

        internal static int ReadOutputSampleRate()
        {
            throw new InvalidOperationException(UnavailableMessage);
        }

        internal static RecordingAudio CreateRecordingAudio(int sampleRate, int frameRate, IAudioSampleSink sink)
        {
            throw new InvalidOperationException(UnavailableMessage);
        }

        // Not async, so the build without the module has no await-less async warning.
        internal static Task<string> CheckPlayModeAudioAsync(CancellationToken ct)
        {
            throw new InvalidOperationException(UnavailableMessage);
        }
#endif
    }
}
