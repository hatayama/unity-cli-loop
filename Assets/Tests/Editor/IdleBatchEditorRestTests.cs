using System;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Infrastructure;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how long a batch Editor rests before its next main-loop turn.
    /// </summary>
    public sealed class IdleBatchEditorRestTests
    {
        /// <summary>
        /// Verifies an Editor with nothing to do rests for the whole milliseconds left of a 4 ms turn, and that a turn
        /// that already took about that long, as it does under Unity's own idle time, gets no rest on top.
        /// </summary>
        [TestCase(0.0, 4)]
        [TestCase(0.1, 3)]
        [TestCase(2.5, 1)]
        [TestCase(3.6, 0)]
        [TestCase(4.0, 0)]
        [TestCase(250.0, 0)]
        public void CalculateRestMilliseconds_WithNothingToDo_FillsTheTurn(double turnMilliseconds, int expected)
        {
            int rest = IdleBatchEditorRest.CalculateRestMilliseconds(
                TimeSpan.FromTicks((long)(turnMilliseconds * TimeSpan.TicksPerMillisecond)), false, false);

            Assert.That(rest, Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies neither a running game nor a running command is held up, however short the turn was.
        /// </summary>
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void CalculateRestMilliseconds_WhileTheGameOrACommandRuns_IsZero(bool isGameRunning, bool isCommandRunning)
        {
            int rest = IdleBatchEditorRest.CalculateRestMilliseconds(TimeSpan.Zero, isGameRunning, isCommandRunning);

            Assert.That(rest, Is.EqualTo(0));
        }
    }
}
