using System;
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
        [TestCase(0.0001, 120.0)]
        [TestCase(0.02, 50.0)]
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
            FrameRateCap cap = new FrameRateCap(120.0, 0.0);
            cap.CountFrame(60.0, 0);
            int framesWithoutWait = 0;
            while (cap.CountFrame(60.0, 0) == 0)
            {
                framesWithoutWait++;
            }

            Assert.That(framesWithoutWait, Is.LessThan(15));
        }

        /// <summary>
        /// Verifies a Profiler that takes fewer frames than the limit allows, as on a slow machine, never has many waiting,
        /// and that a game it keeps up with is not held back.
        /// </summary>
        [TestCase(30.0, 30.0)]
        [TestCase(1000.0, 120.0)]
        public void CountFrame_WaitsForASlowProfiler(double mostTakenPerSecond, double takenPerSecond)
        {
            FrameRateCap cap = new FrameRateCap(120.0, 0.0);
            double now = 0.0;
            int made = 0;
            int behind = 0;
            int mostBehind = 0;
            while (now < 10.0)
            {
                now += 0.0001;
                made++;
                behind = Math.Max(0, made - (int)(now * mostTakenPerSecond));
                mostBehind = Math.Max(mostBehind, behind);
                now += cap.CountFrame(now, behind) / 1000.0;
            }

            Assert.That(mostBehind, Is.LessThan(40));
            Assert.That((made - behind) / now, Is.EqualTo(takenPerSecond).Within(5.0).Percent);
        }

        private static double MeasureRate(double frameSeconds, double seconds)
        {
            FrameRateCap cap = new FrameRateCap(120.0, 0.0);
            double now = 0.0;
            int frames = 0;
            while (now < seconds)
            {
                now += frameSeconds;
                now += cap.CountFrame(now, 0) / 1000.0;
                frames++;
            }

            return frames / now;
        }
    }
}
