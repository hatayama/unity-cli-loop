using System.Diagnostics;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What the code added to the measured methods calls while they run. It is static because added code can only reach
    /// static members.
    /// </summary>
    internal static class LineClock
    {
        /// <summary>Gets the times, or null while nothing is measured.</summary>
        internal static StatementTimes Times;

        /// <summary>Runs before the body of a measured method.</summary>
        internal static void Enter(out int __state)
        {
            StatementTimes times = Times;
            __state = times == null ? StatementTimes.NotCounted : times.Enter();
        }

        /// <summary>Is the first thing in the body of the named method.</summary>
        internal static void BeginNamedMethod()
        {
            long now = Stopwatch.GetTimestamp();
            StatementTimes times = Times;
            if (times != null && times.BeginNamedMethod(now))
            {
                times.Resume(Stopwatch.GetTimestamp());
            }
        }

        /// <summary>Is the first thing in the body of a method the named one uses.</summary>
        internal static void BeginCalledMethod()
        {
            // Asked before the clock, because these methods also run where nothing is counted, and should stay fast there.
            StatementTimes times = Times;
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
            StatementTimes times = Times;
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
            StatementTimes times = Times;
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
