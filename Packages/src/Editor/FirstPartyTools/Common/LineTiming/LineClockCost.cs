using System;
using System.Runtime.CompilerServices;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// How much of a recorded time is the measuring itself. Without it, a statement that runs a million times would look
    /// slow only because it was measured a million times.
    /// </summary>
    internal readonly struct LineClockCost
    {
        private const int Rounds = 5;
        private const int RunsPerRound = 5_000;
        private const int CallerSlot = 1;
        private const int CalleeSlot = 2;
        private const int SlotCount = 3;

        private readonly double _ticksPerStep;
        private readonly double _ticksPerCall;

        /// <param name="ticksPerStep">What the end of a statement adds to its time.</param>
        /// <param name="ticksPerCall">What a call of a measured method adds to the calling statement.</param>
        internal LineClockCost(double ticksPerStep, double ticksPerCall)
        {
            Debug.Assert(ticksPerStep >= 0d, "a step cannot cost less than nothing");
            Debug.Assert(ticksPerCall >= 0d, "a call cannot cost less than nothing");

            _ticksPerStep = ticksPerStep;
            _ticksPerCall = ticksPerCall;
        }

        /// <summary>
        /// Returns the ticks the statement itself took.
        /// </summary>
        internal double RemoveFrom(StatementTotals totals)
        {
            return Math.Max(0d, totals.Ticks - totals.Steps * _ticksPerStep - totals.Calls * _ticksPerCall);
        }

        /// <summary>
        /// Finds out the cost on this machine, which takes a few milliseconds. No measurement may be running.
        /// </summary>
        internal static LineClockCost Measure()
        {
            // The smallest of several rounds, because the first one includes compiling the methods, and the system can
            // interrupt any of them.
            double ticksPerStep = double.MaxValue;
            double ticksPerCall = double.MaxValue;
            for (int round = 0; round < Rounds; round++)
            {
                ticksPerStep = Math.Min(ticksPerStep, MeasureCaller(false));
                ticksPerCall = Math.Min(ticksPerCall, MeasureCaller(true));
            }

            return new LineClockCost(ticksPerStep, Math.Max(0d, ticksPerCall - ticksPerStep));
        }

        // Returns the ticks a statement gets that does nothing, or nothing but calling a measured method.
        private static double MeasureCaller(bool callsMeasuredMethod)
        {
            StatementTimes times = new StatementTimes(SlotCount);
            LineClock.Start(times);
            try
            {
                LineClock.Enter(out int entered);
                LineClock.BeginNamedMethod();
                for (int run = 0; run < RunsPerRound; run++)
                {
                    LineClock.Step(CallerSlot);
                    if (callsMeasuredMethod)
                    {
                        CallMeasuredMethod();
                    }
                }

                LineClock.Exit(entered);
            }
            finally
            {
                LineClock.Stop();
            }

            return (double)times.TotalsOf(CallerSlot).Ticks / RunsPerRound;
        }

        // Has the shape a measured method gets.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CallMeasuredMethod()
        {
            LineClock.Enter(out int entered);
            try
            {
                LineClock.BeginCalledMethod();
                LineClock.Step(CalleeSlot);
            }
            finally
            {
                LineClock.Exit(entered);
            }
        }
    }
}
