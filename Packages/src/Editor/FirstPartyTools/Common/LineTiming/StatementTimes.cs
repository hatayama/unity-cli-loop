using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Adds up how long each statement of the measured methods runs: the time from its start to the start of the next one.
    /// It only counts inside calls of the named method, all of them on one thread. The caller hands in the timestamps, so
    /// that the bookkeeping itself stays out of them.
    /// </summary>
    internal sealed class StatementTimes
    {
        /// <summary>What stands for the result of Enter where nothing is measured.</summary>
        internal const int NotCounted = -1;

        /// <summary>The slot of the time between entering a method and its first statement. It belongs to no statement.</summary>
        internal const int EntrySlot = 0;

        private readonly StatementTotals[] _totals;

        // The slot that runs in each active call, the outermost call first.
        private int[] _runningSlots = new int[64];
        private int _depth;
        private long _resumedAt;

        internal int SlotCount => _totals.Length;

        /// <summary>How often the named method ran.</summary>
        internal long Calls { get; private set; }

        /// <summary>Whether the named method also ran on another thread, where it is not measured.</summary>
        internal bool HasRunOnOtherThread { get; set; }

        /// <summary>Whether a call of the named method is running, so that time is counted.</summary>
        internal bool IsCounting => _depth > 0;

        /// <param name="slotCount">The number of slots the statements use, EntrySlot included.</param>
        internal StatementTimes(int slotCount)
        {
            if (slotCount <= EntrySlot)
            {
                throw new ArgumentOutOfRangeException(nameof(slotCount), slotCount, "At least the entry slot is needed.");
            }

            _totals = new StatementTotals[slotCount];
        }

        internal StatementTotals TotalsOf(int slot)
        {
            return _totals[slot];
        }

        /// <summary>
        /// Returns what Exit needs to end the call that begins now.
        /// </summary>
        internal int Enter()
        {
            return _depth;
        }

        /// <summary>
        /// Notes that the body of the named method begins.
        /// </summary>
        internal void BeginNamedMethod(long now)
        {
            Calls++;
            Push(now);
        }

        /// <summary>
        /// Notes that the body of a method begins which the named one may use. Returns false when it is not counted, for
        /// example because something else called it.
        /// </summary>
        internal bool BeginCalledMethod(long now)
        {
            if (!IsCounting)
            {
                return false;
            }

            Push(now);
            return true;
        }

        /// <summary>
        /// Notes that the statement of the slot begins, which ends the one before it. Returns false when it is not counted.
        /// </summary>
        internal bool Step(int slot, long now)
        {
            if (!IsCounting)
            {
                return false;
            }

            EndRunningStatement(now);
            _runningSlots[_depth - 1] = slot;
            _totals[slot].Runs++;
            return true;
        }

        /// <summary>
        /// Notes the end of a call, also when an exception ends it. Returns false when the call was not counted.
        /// </summary>
        internal bool Exit(int entered, long now)
        {
            if (entered == NotCounted || entered >= _depth)
            {
                return false;
            }

            EndRunningStatement(now);
            _depth = entered;
            return true;
        }

        /// <summary>
        /// Starts the clock of the running statement after the bookkeeping of the method called before.
        /// </summary>
        internal void Resume(long now)
        {
            _resumedAt = now;
        }

        private void EndRunningStatement(long now)
        {
            ref StatementTotals running = ref _totals[_runningSlots[_depth - 1]];
            running.Ticks += now - _resumedAt;
            running.Steps++;
        }

        private void Push(long now)
        {
            if (_depth > 0)
            {
                ref StatementTotals caller = ref _totals[_runningSlots[_depth - 1]];
                caller.Ticks += now - _resumedAt;
                caller.Calls++;
            }

            if (_depth == _runningSlots.Length)
            {
                Array.Resize(ref _runningSlots, _depth * 2);
            }

            _runningSlots[_depth] = EntrySlot;
            _depth++;
        }
    }

    /// <summary>
    /// What is known about one statement.
    /// </summary>
    internal struct StatementTotals
    {
        /// <summary>Timestamp ticks, the cost of measuring included.</summary>
        internal long Ticks;

        /// <summary>How often the statement started.</summary>
        internal long Runs;

        /// <summary>How often the next statement or the end of the method ended its time.</summary>
        internal long Steps;

        /// <summary>How often a call of a measured method interrupted its time.</summary>
        internal long Calls;
    }
}
