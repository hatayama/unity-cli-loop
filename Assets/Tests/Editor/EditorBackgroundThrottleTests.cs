using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies when a starting recording is measured, against which rate, and that the measuring always ends.
    /// </summary>
    public class EditorBackgroundThrottleTests
    {
        private const int NoGameLimit = -1;
        private EditorApplication.CallbackFunction _update;
        private double _seconds;

        [SetUp]
        public void SetUp()
        {
            _update = null;
            _seconds = 0.0;
        }

        // Verifies a slow Editor behind other windows is reported as throttled and a fast one is not, and that neither
        // leaves the update callback behind.
        [TestCase(10.0, true)]
        [TestCase(29.0, false)]
        public async Task IsThrottledAsync_WhenUnityIsBehindOtherWindows_MeasuresItsUpdates(
            double updatesPerSecond, bool expected)
        {
            Task<bool> measuring = Measure(BehindOtherWindows(), 30, NoGameLimit, CancellationToken.None);
            RunUpdatesUntilUnsubscribed(updatesPerSecond);

            Assert.That(await measuring, Is.EqualTo(expected));
        }

        // Verifies a game that limits itself below the recording's frame rate is compared with its own limit, because
        // bringing Unity to the front would not make it faster, and that a higher limit changes nothing.
        [TestCase(60, 30, 29.0, false)]
        [TestCase(60, 30, 10.0, true)]
        [TestCase(30, 60, 29.0, false)]
        public async Task IsThrottledAsync_WhenTheGameLimitsItsFrameRate_ComparesWithTheLowerRate(
            int frameRate, int gameFrameRateLimit, double updatesPerSecond, bool expected)
        {
            Task<bool> measuring = Measure(BehindOtherWindows(), frameRate, gameFrameRateLimit, CancellationToken.None);
            RunUpdatesUntilUnsubscribed(updatesPerSecond);

            Assert.That(await measuring, Is.EqualTo(expected));
        }

        // Verifies a focused Editor and a batch Editor are not measured: neither is slowed down for being behind other
        // windows.
        [TestCase(true, false)]
        [TestCase(false, true)]
        public async Task IsThrottledAsync_WhenUnityIsNotBehindOtherWindows_DoesNotMeasure(
            bool isFocused, bool isBatchMode)
        {
            bool throttled = await Measure(
                new FakeFocusState(isFocused, isBatchMode), 30, NoGameLimit, CancellationToken.None);

            Assert.That(throttled, Is.False);
            Assert.That(_update, Is.Null);
        }

        // Verifies a caller that goes away ends the measuring, and that the next update removes the callback.
        [Test]
        public async Task IsThrottledAsync_WhenCancelled_EndsAndUnsubscribes()
        {
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            Task<bool> measuring = Measure(BehindOtherWindows(), 30, NoGameLimit, cancellation.Token);

            cancellation.Cancel();
            RunUpdatesUntilUnsubscribed(10.0);

            // Not Assert.That(async ...): it blocks the main thread, which the end of the measuring may still need.
            bool wasCancelled = false;
            try
            {
                await measuring;
            }
            catch (OperationCanceledException)
            {
                wasCancelled = true;
            }

            Assert.That(wasCancelled, Is.True);
        }

        private Task<bool> Measure(
            IEditorFocusStateProvider focusState, int frameRate, int gameFrameRateLimit, CancellationToken ct)
        {
            return EditorBackgroundThrottle.IsThrottledAsync(
                focusState,
                frameRate,
                gameFrameRateLimit,
                () => _seconds,
                (EditorApplication.CallbackFunction callback) => _update += callback,
                (EditorApplication.CallbackFunction callback) => _update -= callback,
                ct);
        }

        private void RunUpdatesUntilUnsubscribed(double updatesPerSecond)
        {
            for (int update = 0; update < 1000 && _update != null; update++)
            {
                _seconds += 1.0 / updatesPerSecond;
                _update();
            }

            Assert.That(_update, Is.Null, "the measuring must remove its update callback");
        }

        private static IEditorFocusStateProvider BehindOtherWindows()
        {
            return new FakeFocusState(isFocused: false, isBatchMode: false);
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
