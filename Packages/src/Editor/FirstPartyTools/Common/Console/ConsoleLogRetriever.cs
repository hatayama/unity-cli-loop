using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Implementation of console log retrieval using reflection to access Unity's internal APIs
    /// </summary>
    public class ConsoleLogRetriever
    {
        private const string GetFilteringTextMethodName = "GetFilteringText";
        private const string SetFilteringTextMethodName = "SetFilteringText";

        // Values of Unity's internal ConsoleWindow.ConsoleFlags.
        private const int CollapseFlag = 1 << 0;
        private const int EveryLogLevelFlags = 1 << 7 | 1 << 8 | 1 << 9;
        private const int ShowTimestampFlag = 1 << 10;

        // Entries came within 2 milliseconds when measured.
        private const int EntryDelayLimitMilliseconds = 20;

        // A compile removes the errors of the one before, which moves later logs to other places. A game that writes the same
        // few logs every frame then has an equal log in front of a position, but not this many in a row.
        private const int EndEntryCount = 20;

        // Unity counts up to the number of lines it is asked for, however few the log has, which takes half a second for
        // int.MaxValue.
        private const int EndLineCount = 1000;

        private readonly Type _logEntriesType;
        private readonly Type _logEntryType;
        private readonly PropertyInfo _consoleFlagsProperty;
        private readonly MethodInfo _getCountMethod;
        private readonly MethodInfo _getEntryInternalMethod;
        private readonly MethodInfo _getLinesMethod;
        private readonly MethodInfo _getFilteringTextMethod;
        private readonly MethodInfo _setFilteringTextMethod;
        private readonly FieldInfo _messageField;
        private readonly FieldInfo _modeField;
        private readonly FieldInfo _callstackTextStartField;
        private readonly ConsoleLogModeClassifier _logModeClassifier;

        /// <summary>
        /// Initializes the retriever with necessary reflection types
        /// </summary>
        public ConsoleLogRetriever()
        {
            Assembly editorAssembly = Assembly.GetAssembly(typeof(EditorWindow));
            _logEntriesType = editorAssembly.GetType("UnityEditor.LogEntries");
            editorAssembly.GetType("UnityEditor.ConsoleWindow");

            if (_logEntriesType == null)
            {
                throw new InvalidOperationException("LogEntries type not found. Unity version compatibility issue.");
            }

            _logEntryType = editorAssembly.GetType("UnityEditor.LogEntry");
            if (_logEntryType == null)
            {
                throw new InvalidOperationException("LogEntry type not found. Unity version compatibility issue.");
            }

            // GetLogEntryAt runs once per console entry, so member lookups are resolved once here
            // instead of per entry; repeated GetMethod/GetField calls dominated get-logs latency.
            _consoleFlagsProperty = _logEntriesType.GetProperty("consoleFlags", BindingFlags.Public | BindingFlags.Static);
            _getCountMethod = _logEntriesType.GetMethod("GetCount", BindingFlags.Public | BindingFlags.Static);
            _getEntryInternalMethod = _logEntriesType.GetMethod("GetEntryInternal", BindingFlags.Public | BindingFlags.Static);
            _getLinesMethod = _logEntriesType.GetMethod("GetLinesAndModeFromEntryInternal", BindingFlags.Public | BindingFlags.Static);
            _getFilteringTextMethod = _logEntriesType.GetMethod(GetFilteringTextMethodName, BindingFlags.Public | BindingFlags.Static);
            _setFilteringTextMethod = _logEntriesType.GetMethod(SetFilteringTextMethodName, BindingFlags.Public | BindingFlags.Static);
            _messageField = _logEntryType.GetField("message", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _modeField = _logEntryType.GetField("mode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _callstackTextStartField = _logEntryType.GetField("callstackTextStartUTF8", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _logModeClassifier = new ConsoleLogModeClassifier();

            // Missing members would otherwise surface as silently empty or zeroed log data,
            // so an internal Unity API change must fail here instead.
            if (_consoleFlagsProperty == null || _getCountMethod == null || _getEntryInternalMethod == null ||
                _getLinesMethod == null || _messageField == null || _modeField == null || _callstackTextStartField == null)
            {
                throw new InvalidOperationException(
                    "Required LogEntries/LogEntry members not found. Unity version compatibility issue.");
            }
        }

        /// <summary>
        /// Gets all console logs, whatever the Console window shows of them
        /// </summary>
        public List<LogEntryDto> GetAllLogs()
        {
            return ReadEveryEntry(() => ReadEntries(0, GetLogCount()));
        }

        /// <summary>
        /// Gets the console logs behind a position, and the position behind the newest one. Without a position, or when the
        /// Console no longer holds the logs in front of it, all console logs are read
        /// </summary>
        internal (List<LogEntryDto> logs, ConsoleLogPosition next, bool isPositionLost) GetLogsAfter(
            ConsoleLogPosition position,
            Func<int> countReportedLogs)
        {
            return ReadEveryEntry(() =>
            {
                bool isPositionLost = position != null && !StillHolds(position, countReportedLogs);
                int firstIndex = position == null || isPositionLost ? 0 : position.EntryCount;
                int entryCount = GetLogCount();
                // Counted after the entries, so that none of their logs counts as a later one.
                ConsoleLogPosition next = ConsoleLogPosition.AtEndOf(entryCount, countReportedLogs(), IdentifyEnd);
                return (ReadEntries(firstIndex, entryCount), next, isPositionLost);
            });
        }

        private bool StillHolds(ConsoleLogPosition position, Func<int> countReportedLogs)
        {
            // Unity reports a log of another thread first and adds its entry a moment later. In between it looks as if an
            // older entry had gone, so only a loss that lasts is one.
            return SpinWait.SpinUntil(() =>
            {
                int entryCount = GetLogCount();
                // Counted after the entries, so that a log that comes in between cannot stand in for one that went.
                return position.IsStillIn(entryCount, countReportedLogs(), IdentifyEnd);
            }, EntryDelayLimitMilliseconds);
        }

        /// <summary>
        /// Runs a read while the Console shows each entry it holds, and gives the person using this Editor their view back
        /// </summary>
        private T ReadEveryEntry<T>(Func<T> read)
        {
            int originalMask = GetCurrentMask();

            using (CreateFilteringTextScope())
            {
                try
                {
                    // Collapsed logs share one entry, and the entry gives its time only while the Console shows times.
                    int everyEntryMask = (originalMask | EveryLogLevelFlags | ShowTimestampFlag) & ~CollapseFlag;
                    _consoleFlagsProperty.SetValue(null, everyEntryMask);
                    return read();
                }
                finally
                {
                    // Always restore original mask, even if an exception occurred
                    RestoreMask(originalMask);
                }
            }
        }

        private List<LogEntryDto> ReadEntries(int firstIndex, int entryCount)
        {
            List<LogEntryDto> logs = new(entryCount - firstIndex);
            for (int i = firstIndex; i < entryCount; i++)
            {
                LogEntryDto entry = GetLogEntryAt(i);
                if (entry != null)
                {
                    logs.Add(entry);
                }
            }

            return logs;
        }

        /// <summary>
        /// Returns text that tells the end of the first entries from other entries: the Editor process, and the time and text
        /// of the last few of them
        /// </summary>
        private string IdentifyEnd(int entryCount)
        {
            using System.Diagnostics.Process editor = System.Diagnostics.Process.GetCurrentProcess();
            StringBuilder end = new($"{editor.Id}\n");
            for (int i = Math.Max(0, entryCount - EndEntryCount); i < entryCount; i++)
            {
                end.Append(GetTextWithTime(i));
            }

            return end.ToString();
        }

        private string GetTextWithTime(int index)
        {
            object[] parameters = new object[] { index, EndLineCount, 0, string.Empty };
            _getLinesMethod.Invoke(null, parameters);
            return (string)parameters[3];
        }

        /// <summary>
        /// Puts back the console settings read with GetCurrentMask.
        /// </summary>
        public void RestoreMask(int maskFromGetCurrentMask)
        {
            _consoleFlagsProperty.SetValue(null, maskFromGetCurrentMask);
        }

        /// <summary>
        /// Converts Unity LogType to UnityCliLoopLogType
        /// </summary>
        private string ConvertLogTypeToUnityCliLoopLogType(LogType logType)
        {
            return logType switch
            {
                LogType.Error => UnityCliLoopLogType.Error,
                LogType.Assert => UnityCliLoopLogType.Error,
                LogType.Exception => UnityCliLoopLogType.Error,
                LogType.Warning => UnityCliLoopLogType.Warning,
                LogType.Log => UnityCliLoopLogType.Log,
                _ => UnityCliLoopLogType.Log  // Default unknown types to Log
            };
        }

        /// <summary>
        /// Creates a scope that temporarily disables Console text filtering during log retrieval.
        /// </summary>
        private ConsoleFilteringTextScope CreateFilteringTextScope()
        {
            if (_getFilteringTextMethod == null || _setFilteringTextMethod == null)
            {
                return null;
            }

            return new ConsoleFilteringTextScope(GetFilteringText, SetFilteringText);
        }

        /// <summary>
        /// Gets the current Unity Console text filter through Unity's internal API.
        /// </summary>
        private string GetFilteringText()
        {
            Debug.Assert(_getFilteringTextMethod != null, "Filtering text getter must be available before use.");

            object result = _getFilteringTextMethod.Invoke(null, null);
            return result?.ToString() ?? string.Empty;
        }

        /// <summary>
        /// Sets the current Unity Console text filter through Unity's internal API.
        /// </summary>
        private void SetFilteringText(string filteringText)
        {
            Debug.Assert(_setFilteringTextMethod != null, "Filtering text setter must be available before use.");
            Debug.Assert(filteringText != null, "Filtering text must not be null.");

            _setFilteringTextMethod.Invoke(null, new object[] { filteringText });
        }

        /// <summary>
        /// Gets the console settings as Unity's own flag bits. RestoreMask takes them back; SetMask reads its numbers differently.
        /// </summary>
        public int GetCurrentMask()
        {
            // Use the consoleFlags property discovered in the investigation
            object result = _consoleFlagsProperty.GetValue(null);
            return result != null ? (int)result : 0;
        }

        /// <summary>
        /// Shows only the given log types (1 = error, 2 = warning, 4 = log, added up) and keeps every other console setting.
        /// </summary>
        public void SetMask(int mask)
        {
            // Based on observed Unity Console mask patterns:
            // Base: 0x7, Log: +0x80, Warning: +0x100, Error: +0x200
            int unityMask = ConvertToUnityMask(mask);

            // Use the consoleFlags property
            _consoleFlagsProperty.SetValue(null, unityMask);
        }

        /// <summary>
        /// Converts simple mask (1=Error, 2=Warning, 4=Log) to Unity's internal mask format
        /// Preserves all existing console settings (Clear options, Collapse, Error Pause, etc.)
        /// </summary>
        private int ConvertToUnityMask(int simpleMask)
        {
            // Get current mask to preserve existing console settings
            int currentMask = GetCurrentMask();
            
            // Preserve all console settings except log type flags
            // Clear log type bits (0x80=Log, 0x100=Warning, 0x200=Error) but keep everything else
            int preservedSettings = currentMask & ~(0x80 | 0x100 | 0x200);
            
            // Start with preserved settings (includes Clear options, Collapse, Error Pause, etc.)
            int unityMask = preservedSettings;

            if ((simpleMask & 1) != 0) // Error
                unityMask |= 0x200;

            if ((simpleMask & 2) != 0) // Warning  
                unityMask |= 0x100;

            if ((simpleMask & 4) != 0) // Log
                unityMask |= 0x80;

            return unityMask;
        }

        /// <summary>
        /// Counts the C# compile errors the Console shows, whatever its current filters.
        /// </summary>
        public int CountScriptCompileErrors()
        {
            return ReadEveryEntry(CountScriptCompileErrorEntries);
        }

        private int CountScriptCompileErrorEntries()
        {
            int count = 0;
            int logCount = GetLogCount();
            object logEntryInstance = Activator.CreateInstance(_logEntryType);
            for (int i = 0; i < logCount; i++)
            {
                object[] parameters = new object[] { i, logEntryInstance };
                if (!(bool)_getEntryInternalMethod.Invoke(null, parameters))
                {
                    continue;
                }

                if (_logModeClassifier.IsScriptCompileError((int)_modeField.GetValue(logEntryInstance)))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Gets the total count of console entries using reflection
        /// </summary>
        public int GetLogCount()
        {
            object result = _getCountMethod.Invoke(null, null);
            return result != null ? (int)result : 0;
        }


        /// <summary>
        /// Gets a log entry at the specified index using reflection
        /// </summary>
        private LogEntryDto GetLogEntryAt(int index)
        {
            // Create LogEntry instance
            object logEntryInstance = Activator.CreateInstance(_logEntryType);

            // Call GetEntryInternal(int row, LogEntry outputEntry)
            object[] parameters = new object[] { index, logEntryInstance };
            bool success = (bool)_getEntryInternalMethod.Invoke(null, parameters);

            if (!success)
            {
                Debug.LogWarning($"GetEntryInternal failed for index {index}");
                return null;
            }

            // Extract data from LogEntry instance using cached field handles
            string fullMessage = _messageField.GetValue(logEntryInstance)?.ToString() ?? "";
            int mode = (int)_modeField.GetValue(logEntryInstance);
            int callstackTextStart = (int)_callstackTextStartField.GetValue(logEntryInstance);

            LogType logType = _logModeClassifier.Classify(mode);

            // Separate message and stack trace using Unity's internal boundary
            (string message, string stackTrace) = SeparateMessageAndStackTrace(fullMessage, callstackTextStart);

            string unityCliLoopLogType = ConvertLogTypeToUnityCliLoopLogType(logType);
            return new LogEntryDto(unityCliLoopLogType, message, stackTrace);
        }

        /// <summary>
        /// Converts a UTF-8 byte position to a character position in a string.
        /// Unity's LogEntry.callstackTextStartUTF8 provides byte offset, but
        /// string.Substring() requires character offset.
        /// </summary>
        private int ConvertUtf8BytePositionToCharPosition(string text, int utf8BytePosition)
        {
            if (string.IsNullOrEmpty(text) || utf8BytePosition <= 0)
            {
                return 0;
            }

            byte[] utf8Bytes = Encoding.UTF8.GetBytes(text);

            if (utf8BytePosition >= utf8Bytes.Length)
            {
                return text.Length;
            }

            string decodedPortion = Encoding.UTF8.GetString(utf8Bytes, 0, utf8BytePosition);
            return decodedPortion.Length;
        }

        /// <summary>
        /// Separates message and stack trace using Unity's internal callstack boundary
        /// </summary>
        private (string message, string stackTrace) SeparateMessageAndStackTrace(string fullMessage, int callstackTextStartUtf8)
        {
            if (string.IsNullOrEmpty(fullMessage)) return ("", "");

            int charPosition = ConvertUtf8BytePositionToCharPosition(fullMessage, callstackTextStartUtf8);

            if (charPosition <= 0 || charPosition >= fullMessage.Length)
            {
                return (fullMessage.Trim(), "");
            }

            string message = fullMessage.Substring(0, charPosition).Trim();
            string stackTrace = fullMessage.Substring(charPosition).Trim();

            return (message, stackTrace);
        }
    }

    /// <summary>
    /// Temporarily clears Unity Console text filtering and restores the original filter on dispose.
    /// </summary>
    internal sealed class ConsoleFilteringTextScope : IDisposable
    {
        private readonly Action<string> _setFilteringText;
        private readonly string _originalFilteringText;
        private readonly bool _shouldRestoreFilteringText;
        private bool _disposed;

        public ConsoleFilteringTextScope(Func<string> getFilteringText, Action<string> setFilteringText)
        {
            Debug.Assert(getFilteringText != null, "Filtering text getter must not be null.");
            Debug.Assert(setFilteringText != null, "Filtering text setter must not be null.");

            _setFilteringText = setFilteringText;
            _originalFilteringText = getFilteringText() ?? string.Empty;
            _shouldRestoreFilteringText = !string.IsNullOrEmpty(_originalFilteringText);

            if (!_shouldRestoreFilteringText)
            {
                return;
            }

            // Unity applies this text filter to LogEntries.GetCount/GetEntryInternal, so clear it for raw retrieval.
            _setFilteringText(string.Empty);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (!_shouldRestoreFilteringText)
            {
                return;
            }

            _setFilteringText(_originalFilteringText);
        }
    }
}
