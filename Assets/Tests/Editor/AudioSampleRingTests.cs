using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the stereo sample queue between the audio thread and the recording.
    /// </summary>
    public sealed class AudioSampleRingTests
    {
        /// <summary>
        /// Verifies a mono buffer lands in both stereo channels.
        /// </summary>
        [Test]
        public void Write_Mono_DuplicatesIntoBothChannels()
        {
            AudioSampleRing ring = new AudioSampleRing(8);

            ring.Write(new float[] { 0.1f, 0.2f }, 1);

            Assert.That(ReadAll(ring, 2), Is.EqualTo(new float[] { 0.1f, 0.1f, 0.2f, 0.2f }));
        }

        /// <summary>
        /// Verifies a buffer with more than two channels keeps only the first two.
        /// </summary>
        [Test]
        public void Write_FourChannels_KeepsFirstTwo()
        {
            AudioSampleRing ring = new AudioSampleRing(8);

            ring.Write(new float[] { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f }, 4);

            Assert.That(ReadAll(ring, 2), Is.EqualTo(new float[] { 1f, 2f, 5f, 6f }));
        }

        /// <summary>
        /// Verifies a full queue keeps the older audio and drops what does not fit.
        /// </summary>
        [Test]
        public void Write_PastCapacity_KeepsOldestFrames()
        {
            AudioSampleRing ring = new AudioSampleRing(2);

            ring.Write(new float[] { 1f, 1f, 2f, 2f, 3f, 3f }, 2);

            Assert.That(ring.AvailableFrames, Is.EqualTo(2));
            Assert.That(ReadAll(ring, 2), Is.EqualTo(new float[] { 1f, 1f, 2f, 2f }));
        }

        /// <summary>
        /// Verifies frames come out in the order they went in when the queue wraps around.
        /// </summary>
        [Test]
        public void Read_AfterWrapAround_ReturnsFramesInWriteOrder()
        {
            AudioSampleRing ring = new AudioSampleRing(3);
            ring.Write(new float[] { 1f, 1f, 2f, 2f }, 2);
            ReadAll(ring, 1);

            ring.Write(new float[] { 3f, 3f, 4f, 4f }, 2);

            Assert.That(ReadAll(ring, 3), Is.EqualTo(new float[] { 2f, 2f, 3f, 3f, 4f, 4f }));
        }

        /// <summary>
        /// Verifies asking for more frames than queued returns only what is there.
        /// </summary>
        [Test]
        public void Read_MoreThanAvailable_ReturnsAvailableCount()
        {
            AudioSampleRing ring = new AudioSampleRing(4);
            ring.Write(new float[] { 1f, 1f }, 2);
            float[] destination = new float[8];

            int read = ring.Read(destination, 4);

            Assert.That(read, Is.EqualTo(1));
            Assert.That(ring.AvailableFrames, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies silence goes in after the queued audio and really is zero, even over slots that held sound.
        /// </summary>
        [Test]
        public void WriteSilence_AfterQueuedAudio_AppendsZeros()
        {
            AudioSampleRing ring = new AudioSampleRing(3);
            ring.Write(new float[] { 9f, 9f, 9f, 9f }, 2);
            ReadAll(ring, 2);
            ring.Write(new float[] { 0.5f, 0.5f }, 2);

            int written = ring.WriteSilence(2);

            Assert.That(written, Is.EqualTo(2));
            Assert.That(ReadAll(ring, 3), Is.EqualTo(new float[] { 0.5f, 0.5f, 0f, 0f, 0f, 0f }));
        }

        /// <summary>
        /// Verifies silence beyond the free space is not written and the written count says so.
        /// </summary>
        [Test]
        public void WriteSilence_BeyondFreeSpace_WritesOnlyWhatFits()
        {
            AudioSampleRing ring = new AudioSampleRing(3);
            ring.Write(new float[] { 1f, 1f, 2f, 2f }, 2);

            int written = ring.WriteSilence(5);

            Assert.That(written, Is.EqualTo(1));
            Assert.That(ring.AvailableFrames, Is.EqualTo(3));
        }

        /// <summary>
        /// Verifies discarding drops the oldest frames and never more than are queued.
        /// </summary>
        [Test]
        public void Discard_RemovesOldestFrames()
        {
            AudioSampleRing ring = new AudioSampleRing(4);
            ring.Write(new float[] { 1f, 1f, 2f, 2f, 3f, 3f }, 2);

            int discarded = ring.Discard(2);

            Assert.That(discarded, Is.EqualTo(2));
            Assert.That(ReadAll(ring, 1), Is.EqualTo(new float[] { 3f, 3f }));
            Assert.That(ring.Discard(5), Is.EqualTo(0));
        }

        private static float[] ReadAll(AudioSampleRing ring, int frames)
        {
            float[] destination = new float[frames * 2];
            int read = ring.Read(destination, frames);
            Assert.That(read, Is.EqualTo(frames));
            return destination;
        }
    }
}
