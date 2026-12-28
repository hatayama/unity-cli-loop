using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Adds up the times of statements by the source line they begin in.
    /// </summary>
    internal static class MeasuredLines
    {
        // The braces of a method run too, but say nothing unless something slow hides in them.
        private const double SmallestShareOfTrivialLine = 0.01;

        /// <summary>
        /// Returns the time of everything that ran, also of what belongs to no line.
        /// </summary>
        internal static double GetTotalMilliseconds(StatementTimes times, LineClockCost cost)
        {
            return Enumerable.Range(0, times.SlotCount).Sum(slot => GetMilliseconds(times, cost, slot));
        }

        /// <summary>
        /// Returns the lines that ran, the slowest first.
        /// </summary>
        internal static IReadOnlyList<LineTime> Find(
            IReadOnlyList<MeasuredMethod> methods,
            StatementTimes times,
            LineClockCost cost,
            MeasuredSource source)
        {
            double smallestTrivialMilliseconds = GetTotalMilliseconds(times, cost) * SmallestShareOfTrivialLine;
            return methods
                .SelectMany(method => method.Statements.Select((statement, index) => (
                    File: source.GetFile(method, statement),
                    Statement: statement,
                    Slot: method.FirstSlot + index)))
                .Where(entry => times.TotalsOf(entry.Slot).Runs > 0)
                .GroupBy(entry => (entry.File, entry.Statement.StartLine))
                .Select(line => new LineTime(
                    line.Key.File.AssetPath,
                    line.Key.File.GetCurrentLine(line.Key.StartLine),
                    line.Key.File.GetCode(line.Key.StartLine, line.Max(entry => entry.Statement.EndLine)),
                    line.Sum(entry => GetMilliseconds(times, cost, entry.Slot)),
                    line.Max(entry => times.TotalsOf(entry.Slot).Runs)))
                .Where(line => line.Milliseconds >= smallestTrivialMilliseconds || !IsTrivial(line.Code))
                .OrderByDescending(line => line.Milliseconds)
                .ThenBy(line => line.File, StringComparer.Ordinal)
                .ThenBy(line => line.Line)
                .ToArray();
        }

        private static double GetMilliseconds(StatementTimes times, LineClockCost cost, int slot)
        {
            return cost.RemoveFrom(times.TotalsOf(slot)) * 1000d / Stopwatch.Frequency;
        }

        private static bool IsTrivial(string code)
        {
            return code.Length > 0 && EditedLineMap.IsTrivialLine(code);
        }
    }
}
