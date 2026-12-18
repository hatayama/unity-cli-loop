#if UNITY_EDITOR && ULOOP_HAS_AUDIO_MODULE
using System;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.Runtime
{
    /// <summary>
    /// Sits on the AudioListener's GameObject and hands record-video the mixed audio the listener hears.
    /// OnAudioFilterRead runs before the Editor's Mute Audio applies, so muted Editors still record sound.
    /// </summary>
    public sealed class RecordVideoAudioTap : MonoBehaviour
    {
        // Read on the audio thread and replaced on the main thread.
        private volatile Action<float[], int> _sink;

        /// <summary>
        /// Sets where each audio buffer goes; null stops forwarding.
        /// </summary>
        public void SetSink(Action<float[], int> sink)
        {
            _sink = sink;
        }

        // Runs on the audio thread. The buffer is passed on unchanged so the game's sound is not altered.
        private void OnAudioFilterRead(float[] data, int channels)
        {
            Action<float[], int> sink = _sink;
            if (sink == null)
            {
                return;
            }

            sink(data, channels);
        }
    }
}
#endif
