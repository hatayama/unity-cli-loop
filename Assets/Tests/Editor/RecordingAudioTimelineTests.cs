using System.Collections.Generic;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how captured audio is lined up with video frames before it reaches the recording's audio track.
    /// </summary>
    public sealed class RecordingAudioTimelineTests
    {
        private const int SampleRate = 48000;
        private const int FrameRate = 30;
        private const int SlotFrames = SampleRate / FrameRate;

        private AudioSampleRing _ring;
        private FakeAudioSampleSink _sink;
        private RecordingAudioLoudness _loudness;
        private RecordingAudioTimeline _timeline;

        [SetUp]
        public void SetUp()
        {
            CreateTimeline(FrameRate);
        }

        /// <summary>
        /// Verifies encoded frames each get their share of audio, in order.
        /// </summary>
        [Test]
        public void Pump_ThreeEncodedSlots_WritesEachSlotInOrder()
        {
            WriteRamp(0, SlotFrames * 3);
            AddSlots(true, true, true);

            _timeline.Pump(0.1);

            Assert.That(_sink.FrameCounts, Is.EqualTo(new List<int> { SlotFrames, SlotFrames, SlotFrames }));
            Assert.That(_sink.FirstValues, Is.EqualTo(new List<float> { 0f, SlotFrames, SlotFrames * 2 }));
        }

        /// <summary>
        /// Verifies a skipped frame's audio is dropped so later audio stays with its own frame.
        /// </summary>
        [Test]
        public void Pump_SkippedMiddleSlot_DropsItsAudio()
        {
            WriteRamp(0, SlotFrames * 3);
            AddSlots(true, false, true);

            _timeline.Pump(0.1);

            Assert.That(_sink.FrameCounts.Count, Is.EqualTo(2));
            Assert.That(_sink.FirstValues[1], Is.EqualTo(SlotFrames * 2));
        }

        /// <summary>
        /// Verifies a frame rate that does not divide the sample rate still writes exactly one second per second.
        /// </summary>
        [Test]
        public void Pump_SevenFramesPerSecond_WritesExactlyOneSecond()
        {
            CreateTimeline(7);
            WriteRamp(0, SampleRate);
            AddSlots(true, true, true, true, true, true, true);

            _timeline.Pump(1.0);

            Assert.That(_sink.TotalFrames, Is.EqualTo(SampleRate));
        }

        /// <summary>
        /// Verifies audio that falls behind the wall clock is filled with silence placed after the audio that arrived.
        /// </summary>
        [Test]
        public void Pump_AudioBehindWallClock_InsertsSilence()
        {
            WriteConstant(SampleRate / 2, 1f);
            AddEncodedSlots(30);

            _timeline.Pump(1.0);

            Assert.That(_timeline.SilenceInsertedSeconds, Is.EqualTo(0.5).Within(0.001));
            Assert.That(_sink.TotalFrames, Is.EqualTo(SampleRate));
            Assert.That(_sink.FirstValues[0], Is.EqualTo(1f));
            Assert.That(_sink.FirstValues[29], Is.EqualTo(0f));
        }

        /// <summary>
        /// Verifies a gap longer than the queue holds is filled over several passes and counted once, even when the frames arrive after the first pass.
        /// </summary>
        [Test]
        public void Pump_LagBeyondQueueCapacity_CountsSilenceOnce()
        {
            _timeline.Pump(3.07);
            AddEncodedSlots(92);

            _timeline.Pump(3.07);
            _timeline.Pump(3.07);

            Assert.That(_sink.FrameCounts.Count, Is.EqualTo(92));
            Assert.That(_timeline.SilenceInsertedSeconds, Is.EqualTo(3.07).Within(0.001));
        }

        /// <summary>
        /// Verifies audio ahead of the wall clock loses its oldest part, and that the loss is counted.
        /// </summary>
        [Test]
        public void Pump_AudioAheadOfWallClock_DiscardsOldest()
        {
            WriteRamp(0, SampleRate * 3 / 2);
            AddEncodedSlots(30);

            _timeline.Pump(1.0);

            Assert.That(_sink.FirstValues[0], Is.EqualTo(SampleRate / 2));
            Assert.That(_timeline.DiscardedSeconds, Is.EqualTo(0.5).Within(0.0001));
            Assert.That(_timeline.SilenceInsertedSeconds, Is.EqualTo(0.0));
        }

        /// <summary>
        /// Verifies drift within a tenth of a second neither adds silence nor drops audio.
        /// </summary>
        [TestCase(1.05)]
        [TestCase(0.95)]
        public void Pump_DriftWithinTolerance_LeavesAudioAlone(double audioSeconds)
        {
            WriteRamp(0, (int)(SampleRate * audioSeconds));
            AddEncodedSlots(30);

            _timeline.Pump(1.0);

            Assert.That(_sink.FirstValues[0], Is.EqualTo(0f));
            Assert.That(_timeline.SilenceInsertedSeconds, Is.EqualTo(0.0));
        }

        /// <summary>
        /// Verifies stopping fills the last frames' missing audio with silence and writes every encoded frame.
        /// </summary>
        [Test]
        public void Finish_AudioShort_PadsWithSilenceAndWritesEverySlot()
        {
            WriteConstant(2000, 1f);
            AddSlots(true, true, true);

            _timeline.Finish();

            Assert.That(_sink.TotalFrames, Is.EqualTo(SlotFrames * 3));
            Assert.That(_timeline.SilenceInsertedSeconds, Is.EqualTo((SlotFrames * 3 - 2000) / (double)SampleRate).Within(0.0001));
        }

        /// <summary>
        /// Verifies audio the track refuses is counted and does not stop later frames.
        /// </summary>
        [Test]
        public void Pump_TrackRefusesSamples_CountsRejectedSecondsAndContinues()
        {
            _sink.Accepts = false;
            WriteRamp(0, SlotFrames * 2);
            AddSlots(true, true);

            _timeline.Pump(2.0 / FrameRate);

            Assert.That(_sink.FrameCounts.Count, Is.EqualTo(2));
            Assert.That(_timeline.RejectedSeconds, Is.EqualTo(SlotFrames * 2 / (double)SampleRate).Within(0.0001));
        }

        /// <summary>
        /// Verifies a skipped frame never reaches the track, so it cannot count as refused.
        /// </summary>
        [Test]
        public void Pump_SkippedSlot_IsNotCountedAsRejected()
        {
            _sink.Accepts = false;
            WriteRamp(0, SlotFrames);
            AddSlots(false);

            _timeline.Pump(1.0 / FrameRate);

            Assert.That(_sink.FrameCounts, Is.Empty);
            Assert.That(_timeline.RejectedSeconds, Is.EqualTo(0.0));
        }

        /// <summary>
        /// Verifies sound during a skipped frame still shows in the loudness report, which follows wall time.
        /// </summary>
        [Test]
        public void Pump_SkippedSlotWithSound_StillReachesLoudness()
        {
            WriteConstant(SlotFrames, 0.1f);
            AddSlots(false);

            _timeline.Pump(1.0 / FrameRate);

            Assert.That(_loudness.Summarize(0, 0, 0).Silent, Is.False);
        }

        private void CreateTimeline(int frameRate)
        {
            _ring = new AudioSampleRing(SampleRate * 2);
            _sink = new FakeAudioSampleSink();
            _loudness = new RecordingAudioLoudness(SampleRate);
            _timeline = new RecordingAudioTimeline(SampleRate, frameRate, _ring, _sink, _loudness);
        }

        private void AddSlots(params bool[] encoded)
        {
            foreach (bool slot in encoded)
            {
                _timeline.OnSlot(slot);
            }
        }

        private void AddEncodedSlots(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _timeline.OnSlot(true);
            }
        }

        // Each frame carries its own index on both channels, so a test can tell which audio reached the track.
        private void WriteRamp(int firstValue, int frames)
        {
            float[] samples = new float[frames * 2];
            for (int i = 0; i < frames; i++)
            {
                samples[i * 2] = firstValue + i;
                samples[i * 2 + 1] = firstValue + i;
            }

            _ring.Write(samples, 2);
        }

        private void WriteConstant(int frames, float value)
        {
            float[] samples = new float[frames * 2];
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = value;
            }

            _ring.Write(samples, 2);
        }

        /// <summary>
        /// Records what the timeline hands to the audio track.
        /// </summary>
        private sealed class FakeAudioSampleSink : IAudioSampleSink
        {
            public bool Accepts = true;
            public readonly List<int> FrameCounts = new List<int>();
            public readonly List<float> FirstValues = new List<float>();

            public int TotalFrames
            {
                get
                {
                    int total = 0;
                    foreach (int count in FrameCounts)
                    {
                        total += count;
                    }

                    return total;
                }
            }

            public bool AddSamples(float[] interleaved, int frameCount)
            {
                FrameCounts.Add(frameCount);
                FirstValues.Add(interleaved[0]);
                return Accepts;
            }
        }
    }
}
