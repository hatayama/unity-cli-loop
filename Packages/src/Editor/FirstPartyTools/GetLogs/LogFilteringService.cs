using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Log filtering service
    /// Single function: Pick the newest log entries and write them without repeating the same text
    /// Related classes: GetLogsTool, GetLogsUseCase, LogEntry
    /// </summary>
    public class LogFilteringService
    {
        /// <summary>
        /// Returns the newest maxCount logs, newest first. The same log several times in a row is one entry with its
        /// count, and a stack trace is written once: later entries name the entry that has it.
        /// </summary>
        public LogEntry[] FilterAndLimitLogs(UnityCliLoopConsoleLogEntry[] entries, int maxCount, bool includeStackTrace)
        {
            if (entries == null)
            {
                throw new ArgumentNullException(nameof(entries));
            }

            if (maxCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxCount), "maxCount must be zero or greater.");
            }

            int logCount = Math.Min(entries.Length, maxCount);
            List<LogEntry> result = new();
            Dictionary<string, int> entryIndexByStackTrace = new();
            for (int i = 0; i < logCount; i++)
            {
                UnityCliLoopConsoleLogEntry entry = entries[entries.Length - 1 - i];
                if (i > 0 && ReadsTheSame(entry, entries[entries.Length - i], includeStackTrace))
                {
                    result[result.Count - 1].Count++;
                    continue;
                }

                string stackTrace = includeStackTrace
                    ? WriteStackTraceOnce(entry.StackTrace, result.Count, entryIndexByStackTrace)
                    : null;
                result.Add(new LogEntry(type: entry.Type, message: entry.Message, count: 1, stackTrace: stackTrace));
            }

            return result.ToArray();
        }

        // Why the stack trace only counts when it is shown: without it, the same message from two places would be two
        // entries that nothing in the answer tells apart.
        private static bool ReadsTheSame(
            UnityCliLoopConsoleLogEntry entry,
            UnityCliLoopConsoleLogEntry other,
            bool includeStackTrace)
        {
            return entry.Type == other.Type
                && entry.Message == other.Message
                && (!includeStackTrace || entry.StackTrace == other.StackTrace);
        }

        // Why in the place of the stack trace and not in a field of its own: a reader who does not know about it would
        // take an empty stack trace for a log without one.
        private static string WriteStackTraceOnce(
            string stackTrace,
            int entryIndex,
            Dictionary<string, int> entryIndexByStackTrace)
        {
            if (string.IsNullOrEmpty(stackTrace) || entryIndexByStackTrace.TryAdd(stackTrace, entryIndex))
            {
                return stackTrace;
            }

            return $"same as Logs[{entryIndexByStackTrace[stackTrace]}]";
        }
    }
}
