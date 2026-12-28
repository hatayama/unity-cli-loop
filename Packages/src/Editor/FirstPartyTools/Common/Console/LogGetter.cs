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

        private static bool IsAssertionLikeEntry(LogEntryDto entry)
        {
            if (entry == null)
            {
                return false;
            }

            if (string.IsNullOrEmpty(entry.StackTrace))
            {
                return false;
            }

            if (entry.StackTrace.IndexOf("Debug:LogAssertion", StringComparison.Ordinal) >= 0)
            {
                return true;
            }

            if (entry.StackTrace.IndexOf("Debug.LogAssertion", StringComparison.Ordinal) >= 0)
            {
                return true;
            }

            if (entry.StackTrace.IndexOf("Debug:Assert", StringComparison.Ordinal) >= 0)
            {
                return true;
            }

            return entry.StackTrace.IndexOf("Debug.Assert", StringComparison.Ordinal) >= 0;
        }

        private static bool IsCompilerDiagnosticMessage(LogEntryDto entry, Regex pattern)
        {
            if (entry == null)
            {
                return false;
            }

            if (!string.Equals(entry.LogType, UnityCliLoopLogType.Log, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return pattern.IsMatch(entry.Message);
        }

        private static bool IsErrorFamilyEntry(LogEntryDto entry)
        {
            if (entry == null)
            {
                return false;
            }

            if (string.Equals(entry.LogType, UnityCliLoopLogType.Error, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (IsAssertionLikeEntry(entry))
            {
                return true;
            }

            return IsCompilerDiagnosticMessage(entry, CompilerErrorPattern);
        }

        private static bool IsWarningFamilyEntry(LogEntryDto entry)
        {
            if (entry == null)
            {
                return false;
            }

            if (string.Equals(entry.LogType, UnityCliLoopLogType.Warning, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return IsCompilerDiagnosticMessage(entry, CompilerWarningPattern);
        }

        private static List<LogEntryDto> GetFamilyEntries(
            List<LogEntryDto> allEntries,
            Func<LogEntryDto, bool> familyPredicate,
            string targetLogType)
        {
            List<LogEntryDto> familyEntries = new(allEntries.Count);

            foreach (LogEntryDto entry in allEntries)
            {
                if (!familyPredicate(entry))
                {
                    continue;
                }

                if (string.Equals(entry.LogType, targetLogType, StringComparison.OrdinalIgnoreCase))
                {
                    familyEntries.Add(entry);
                    continue;
                }

                LogEntryDto normalizedEntry = new(targetLogType, entry.Message, entry.StackTrace);
                familyEntries.Add(normalizedEntry);
            }

            return familyEntries;
        }

        private static List<LogEntryDto> SelectByType(List<LogEntryDto> allEntries, string logType)
        {
            string normalizedLogType = NormalizeUnityCliLoopLogType(logType);

            if (string.Equals(normalizedLogType, UnityCliLoopLogType.All, StringComparison.Ordinal))
            {
                return allEntries;
            }

            if (string.Equals(normalizedLogType, UnityCliLoopLogType.Error, StringComparison.Ordinal))
            {
                return GetFamilyEntries(allEntries, IsErrorFamilyEntry, UnityCliLoopLogType.Error);
            }

            if (string.Equals(normalizedLogType, UnityCliLoopLogType.Warning, StringComparison.Ordinal))
            {
                return GetFamilyEntries(allEntries, IsWarningFamilyEntry, UnityCliLoopLogType.Warning);
            }

            return allEntries.FindAll(entry => entry.LogType == UnityCliLoopLogType.Log);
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
            List<LogEntryDto> entries = SelectByType(LogRetriever.GetAllLogs(), logType);
            return new LogDisplayDto(entries.ToArray(), entries.Count);
        }

        /// <summary>
        /// Retrieves the console logs behind a position, filters them by log type, and searches within message content.
        /// </summary>
        /// <param name="position">The position to read on from (if null, all logs are read).</param>
        /// <param name="logType">The log type to filter by (if "All", all types are included).</param>
        /// <param name="searchText">The text to search for within messages (if null or empty, no search is performed).</param>
        /// <param name="useRegex">Whether to use regular expression for search.</param>
        /// <param name="searchInStackTrace">Whether to search within stack trace as well.</param>
        /// <returns>The filtered logs, the position behind the newest log of the Console, and whether the given position was
        /// lost, so that all logs were read.</returns>
        internal static (List<LogEntryDto> logs, ConsoleLogPosition next, bool isPositionLost) GetConsoleLogsAfter(
            ConsoleLogPosition position,
            string logType,
            string searchText,
            bool useRegex,
            bool searchInStackTrace)
        {
            (List<LogEntryDto> allEntries, ConsoleLogPosition next, bool isPositionLost) =
                LogRetriever.GetLogsAfter(position, ReportedLogs.GetCount);
            List<LogEntryDto> entriesOfType = SelectByType(allEntries, logType);
            return (SelectByText(entriesOfType, searchText, useRegex, searchInStackTrace), next, isPositionLost);
        }

        private static List<LogEntryDto> SelectByText(
            List<LogEntryDto> entries,
            string searchText,
            bool useRegex,
            bool searchInStackTrace)
        {
            if (string.IsNullOrEmpty(searchText))
            {
                return entries;
            }

            if (useRegex)
            {
                Regex regex = GetOrCreateSearchRegex(searchText);
                return entries.FindAll(entry =>
                {
                    bool messageMatch = regex.IsMatch(entry.Message);
                    bool stackTraceMatch = searchInStackTrace && !string.IsNullOrEmpty(entry.StackTrace) && regex.IsMatch(entry.StackTrace);
                    return messageMatch || stackTraceMatch;
                });
            }

            return entries.FindAll(entry =>
            {
                bool messageMatch = entry.Message.IndexOf(searchText, System.StringComparison.OrdinalIgnoreCase) >= 0;
                bool stackTraceMatch = searchInStackTrace && !string.IsNullOrEmpty(entry.StackTrace) &&
                                     entry.StackTrace.IndexOf(searchText, System.StringComparison.OrdinalIgnoreCase) >= 0;
                return messageMatch || stackTraceMatch;
            });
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
