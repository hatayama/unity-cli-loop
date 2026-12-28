using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Log retrieval service
    /// Single function: Retrieve Unity Console logs
    /// Related classes: LogGetter, GetLogsTool, GetLogsUseCase
    /// </summary>
    public class LogRetrievalService : IUnityCliLoopConsoleLogService
    {
        /// <summary>
        /// Retrieve logs of specified log type
        /// </summary>
        /// <param name="logType">Log type to retrieve</param>
        /// <returns>Log data</returns>
        public LogDisplayDto GetLogs(string logType)
        {
            if (string.Equals(logType, UnityCliLoopLogType.All, StringComparison.OrdinalIgnoreCase))
            {
                return LogGetter.GetAllConsoleLogs();
            }
            else
            {
                return LogGetter.GetConsoleLogsByType(logType);
            }
        }

        /// <summary>
        /// Retrieve the newest logs behind a position with search conditions
        /// </summary>
        public UnityCliLoopConsoleLogReading GetLogsAfter(
            ConsoleLogPosition position,
            string logType,
            string searchText,
            bool useRegex,
            bool searchInStackTrace,
            int maxCount)
        {
            (LogDisplayDto logs, ConsoleLogPosition next, bool isPositionLost) =
                LogGetter.GetConsoleLogsAfter(position, logType, searchText, useRegex, searchInStackTrace, maxCount);
            return new UnityCliLoopConsoleLogReading(ToSnapshots(logs.LogEntries), logs.TotalCount, next, isPositionLost);
        }

        UnityCliLoopConsoleLogResult IUnityCliLoopConsoleLogService.GetLogs(string logType)
        {
            LogDisplayDto logData = GetLogs(logType);
            return new UnityCliLoopConsoleLogResult(ToSnapshots(logData.LogEntries), logData.TotalCount);
        }

        private static UnityCliLoopConsoleLogEntry[] ToSnapshots(IReadOnlyList<LogEntryDto> entries)
        {
            UnityCliLoopConsoleLogEntry[] snapshots = new UnityCliLoopConsoleLogEntry[entries.Count];

            for (int i = 0; i < entries.Count; i++)
            {
                LogEntryDto entry = entries[i];
                snapshots[i] = new UnityCliLoopConsoleLogEntry(
                    entry.LogType,
                    entry.Message,
                    entry.StackTrace);
            }

            return snapshots;
        }
    }
}
