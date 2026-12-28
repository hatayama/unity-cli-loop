using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests how long a package load waits for the script compilation it causes.
    /// </summary>
    [TestFixture]
    public sealed class PackageLoadWaitTests
    {
        private const int PollsUntilTimeout =
            UnityCliLoopConstants.COMPILE_START_PENDING_TIMEOUT_MS / UnityCliLoopConstants.COMPILE_START_POLL_INTERVAL_MS;
        private System.Func<double> _originalReader;
        private CompileStartPendingTracker _tracker;
        private int _polls;

        [SetUp]
        public void SetUp()
        {
            _originalReader = CompileStartPendingCoordination.ReadPendingSeconds;
            _tracker = new CompileStartPendingTracker();
            _tracker.Begin();
            _polls = 0;
        }

        [TearDown]
        public void TearDown()
        {
            CompileStartPendingCoordination.ReadPendingSeconds = _originalReader;
        }

        /// <summary>
        /// Verifies a compilation Unity accepted but does not start is published as pending while the load waits,
        /// and ends the wait at the limit a compile has.
        /// </summary>
        [Test]
        public async Task WaitAsync_WhenUnityDoesNotStartTheCompilation_PublishesThePendingTimeAndGivesUp()
        {
            double publishedAfterHundredPolls = -1d;
            PackageLoadWait wait = CreateWait(isAnsweredAfter: 0, isCompilingUntil: int.MaxValue, onPoll: () =>
            {
                if (_polls == 101)
                {
                    publishedAfterHundredPolls = CompileStartPendingCoordination.ReadPendingSeconds();
                }
            });

            int pendingMs = await wait.WaitAsync(CancellationToken.None);

            Assert.That(pendingMs, Is.EqualTo(UnityCliLoopConstants.COMPILE_START_PENDING_TIMEOUT_MS));
            Assert.That(publishedAfterHundredPolls, Is.EqualTo(10d));
        }

        /// <summary>
        /// Verifies a compilation that started may take longer than the limit for the start.
        /// </summary>
        [Test]
        public async Task WaitAsync_WhenTheCompilationStarted_WaitsForItsEnd()
        {
            int compilingPolls = PollsUntilTimeout * 2;
            PackageLoadWait wait = CreateWait(isAnsweredAfter: 0, isCompilingUntil: compilingPolls, onPoll: () =>
            {
                if (_polls == 5)
                {
                    _tracker.MarkStarted();
                }
            });

            int pendingMs = await wait.WaitAsync(CancellationToken.None);

            Assert.That(pendingMs, Is.Zero);
            Assert.That(_polls, Is.EqualTo(compilingPolls));
        }

        /// <summary>
        /// Verifies the time Unity needs to resolve and download packages does not count as a compilation that
        /// does not start.
        /// </summary>
        [Test]
        public async Task WaitAsync_WhenResolvingTakesLong_DoesNotCountAsPending()
        {
            int resolvingPolls = PollsUntilTimeout * 2;
            PackageLoadWait wait = CreateWait(isAnsweredAfter: resolvingPolls, isCompilingUntil: 0, onPoll: () => { });

            int pendingMs = await wait.WaitAsync(CancellationToken.None);

            Assert.That(pendingMs, Is.Zero);
            Assert.That(_polls, Is.EqualTo(resolvingPolls));
        }

        private PackageLoadWait CreateWait(int isAnsweredAfter, int isCompilingUntil, System.Action onPoll)
        {
            return new PackageLoadWait(
                () => _polls >= isAnsweredAfter,
                () => _polls < isCompilingUntil,
                () => false,
                ct =>
                {
                    _polls++;
                    onPoll();
                    return Task.CompletedTask;
                },
                _tracker);
        }
    }
}
