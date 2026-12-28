using System;
using UnityEditor;
using UnityEngine;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A class that provides a general-purpose static API for retrieving console logs.
    /// Uses ConsoleLogRetriever to access Unity's console logs directly via reflection.
    /// </summary>
    public static class LogGetter
    {
        private static readonly ConsoleLogRetriever LogRetriever;

        // One for the whole domain, because the count has to go on between two reads.
        private static readonly ConsoleLogCounter ReportedLogs = new();

        // Unity classifies csc.rsp compiler diagnostics as LogType.Log internally,
        // so without message-based detection they would be invisible to Error/Warning filters.
        // Note: Debug.Log messages matching ": error CSxxxx" / ": warning CSxxxx" will also
        // be treated as compiler diagnostics. This is by design.
        private static readonly Regex CompilerErrorPattern = new Regex(@":\s*error CS\d+\b", RegexOptions.Compiled);
        private static readonly Regex CompilerWarningPattern = new Regex(@":\s*warning CS\d+\b", RegexOptions.Compiled);

        // AI clients typically poll get-logs with the same search pattern repeatedly, so the
        // last user pattern is kept compiled instead of being re-built on every request.
        private static Regex _cachedSearchRegex;

        // User-supplied patterns can backtrack pathologically; the match timeout keeps a bad
        // pattern from stalling the Editor main thread while scanning every log entry.
        private static readonly TimeSpan SearchRegexMatchTimeout = TimeSpan.FromSeconds(2);

        static LogGetter()
        {
            LogRetriever = new ConsoleLogRetriever();
        }

        internal static void InitializeForEditorStartup()
        {
            Debug.Assert(LogRetriever != null, "LogRetriever must be initialized");
            ReportedLogs.ResumeAfterDomainReload();
        }

        private static string NormalizeUnityCliLoopLogType(string unityCliLoopLogType)
        {
            if (string.Equals(unityCliLoopLogType, UnityCliLoopLogType.Error, StringComparison.OrdinalIgnoreCase))
            {
                return UnityCliLoopLogType.Error;
            }

            if (string.Equals(unityCliLoopLogType, UnityCliLoopLogType.Warning, StringComparison.OrdinalIgnoreCase))
            {
                return UnityCliLoopLogType.Warning;
            }

            if (string.Equals(unityCliLoopLogType, UnityCliLoopLogType.Log, StringComparison.OrdinalIgnoreCase))
            {
                return UnityCliLoopLogType.Log;
            }

            if (string.Equals(unityCliLoopLogType, UnityCliLoopLogType.All, StringComparison.OrdinalIgnoreCase))
            {
                return UnityCliLoopLogType.All;
            }

            // Reading an unknown type as another one would answer with no entries, which looks like a Console without them.
            throw new ArgumentException(
                $"Unknown log type '{unityCliLoopLogType}'. Valid values: {UnityCliLoopLogType.Error}, " +
                $"{UnityCliLoopLogType.Warning}, {UnityCliLoopLogType.Log}, {UnityCliLoopLogType.All}.",
                nameof(unityCliLoopLogType));
        }

        private static bool IsAssertionLikeEntry(ConsoleEntry entry)
        {
            // Every name below contains this word and most stack traces do not, so one search is enough for them.
            if (!entry.StackTraceContains("Assert", StringComparison.Ordinal))
            {
                return false;
            }

            return entry.StackTraceContains("Debug:LogAssertion", StringComparison.Ordinal)
                || entry.StackTraceContains("Debug.LogAssertion", StringComparison.Ordinal)
                || entry.StackTraceContains("Debug:Assert", StringComparison.Ordinal)
                || entry.StackTraceContains("Debug.Assert", StringComparison.Ordinal);
        }

        private static bool IsCompilerDiagnosticMessage(ConsoleEntry entry, Regex pattern)
        {
            return entry.LogType == UnityCliLoopLogType.Log && pattern.IsMatch(entry.Message);
        }

        private static bool IsErrorFamilyEntry(ConsoleEntry entry)
        {
            return entry.LogType == UnityCliLoopLogType.Error
                || IsAssertionLikeEntry(entry)
                || IsCompilerDiagnosticMessage(entry, CompilerErrorPattern);
        }

        private static bool IsWarningFamilyEntry(ConsoleEntry entry)
        {
            return entry.LogType == UnityCliLoopLogType.Warning
                || IsCompilerDiagnosticMessage(entry, CompilerWarningPattern);
        }

        private static bool IsOfType(ConsoleEntry entry, string normalizedLogType)
        {
            return normalizedLogType switch
            {
                UnityCliLoopLogType.All => true,
                UnityCliLoopLogType.Error => IsErrorFamilyEntry(entry),
                UnityCliLoopLogType.Warning => IsWarningFamilyEntry(entry),
                _ => entry.LogType == UnityCliLoopLogType.Log
            };
        }

        /// <summary>
        /// Gives the logs the type they were asked for by. Unity keeps some of them as another one, such as compiler errors that
        /// are plain logs to it.
        /// </summary>
        private static LogDisplayDto WithAskedType(LogDisplayDto logs, string normalizedLogType)
        {
            if (normalizedLogType == UnityCliLoopLogType.All)
            {
                return logs;
            }

            LogEntryDto[] entries = Array.ConvertAll(
                logs.LogEntries,
                log => new LogEntryDto(normalizedLogType, log.Message, log.StackTrace));
            return new LogDisplayDto(entries, logs.TotalCount);
        }

        /// <summary>
        /// Retrieves all console logs and returns them as a LogDisplayDto.
        /// </summary>
        /// <returns>The retrieved log data.</returns>
        public static LogDisplayDto GetAllConsoleLogs()
        {
            System.Collections.Generic.List<LogEntryDto> logEntries = LogRetriever.GetAllLogs();
            return new LogDisplayDto(logEntries.ToArray(), logEntries.Count);
        }

        /// <summary>
        /// Directly retrieves an array of console log entries.
        /// </summary>
        /// <returns>An array of log entries.</returns>
        public static LogEntryDto[] GetConsoleLogEntries()
        {
            return LogRetriever.GetAllLogs().ToArray();
        }

        /// <summary>
        /// Filters and retrieves console logs by log type.
        /// </summary>
        /// <param name="logType">The log type to filter by (if "All", all types are retrieved).</param>
        /// <returns>The filtered log data.</returns>
        public static LogDisplayDto GetConsoleLogsByType(string logType)
        {
            string normalizedLogType = NormalizeUnityCliLoopLogType(logType);
            LogDisplayDto logs = LogRetriever.GetLogs(entry => IsOfType(entry, normalizedLogType));
            return WithAskedType(logs, normalizedLogType);
        }

        /// <summary>
        /// Retrieves the console logs behind a position, filters them by log type, and searches within message content.
        /// </summary>
        /// <param name="position">The position to read on from (if null, all logs are read).</param>
        /// <param name="logType">The log type to filter by (if "All", all types are included).</param>
        /// <param name="searchText">The text to search for within messages (if null or empty, no search is performed).</param>
        /// <param name="useRegex">Whether to use regular expression for search.</param>
        /// <param name="searchInStackTrace">Whether to search within stack trace as well.</param>
        /// <param name="maxCount">How many of the filtered logs to return at most, the newest ones.</param>
        /// <returns>The filtered logs with the count of all of them, the position behind the newest log of the Console, and
        /// whether the given position was lost, so that all logs were read.</returns>
        internal static (LogDisplayDto logs, ConsoleLogPosition next, bool isPositionLost) GetConsoleLogsAfter(
            ConsoleLogPosition position,
            string logType,
            string searchText,
            bool useRegex,
            bool searchInStackTrace,
            int maxCount)
        {
            string normalizedLogType = NormalizeUnityCliLoopLogType(logType);
            Func<ConsoleEntry, bool> containsText = CreateTextSearch(searchText, useRegex, searchInStackTrace);
            // The type comes first, because it can rule an entry out without reading its text.
            (LogDisplayDto logs, ConsoleLogPosition next, bool isPositionLost) = LogRetriever.GetLogsAfter(
                position,
                entry => IsOfType(entry, normalizedLogType) && containsText(entry),
                maxCount,
                ReportedLogs.GetCount);
            return (WithAskedType(logs, normalizedLogType), next, isPositionLost);
        }

        private static Func<ConsoleEntry, bool> CreateTextSearch(string searchText, bool useRegex, bool searchInStackTrace)
        {
            if (string.IsNullOrEmpty(searchText))
            {
                return _ => true;
            }

            if (useRegex)
            {
                Regex regex = GetOrCreateSearchRegex(searchText);
                return entry => regex.IsMatch(entry.Message)
                    || (searchInStackTrace && entry.StackTraceMatches(regex));
            }

            return entry => entry.Message.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0
                || (searchInStackTrace && entry.StackTraceContains(searchText, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Returns a compiled regex for the user search pattern, reusing the previous
        /// instance when the pattern is unchanged
        /// </summary>
        private static Regex GetOrCreateSearchRegex(string searchText)
        {
            if (_cachedSearchRegex == null || _cachedSearchRegex.ToString() != searchText)
            {
                _cachedSearchRegex = new Regex(searchText, RegexOptions.Compiled, SearchRegexMatchTimeout);
            }

            return _cachedSearchRegex;
        }

        /// <summary>
        /// Gets the total number of console logs.
        /// </summary>
        /// <returns>The total number of logs.</returns>
        public static int GetConsoleLogCount()
        {
            return LogRetriever.GetLogCount();
        }

        /// <summary>
        /// Clears the logs of the custom log manager.
        /// </summary>
        public static void ClearCustomLogs()
        {
            // This method is no longer needed since we're using ConsoleLogRetriever
            // Console logs are managed by Unity itself
        }
    }
}
