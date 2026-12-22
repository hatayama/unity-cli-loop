using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how the audio clock's pace against the wall clock is classified before recording audio.
    /// </summary>
    public sealed class AudioMixingClockCheckTests
    {
        /// <summary>
        /// Verifies the measured pace maps to the expected mixer state, including the slow start seen on Linux and both boundaries.
        /// </summary>
        [TestCase(0.2, 0.2, AudioMixingClockStateCase.Realtime)]
        [TestCase(0.14, 0.2, AudioMixingClockStateCase.Realtime)]
        [TestCase(0.25, 1.0, AudioMixingClockStateCase.Realtime)]
        [TestCase(3.0, 1.0, AudioMixingClockStateCase.Realtime)]
        [TestCase(0.04, 0.2, AudioMixingClockStateCase.Stopped)]
        [TestCase(0.0, 0.2, AudioMixingClockStateCase.Stopped)]
        [TestCase(66.0, 0.2, AudioMixingClockStateCase.FasterThanRealtime)]
        [TestCase(3.01, 1.0, AudioMixingClockStateCase.FasterThanRealtime)]
        public void Classify_MapsPaceToState(double dspElapsed, double wallElapsed, AudioMixingClockStateCase expected)
        {
            AudioMixingClockState state = AudioMixingClockCheck.Classify(dspElapsed, wallElapsed);

            Assert.That(state.ToString(), Is.EqualTo(expected.ToString()));
        }

        /// <summary>
        /// Public mirror of the internal mixer states, because public test methods cannot take internal enum parameters.
        /// </summary>
        public enum AudioMixingClockStateCase
        {
            Realtime,
            Stopped,
            FasterThanRealtime
        }
    }
}
