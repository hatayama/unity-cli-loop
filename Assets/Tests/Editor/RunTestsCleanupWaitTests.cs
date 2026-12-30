using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how long run-tests waits for the Test Framework after a finished run, on a clock that only the
    /// recorded delays move.
    /// </summary>
    public sealed class RunTestsCleanupWaitTests
    {
        private List<int> _delays;

        [SetUp]
        public void SetUp()
        {
            _delays = new List<int>();
        }

        /// <summary>
        /// Verifies a run that has already ended costs no wait at all.
        /// </summary>
        [Test]
        public async Task WaitAsync_ForARunThatHasEnded_DoesNotWait()
        {
            await RunTestsCleanupWait.WaitAsync(() => false, RecordDelayAsync, CancellationToken.None);

            Assert.That(_delays, Is.Empty);
        }

        /// <summary>
        /// Verifies a run in its cleanup is waited for in short steps, and no longer than until it has ended.
        /// </summary>
        [Test]
        public async Task WaitAsync_ForARunInItsCleanup_WaitsUntilItHasEnded()
        {
            await RunTestsCleanupWait.WaitAsync(() => _delays.Count < 3, RecordDelayAsync, CancellationToken.None);

            Assert.That(_delays, Is.EqualTo(Enumerable.Repeat(RunTestsCleanupWait.PollIntervalMilliseconds, 3)));
        }

        /// <summary>
        /// Verifies the wait keeps its fixed length when the Test Framework does not tell whether the run has ended.
        /// </summary>
        [Test]
        public async Task WaitAsync_WithoutASignal_WaitsTheFixedTime()
        {
            await RunTestsCleanupWait.WaitAsync(() => null, RecordDelayAsync, CancellationToken.None);

            Assert.That(_delays, Is.EqualTo(new[] { RunTestsCleanupWait.FixedWaitMilliseconds }));
        }

        /// <summary>
        /// Verifies a run that never ends cannot hold back its result longer than the bound.
        /// </summary>
        [Test]
        public async Task WaitAsync_ForARunThatNeverEnds_GivesUpAtTheBound()
        {
            await RunTestsCleanupWait.WaitAsync(() => true, RecordDelayAsync, CancellationToken.None);

            Assert.That(_delays.Sum(), Is.EqualTo(RunTestsCleanupWait.MaxWaitMilliseconds));
        }

        /// <summary>
        /// Verifies a cancelled request does not wait for the run any longer.
        /// </summary>
        [Test]
        public async Task WaitAsync_WhenTheRequestIsCancelled_StopsWaiting()
        {
            using CancellationTokenSource request = new CancellationTokenSource();
            bool isCancelled = false;
            Task CancelDuringTheSecondDelayAsync(int milliseconds, CancellationToken ct)
            {
                _delays.Add(milliseconds);
                if (_delays.Count == 2)
                {
                    request.Cancel();
                }

                return Task.CompletedTask;
            }

            try
            {
                await RunTestsCleanupWait.WaitAsync(() => true, CancelDuringTheSecondDelayAsync, request.Token);
            }
            catch (OperationCanceledException)
            {
                isCancelled = true;
            }

            Assert.That(isCancelled, Is.True);
            Assert.That(_delays.Count, Is.EqualTo(2));
        }

        /// <summary>
        /// Verifies the state of the run is read on the main thread, although the delay before it ends on another
        /// thread.
        /// </summary>
        [Test]
        public async Task WaitAsync_WhenADelayEndsOffTheMainThread_ReadsTheStateOnTheMainThread()
        {
            bool endedOffTheMainThread = false;
            bool? readOnTheMainThread = null;
            async Task EndOffTheMainThreadAsync(int milliseconds, CancellationToken ct)
            {
                // A single short delay can be over before it is awaited, and then stays on the main thread.
                while (MainThreadSwitcher.IsMainThread)
                {
                    await TimerDelay.Wait(1, ct).ConfigureAwait(false);
                }

                endedOffTheMainThread = true;
            }

            bool? IsActiveUntilTheDelayHasEnded()
            {
                if (!endedOffTheMainThread)
                {
                    return true;
                }

                readOnTheMainThread = MainThreadSwitcher.IsMainThread;
                return false;
            }

            await RunTestsCleanupWait.WaitAsync(
                IsActiveUntilTheDelayHasEnded,
                EndOffTheMainThreadAsync,
                CancellationToken.None);

            Assert.That(readOnTheMainThread, Is.True);
        }

        private Task RecordDelayAsync(int milliseconds, CancellationToken ct)
        {
            _delays.Add(milliseconds);
            return Task.CompletedTask;
        }
    }
}
