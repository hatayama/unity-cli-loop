using System;
using System.Collections.Generic;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Lines captured audio up with the recording's video frames and writes each encoded frame's share to the track.
    /// Frame slot k owns samples [k * rate / fps, (k + 1) * rate / fps); a skipped frame's share is dropped,
    /// because the file is shorter by that frame.
    /// </summary>
    internal sealed class RecordingAudioTimeline
    {
        private const int Channels = 2;

        private readonly int _sampleRate;
        private readonly int _frameRate;
        private readonly long _toleranceFrames;
        private readonly AudioSampleRing _ring;
        private readonly IAudioSampleSink _sink;
        private readonly RecordingAudioLoudness _loudness;
        private readonly Queue<bool> _pendingSlots = new Queue<bool>();
        private float[] _buffer = new float[0];
        private long _nextSlot;
        private long _consumedFrames;
        private long _silenceInsertedFrames;
        private long _rejectedFrames;
        private long _discardedFrames;

        internal RecordingAudioTimeline(
            int sampleRate,
            int frameRate,
            AudioSampleRing ring,
            IAudioSampleSink sink,
            RecordingAudioLoudness loudness)
        {
            Debug.Assert(sampleRate > 0 && frameRate > 0, "Sample rate and frame rate must be positive.");
            _sampleRate = sampleRate;
            _frameRate = frameRate;
            _toleranceFrames = sampleRate / 10;
            _ring = ring;
            _sink = sink;
            _loudness = loudness;
        }

        internal double SilenceInsertedSeconds => _silenceInsertedFrames / (double)_sampleRate;

        internal double RejectedSeconds => _rejectedFrames / (double)_sampleRate;

        internal double DiscardedSeconds => _discardedFrames / (double)_sampleRate;

        /// <summary>
        /// Records the next video frame slot as encoded (its audio goes to the track) or skipped.
        /// </summary>
        internal void OnSlot(bool encoded)
        {
            _pendingSlots.Enqueue(encoded);
        }

        /// <summary>
        /// Keeps the audio clock within 0.1 s of the wall clock, then writes every slot whose audio has arrived.
        /// Call it after the tick's OnSlot calls, so those slots can drain and free room in the queue.
        /// </summary>
        internal void Pump(double elapsedSeconds)
        {
            long expected = (long)(elapsedSeconds * _sampleRate);
            while (true)
            {
                long audioClock = _consumedFrames + _ring.AvailableFrames;
                if (audioClock > expected + _toleranceFrames)
                {
                    _discardedFrames += _ring.Discard(audioClock - expected);
                    audioClock = _consumedFrames + _ring.AvailableFrames;
                }

                long lag = expected - audioClock;
                if (lag <= _toleranceFrames)
                {
                    DrainReadySlots();
                    return;
                }

                // Silence goes after the audio that did arrive (a lost listener leaves its gap later in time).
                // A gap longer than the queue fills over several passes as slots drain; only what fit is counted.
                int written = _ring.WriteSilence(lag);
                _silenceInsertedFrames += written;
                int drained = DrainReadySlots();
                if (written == 0 && drained == 0)
                {
                    return;
                }
            }
        }

        /// <summary>
        /// Writes every remaining slot, padding audio that never arrived with silence. Call before the encoder closes.
        /// </summary>
        internal void Finish()
        {
            while (_pendingSlots.Count > 0)
            {
                long need = SlotStart(_nextSlot + 1) - _consumedFrames;
                long shortfall = need - _ring.AvailableFrames;
                if (shortfall > 0)
                {
                    int written = _ring.WriteSilence(shortfall);
                    Debug.Assert(written == shortfall, "One slot is at most a second, and the queue holds two.");
                    _silenceInsertedFrames += written;
                }

                TakeSlot(_pendingSlots.Dequeue(), need);
            }
        }

        private int DrainReadySlots()
        {
            int taken = 0;
            while (_pendingSlots.Count > 0)
            {
                long need = SlotStart(_nextSlot + 1) - _consumedFrames;
                if (need > _ring.AvailableFrames)
                {
                    break;
                }

                TakeSlot(_pendingSlots.Dequeue(), need);
                taken++;
            }

            return taken;
        }

        private void TakeSlot(bool encoded, long need)
        {
            int frames = (int)need;
            if (_buffer.Length < frames * Channels)
            {
                _buffer = new float[frames * Channels];
            }

            int read = _ring.Read(_buffer, frames);
            Debug.Assert(read == frames, "A slot is taken only once its audio is queued.");
            _loudness.Add(_buffer, read, _consumedFrames);
            if (encoded && !_sink.AddSamples(_buffer, read))
            {
                _rejectedFrames += read;
            }

            _consumedFrames += need;
            _nextSlot++;
        }

        // Computed from the slot number each time, so rounding never accumulates across slots.
        private long SlotStart(long slot)
        {
            return slot * _sampleRate / _frameRate;
        }
    }
}
