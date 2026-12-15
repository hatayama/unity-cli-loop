using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies when a starting recording reports that the Editor is too slow behind other windows.
    /// The Editor is simulated by how many updates it runs per second.
    /// </summary>
    public class RecordingBackgroundThrottleTests
    {
        private const int NoGameLimit = -1;

        // Verifies the update rates measured on real Editors: one woken once per frame keeps the frame rate, one that
        // Unity slows down behind other windows does not.
        [TestCase(30, 29.5, false)]
        [TestCase(60, 59.0, false)]
        [TestCase(30, 800.0, false)]
        [TestCase(30, 10.0, true)]
        [TestCase(30, 19.0, true)]
        [TestCase(60, 29.5, true)]
        [TestCase(15, 10.0, true)]
        [TestCase(10, 10.5, false)]
        [TestCase(1, 10.0, false)]
        public async Task IsThrottledAsync_ComparesTheUpdateRateWithTheFrameRate(
            int frameRate, double updatesPerSecond, bool expected)
        {
            SimulatedEditor editor = new SimulatedEditor(updatesPerSecond);

            bool throttled = await RecordingBackgroundThrottle.IsThrottledAsync(
                BehindOtherWindows(), frameRate, NoGameLimit, editor.WaitUpdates);

            Assert.That(throttled, Is.EqualTo(expected));
        }

        // Verifies a game that limits itself below the recording's frame rate is compared with its own limit: bringing
        // Unity to the front would not make it faster.
        [TestCase(30.0, false)]
        [TestCase(10.0, true)]
        public async Task IsThrottledAsync_WhenTheGameLimitsItsFrameRate_ComparesWithThatLimit(
            double updatesPerSecond, bool expected)
        {
            SimulatedEditor editor = new SimulatedEditor(updatesPerSecond);

            bool throttled = await RecordingBackgroundThrottle.IsThrottledAsync(
                BehindOtherWindows(), 60, 30, editor.WaitUpdates);

            Assert.That(throttled, Is.EqualTo(expected));
        }

        // Verifies one slow moment, such as the encoder's first frame, is not taken for a slow Editor.
        [Test]
        public async Task IsThrottledAsync_WhenOnlyTheFirstWaitIsSlow_ReportsNotThrottled()
        {
            Queue<bool> waits = new Queue<bool>(new[] { false, true });

            bool throttled = await RecordingBackgroundThrottle.IsThrottledAsync(
                BehindOtherWindows(), 30, NoGameLimit, (int updates, int milliseconds) => Task.FromResult(waits.Dequeue()));

            Assert.That(throttled, Is.False);
        }

        // Verifies a focused Editor and a batch Editor are never measured: neither is slowed down for being behind
        // other windows, so a slow one is slow for another reason.
        [TestCase(true, false)]
        [TestCase(false, true)]
        public async Task IsThrottledAsync_WhenTheEditorIsNotBehindOtherWindows_DoesNotMeasure(
            bool isFocused, bool isBatchMode)
        {
            bool throttled = await RecordingBackgroundThrottle.IsThrottledAsync(
                new FakeFocusState(isFocused, isBatchMode),
                30,
                NoGameLimit,
                (int updates, int milliseconds) => throw new InvalidOperationException("must not measure"));

            Assert.That(throttled, Is.False);
        }

        private static IEditorFocusStateProvider BehindOtherWindows()
        {
            return new FakeFocusState(isFocused: false, isBatchMode: false);
        }

        /// <summary>
        /// An Editor that updates at a steady rate. The first update of a wait can come at once, as it does when the
        /// wait starts just before an update.
        /// </summary>
        private sealed class SimulatedEditor
        {
            private readonly double _updatesPerSecond;

            internal SimulatedEditor(double updatesPerSecond)
            {
                _updatesPerSecond = updatesPerSecond;
            }

            internal Task<bool> WaitUpdates(int updates, int milliseconds)
            {
                double neededMilliseconds = (updates - 1) * 1000.0 / _updatesPerSecond;
                return Task.FromResult(neededMilliseconds <= milliseconds);
            }
        }

        private sealed class FakeFocusState : IEditorFocusStateProvider
        {
            internal FakeFocusState(bool isFocused, bool isBatchMode)
            {
                IsFocused = isFocused;
                IsBatchMode = isBatchMode;
            }

            public bool IsFocused { get; }

            public bool IsBatchMode { get; }

            public bool RunsInBackground => false;
        }
    }
}
