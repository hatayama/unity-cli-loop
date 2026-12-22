#if ULOOP_HAS_AUDIO_MODULE
using UnityEngine;

using io.github.hatayama.UnityCliLoop.Runtime;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Captures what the active AudioListener hears by putting a tap component on its GameObject.
    /// </summary>
    internal sealed class PlayModeAudioCapture : IPlayModeAudioCapture
    {
        private readonly AudioSampleRing _ring;
        private AudioListener _listener;
        private RecordVideoAudioTap _tap;

        internal PlayModeAudioCapture(AudioSampleRing ring)
        {
            _ring = ring;
        }

        internal static AudioListener FindActiveListener()
        {
#if UNITY_6000_4_OR_NEWER
            AudioListener[] listeners = Object.FindObjectsByType<AudioListener>();
#else
            AudioListener[] listeners = Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
#endif
            foreach (AudioListener listener in listeners)
            {
                if (listener.isActiveAndEnabled)
                {
                    return listener;
                }
            }

            return null;
        }

        // Unity refuses an audio filter script on a GameObject that also has an AudioSource.
        internal static bool SharesObjectWithSource(AudioListener listener)
        {
            return listener.GetComponent<AudioSource>() != null;
        }

        public void Tick()
        {
            // Unity's null comparison also catches a listener or tap destroyed by a scene change.
            if (_tap != null && _listener != null && _listener.isActiveAndEnabled)
            {
                return;
            }

            Stop();
            AudioListener listener = FindActiveListener();
            if (listener == null || SharesObjectWithSource(listener))
            {
                return;
            }

            _listener = listener;
            _tap = listener.gameObject.AddComponent<RecordVideoAudioTap>();
            // Kept out of the saved scene and the Hierarchy: the tap belongs to the recording, not the game.
            _tap.hideFlags = HideFlags.HideAndDontSave;
            _tap.SetSink(_ring.Write);
        }

        public void Stop()
        {
            if (_tap != null)
            {
                _tap.SetSink(null);
                Object.DestroyImmediate(_tap);
            }

            _tap = null;
            _listener = null;
        }
    }
}
#endif
