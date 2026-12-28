using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Checks how the cost of measuring is taken out of a time.
    /// </summary>
    public sealed class LineClockCostTests
    {
        /// <summary>
        /// Verifies each step and each call takes its own cost out of the time.
        /// </summary>
        [Test]
        public void RemoveFrom_TakesOutTheCostOfStepsAndCalls()
        {
            LineClockCost cost = new LineClockCost(2d, 5d);

            double ticks = cost.RemoveFrom(new StatementTotals { Ticks = 100, Runs = 10, Steps = 10, Calls = 4 });

            Assert.That(ticks, Is.EqualTo(60d));
        }

        /// <summary>
        /// Verifies a statement that takes less time than measuring it does not end up below zero.
        /// </summary>
        [Test]
        public void RemoveFrom_WhenTheCostIsLarger_ReturnsZero()
        {
            LineClockCost cost = new LineClockCost(2d, 5d);

            Assert.That(cost.RemoveFrom(new StatementTotals { Ticks = 10, Runs = 10, Steps = 10 }), Is.Zero);
        }

        /// <summary>
        /// Verifies finding out the cost leaves no measurement running.
        /// </summary>
        [Test]
        public void Measure_LeavesTheClockStopped()
        {
            LineClockCost.Measure();

            Assert.That(LineClock.IsRunning, Is.False);
        }
    }
}
