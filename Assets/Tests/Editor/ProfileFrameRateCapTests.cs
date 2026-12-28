using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that only a game that runs faster than the limit is slowed down, with simulated frames.
    /// </summary>
    public class ProfileFrameRateCapTests
    {
        /// <summary>
        /// Verifies very short frames come at the limit, and frames that take longer are never delayed.
        /// </summary>
        [TestCase(0.0001, 800.0)]
        [TestCase(0.002, 500.0)]
        public void CountFrame_KeepsTheRateAtOrBelowTheLimit(double frameSeconds, double expectedRate)
        {
            Assert.That(MeasureRate(frameSeconds, 10.0), Is.EqualTo(expectedRate).Within(1.0).Percent);
        }

        /// <summary>
        /// Verifies a long frame does not allow a long burst afterwards.
        /// </summary>
        [Test]
        public void CountFrame_AfterALongFrame_CatchesUpOnlyForAMoment()
        {
            FrameRateCap cap = new FrameRateCap(800.0, 0.0);
            cap.CountFrame(60.0);
            int framesWithoutWait = 0;
            while (cap.CountFrame(60.0) == 0)
            {
                framesWithoutWait++;
            }

            Assert.That(framesWithoutWait, Is.LessThan(100));
        }

        private static double MeasureRate(double frameSeconds, double seconds)
        {
            FrameRateCap cap = new FrameRateCap(800.0, 0.0);
            double now = 0.0;
            int frames = 0;
            while (now < seconds)
            {
                now += frameSeconds;
                now += cap.CountFrame(now) / 1000.0;
                frames++;
            }

            return frames / now;
        }
    }
}
