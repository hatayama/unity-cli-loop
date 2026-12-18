using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how recorded audio becomes the stretches of sound reported in the record-video response.
    /// </summary>
    public sealed class RecordingAudioLoudnessTests
    {
        // 1000 Hz keeps buffers small: one 50 ms window is 50 frames.
        private const int SampleRate = 1000;
        private const int WindowFrames = 50;

        /// <summary>
        /// Verifies audio with no sound reports silent, no stretches, and no peak.
        /// </summary>
        [Test]
        public void Summarize_AllZero_ReportsSilent()
        {
            RecordingAudioLoudness loudness = new RecordingAudioLoudness(SampleRate);
            loudness.Add(new float[2000], 1000, 0);

            RecordedAudioSummary summary = loudness.Summarize(0, 0, 0);

            Assert.That(summary.Silent, Is.True);
            Assert.That(summary.SoundRanges, Is.Empty);
            Assert.That(summary.PeakDbfs, Is.Null);
        }

        /// <summary>
        /// Verifies a tone added at an offset reports one stretch at the right seconds and loudness.
        /// </summary>
        [Test]
        public void Summarize_ToneFromOneToOneAndAHalfSeconds_ReportsOneRange()
        {
            RecordingAudioLoudness loudness = new RecordingAudioLoudness(SampleRate);
            loudness.Add(new float[2000], 1000, 0);
            loudness.Add(Constant(500, 0.1f, 0.1f), 500, 1000);
            loudness.Add(new float[1000], 500, 1500);

            RecordedAudioSummary summary = loudness.Summarize(0, 0, 0);

            Assert.That(summary.Silent, Is.False);
            Assert.That(summary.PeakDbfs, Is.EqualTo(-20.0));
            Assert.That(summary.SoundRanges.Count, Is.EqualTo(1));
            Assert.That(summary.SoundRanges[0].StartSeconds, Is.EqualTo(1.0));
            Assert.That(summary.SoundRanges[0].EndSeconds, Is.EqualTo(1.5));
            Assert.That(summary.SoundRanges[0].PeakDbfs, Is.EqualTo(-20.0));
        }

        /// <summary>
        /// Verifies a sound only in the right channel still counts.
        /// </summary>
        [Test]
        public void Summarize_RightChannelOnly_CountsTheLouderChannel()
        {
            RecordingAudioLoudness loudness = new RecordingAudioLoudness(SampleRate);
            loudness.Add(Constant(WindowFrames, 0f, -0.1f), WindowFrames, 0);

            RecordedAudioSummary summary = loudness.Summarize(0, 0, 0);

            Assert.That(summary.PeakDbfs, Is.EqualTo(-20.0));
        }

        /// <summary>
        /// Verifies an amplitude of exactly -60 dBFS counts as sound and one just below does not.
        /// </summary>
        [TestCase(0.001f, false)]
        [TestCase(0.0009f, true)]
        public void Summarize_AtThreshold_CountsAsSound(float amplitude, bool expectedSilent)
        {
            RecordingAudioLoudness loudness = new RecordingAudioLoudness(SampleRate);
            loudness.Add(Constant(WindowFrames, amplitude, amplitude), WindowFrames, 0);

            RecordedAudioSummary summary = loudness.Summarize(0, 0, 0);

            Assert.That(summary.Silent, Is.EqualTo(expectedSilent));
        }

        /// <summary>
        /// Verifies a gap of three quiet windows (0.15 s) joins two sounds into one stretch.
        /// </summary>
        [Test]
        public void Summarize_GapShorterThanTwoTenths_MergesRanges()
        {
            RecordingAudioLoudness loudness = new RecordingAudioLoudness(SampleRate);
            AddSoundWindow(loudness, 0);
            AddSoundWindow(loudness, 4);

            RecordedAudioSummary summary = loudness.Summarize(0, 0, 0);

            Assert.That(summary.SoundRanges.Count, Is.EqualTo(1));
            Assert.That(summary.SoundRanges[0].StartSeconds, Is.EqualTo(0.0));
            Assert.That(summary.SoundRanges[0].EndSeconds, Is.EqualTo(0.25));
        }

        /// <summary>
        /// Verifies a gap of exactly four quiet windows (0.20 s) keeps two stretches, at windows where seconds arithmetic would round below 0.2.
        /// </summary>
        [Test]
        public void Summarize_GapOfExactlyTwoTenths_KeepsRangesApart()
        {
            RecordingAudioLoudness loudness = new RecordingAudioLoudness(SampleRate);
            AddSoundWindow(loudness, 5);
            AddSoundWindow(loudness, 10);

            RecordedAudioSummary summary = loudness.Summarize(0, 0, 0);

            Assert.That(summary.SoundRanges.Count, Is.EqualTo(2));
            Assert.That(summary.SoundRanges[0].EndSeconds, Is.EqualTo(0.3));
            Assert.That(summary.SoundRanges[1].StartSeconds, Is.EqualTo(0.5));
        }

        /// <summary>
        /// Verifies more than twenty stretches are cut to twenty and flagged as truncated.
        /// </summary>
        [Test]
        public void Summarize_TwentyFiveRanges_KeepsTwentyAndFlagsTruncated()
        {
            RecordingAudioLoudness loudness = new RecordingAudioLoudness(SampleRate);
            for (int i = 0; i < 25; i++)
            {
                AddSoundWindow(loudness, i * 5);
            }

            RecordedAudioSummary summary = loudness.Summarize(0, 0, 0);

            Assert.That(summary.SoundRanges.Count, Is.EqualTo(20));
            Assert.That(summary.SoundRangesTruncated, Is.True);
            Assert.That(summary.Silent, Is.False);
        }

        /// <summary>
        /// Verifies the summary carries the sample rate, stereo channel count, and the rounded seconds of silence
        /// added, audio the encoder refused, and audio left out.
        /// </summary>
        [Test]
        public void Summarize_CarriesTrackFacts()
        {
            RecordingAudioLoudness loudness = new RecordingAudioLoudness(SampleRate);

            RecordedAudioSummary summary = loudness.Summarize(0.123456, 0.0049, 0.5678);

            Assert.That(summary.SampleRate, Is.EqualTo(SampleRate));
            Assert.That(summary.Channels, Is.EqualTo(2));
            Assert.That(summary.SilenceInsertedSeconds, Is.EqualTo(0.12));
            Assert.That(summary.RejectedSeconds, Is.EqualTo(0.0));
            Assert.That(summary.DiscardedSeconds, Is.EqualTo(0.57));
        }

        private static void AddSoundWindow(RecordingAudioLoudness loudness, int window)
        {
            loudness.Add(Constant(WindowFrames, 0.1f, 0.1f), WindowFrames, (long)window * WindowFrames);
        }

        private static float[] Constant(int frames, float left, float right)
        {
            float[] samples = new float[frames * 2];
            for (int i = 0; i < frames; i++)
            {
                samples[i * 2] = left;
                samples[i * 2 + 1] = right;
            }

            return samples;
        }
    }
}
