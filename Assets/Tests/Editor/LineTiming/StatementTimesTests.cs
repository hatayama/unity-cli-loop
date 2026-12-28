using System.Threading;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Checks the bookkeeping of the line measurement with made-up timestamps.
    /// </summary>
    public sealed class StatementTimesTests
    {
        private const int First = 1;
        private const int Second = 2;
        private const int InCalledMethod = 3;

        private StatementTimes _times;

        [SetUp]
        public void SetUp()
        {
            _times = new StatementTimes(4);
        }

        /// <summary>
        /// Verifies a statement gets the time until the next one starts, and the last one the time until the method ends.
        /// </summary>
        [Test]
        public void Step_GivesTheStatementTheTimeUntilTheNextOne()
        {
            int entered = _times.Enter();
            Resume(_times.BeginNamedMethod(100), 100);
            Resume(_times.Step(First, 110), 110);
            Resume(_times.Step(Second, 150), 150);
            Resume(_times.Exit(entered, 170), 170);

            Assert.That(_times.TotalsOf(StatementTimes.EntrySlot).Ticks, Is.EqualTo(10));
            Assert.That(_times.TotalsOf(First).Ticks, Is.EqualTo(40));
            Assert.That(_times.TotalsOf(Second).Ticks, Is.EqualTo(20));
            Assert.That(_times.TotalsOf(First).Runs, Is.EqualTo(1));
            Assert.That(_times.Calls, Is.EqualTo(1));
            Assert.That(_times.IsCounting, Is.False);
        }

        /// <summary>
        /// Verifies the time between a timestamp and the end of the bookkeeping goes to no statement.
        /// </summary>
        [Test]
        public void Resume_LeavesOutTheTimeOfTheBookkeeping()
        {
            int entered = _times.Enter();
            Resume(_times.BeginNamedMethod(100), 105);
            Resume(_times.Step(First, 110), 118);
            Resume(_times.Exit(entered, 120), 125);

            Assert.That(_times.TotalsOf(StatementTimes.EntrySlot).Ticks, Is.EqualTo(5));
            Assert.That(_times.TotalsOf(First).Ticks, Is.EqualTo(2));
        }

        /// <summary>
        /// Verifies a used method takes its time away from the calling statement, which goes on when the method ends.
        /// </summary>
        [Test]
        public void BeginCalledMethod_StopsTheTimeOfTheCallingStatement()
        {
            int entered = _times.Enter();
            Resume(_times.BeginNamedMethod(0), 0);
            Resume(_times.Step(First, 0), 0);

            int enteredCalled = _times.Enter();
            Resume(_times.BeginCalledMethod(10), 10);
            Resume(_times.Step(InCalledMethod, 10), 10);
            Resume(_times.Exit(enteredCalled, 40), 40);

            Resume(_times.Exit(entered, 45), 45);

            Assert.That(_times.TotalsOf(First).Ticks, Is.EqualTo(15));
            Assert.That(_times.TotalsOf(First).Runs, Is.EqualTo(1));
            Assert.That(_times.TotalsOf(First).Calls, Is.EqualTo(1));
            Assert.That(_times.TotalsOf(InCalledMethod).Ticks, Is.EqualTo(30));
            Assert.That(_times.Calls, Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies a used method counts nothing while the named method does not run.
        /// </summary>
        [Test]
        public void BeginCalledMethod_OutsideTheNamedMethod_CountsNothing()
        {
            int entered = _times.Enter();

            Assert.That(_times.BeginCalledMethod(10), Is.False);
            Assert.That(_times.Step(InCalledMethod, 20), Is.False);
            Assert.That(_times.Exit(entered, 30), Is.False);
            Assert.That(_times.TotalsOf(InCalledMethod).Runs, Is.Zero);
        }

        /// <summary>
        /// Verifies a call whose code lost the clock leaves its time with the calling statement, and does not end that one.
        /// </summary>
        [Test]
        public void Exit_ForACallThatNeverBegan_KeepsTheCallerRunning()
        {
            int entered = _times.Enter();
            Resume(_times.BeginNamedMethod(0), 0);
            Resume(_times.Step(First, 0), 0);

            int enteredCalled = _times.Enter();
            Assert.That(_times.Exit(enteredCalled, 30), Is.False);

            Resume(_times.Exit(entered, 50), 50);
            Assert.That(_times.TotalsOf(First).Ticks, Is.EqualTo(50));
        }

        /// <summary>
        /// Verifies the depth of calls is not limited.
        /// </summary>
        [Test]
        public void BeginNamedMethod_ManyTimesInsideItself_CountsEachCall()
        {
            const int depth = 1000;
            int[] entered = new int[depth];
            for (int i = 0; i < depth; i++)
            {
                entered[i] = _times.Enter();
                Resume(_times.BeginNamedMethod(i), i);
                Resume(_times.Step(First, i), i);
            }

            for (int i = depth - 1; i >= 0; i--)
            {
                Resume(_times.Exit(entered[i], depth), depth);
            }

            Assert.That(_times.Calls, Is.EqualTo(depth));
            Assert.That(_times.TotalsOf(First).Runs, Is.EqualTo(depth));
            Assert.That(_times.IsCounting, Is.False);
        }

        /// <summary>
        /// Verifies a call on another thread is noticed, but neither counted nor mixed with the running call of this thread.
        /// </summary>
        [Test]
        public void BeginNamedMethod_OnAnotherThread_LeavesTheRunningCallAlone()
        {
            int entered = _times.Enter();
            Resume(_times.BeginNamedMethod(0), 0);
            Resume(_times.Step(First, 0), 0);

            Thread thread = new Thread(() =>
            {
                int enteredOther = _times.Enter();
                _times.BeginNamedMethod(5);
                _times.Step(Second, 6);
                _times.Exit(enteredOther, 7);
            });
            thread.Start();
            thread.Join();

            Resume(_times.Exit(entered, 50), 50);
            Assert.That(_times.HasRunOnOtherThread, Is.True);
            Assert.That(_times.Calls, Is.EqualTo(1));
            Assert.That(_times.TotalsOf(First).Ticks, Is.EqualTo(50));
            Assert.That(_times.TotalsOf(Second).Runs, Is.Zero);
        }

        // Everything these calls note is counted.
        private void Resume(bool isCounted, long now)
        {
            Assert.That(isCounted, Is.True);
            _times.Resume(now);
        }
    }
}
