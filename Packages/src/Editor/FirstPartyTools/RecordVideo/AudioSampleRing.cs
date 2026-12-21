using System;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Fixed-capacity stereo sample queue that the audio thread fills and the main thread drains.
    /// </summary>
    internal sealed class AudioSampleRing
    {
        private const int Channels = 2;

        // The audio thread writes while the main thread reads, so every member that touches the buffer takes this lock.
        private readonly object _gate = new object();
        private readonly float[] _samples;
        private readonly int _capacityFrames;
        private int _oldestFrame;
        private int _countFrames;

        internal AudioSampleRing(int capacityFrames)
        {
            Debug.Assert(capacityFrames > 0, "AudioSampleRing needs room for at least one frame.");
            _capacityFrames = capacityFrames;
            _samples = new float[capacityFrames * Channels];
        }

        internal int AvailableFrames
        {
            get
            {
                lock (_gate)
                {
                    return _countFrames;
                }
            }
        }

        /// <summary>
        /// Queues an interleaved buffer from OnAudioFilterRead. Runs on the audio thread, so it must not allocate.
        /// Frames that do not fit are dropped; the recording fills the gap with silence later.
        /// </summary>
        internal void Write(float[] data, int channels)
        {
            Debug.Assert(channels > 0, "An audio buffer has at least one channel.");
            int frames = data.Length / channels;
            lock (_gate)
            {
                for (int i = 0; i < frames && _countFrames < _capacityFrames; i++)
                {
                    float left = data[i * channels];
                    float right = channels >= Channels ? data[i * channels + 1] : left;
                    AppendFrame(left, right);
                }
            }
        }

        /// <summary>
        /// Queues up to frames silent frames after the queued audio and returns how many fit.
        /// </summary>
        internal int WriteSilence(long frames)
        {
            Debug.Assert(frames >= 0, "Silence length must not be negative.");
            lock (_gate)
            {
                int written = (int)Math.Min(frames, _capacityFrames - _countFrames);
                for (int i = 0; i < written; i++)
                {
                    AppendFrame(0f, 0f);
                }

                return written;
            }
        }

        /// <summary>
        /// Moves up to frames of the oldest frames into destination, interleaved, and returns how many it moved.
        /// </summary>
        internal int Read(float[] destination, int frames)
        {
            Debug.Assert(destination.Length >= frames * Channels, "Destination must hold the requested frames.");
            lock (_gate)
            {
                int read = Math.Min(frames, _countFrames);
                for (int i = 0; i < read; i++)
                {
                    int source = ((_oldestFrame + i) % _capacityFrames) * Channels;
                    destination[i * Channels] = _samples[source];
                    destination[i * Channels + 1] = _samples[source + 1];
                }

                DropOldest(read);
                return read;
            }
        }

        /// <summary>
        /// Drops up to frames of the oldest frames and returns how many it dropped.
        /// </summary>
        internal int Discard(long frames)
        {
            Debug.Assert(frames >= 0, "Discard length must not be negative.");
            lock (_gate)
            {
                int discarded = (int)Math.Min(frames, _countFrames);
                DropOldest(discarded);
                return discarded;
            }
        }

        private void AppendFrame(float left, float right)
        {
            int target = ((_oldestFrame + _countFrames) % _capacityFrames) * Channels;
            _samples[target] = left;
            _samples[target + 1] = right;
            _countFrames++;
        }

        private void DropOldest(int frames)
        {
            _oldestFrame = (_oldestFrame + frames) % _capacityFrames;
            _countFrames -= frames;
        }
    }
}
