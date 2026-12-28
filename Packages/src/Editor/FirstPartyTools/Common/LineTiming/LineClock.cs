using System;
using System.Diagnostics;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What the code added to the measured methods calls while they run. It is static because added code can only reach
    /// static members.
    /// </summary>
    internal static class LineClock
    {
        // Only the measured thread has it. Another thread can stay in a measured method for as long as it likes, also after
        // the measurement has ended, and must never write into the times of this one or the next.
        [ThreadStatic]
        private static StatementTimes _times;

        private static volatile bool _hasOtherThreadRunNamedMethod;

        /// <summary>Whether something is measured. Only the measured thread knows.</summary>
        internal static bool IsRunning => _times != null;

        /// <summary>
        /// Counts what this thread runs from now on.
        /// </summary>
        internal static void Start(StatementTimes times)
        {
            if (IsRunning)
            {
                throw new InvalidOperationException("The clock already runs.");
            }

            _hasOtherThreadRunNamedMethod = false;
            _times = times ?? throw new ArgumentNullException(nameof(times));
        }

        /// <summary>
        /// Ends the counting. Does nothing when the clock does not run.
        /// </summary>
        internal static void Stop()
        {
            if (!IsRunning)
            {
                return;
            }

            _times.HasRunOnOtherThread = _hasOtherThreadRunNamedMethod;
            _times = null;
        }

        /// <summary>Runs before the body of a measured method.</summary>
        internal static void Enter(out int __state)
        {
            StatementTimes times = _times;
            __state = times == null ? StatementTimes.NotCounted : times.Enter();
        }

        /// <summary>Is the first thing in the body of the named method.</summary>
        internal static void BeginNamedMethod()
        {
            long now = Stopwatch.GetTimestamp();
            StatementTimes times = _times;
            if (times == null)
            {
                _hasOtherThreadRunNamedMethod = true;
                return;
            }

            times.BeginNamedMethod(now);
            times.Resume(Stopwatch.GetTimestamp());
        }

        /// <summary>Is the first thing in the body of a method the named one uses.</summary>
        internal static void BeginCalledMethod()
        {
            // Asked before the clock, because these methods also run where nothing is counted, and should stay fast there.
            StatementTimes times = _times;
            if (times == null || !times.IsCounting)
            {
                return;
            }

            if (times.BeginCalledMethod(Stopwatch.GetTimestamp()))
            {
                times.Resume(Stopwatch.GetTimestamp());
            }
        }

        /// <summary>Runs before each statement.</summary>
        internal static void Step(int slot)
        {
            StatementTimes times = _times;
            if (times == null || !times.IsCounting)
            {
                return;
            }

            if (times.Step(slot, Stopwatch.GetTimestamp()))
            {
                times.Resume(Stopwatch.GetTimestamp());
            }
        }

        /// <summary>Runs after the body, however it ends.</summary>
        internal static void Exit(int __state)
        {
            StatementTimes times = _times;
            if (times == null || !times.IsCounting)
            {
                return;
            }

            if (times.Exit(__state, Stopwatch.GetTimestamp()))
            {
                times.Resume(Stopwatch.GetTimestamp());
            }
        }
    }
}
