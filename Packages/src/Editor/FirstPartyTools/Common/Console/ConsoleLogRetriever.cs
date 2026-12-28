using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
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

        private readonly Type _logEntriesType;
        private readonly Type _logEntryType;
        private readonly PropertyInfo _consoleFlagsProperty;
        private readonly MethodInfo _getCountMethod;
        private readonly MethodInfo _getEntryInternalMethod;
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
            _getFilteringTextMethod = _logEntriesType.GetMethod(GetFilteringTextMethodName, BindingFlags.Public | BindingFlags.Static);
            _setFilteringTextMethod = _logEntriesType.GetMethod(SetFilteringTextMethodName, BindingFlags.Public | BindingFlags.Static);
            _messageField = _logEntryType.GetField("message", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _modeField = _logEntryType.GetField("mode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _callstackTextStartField = _logEntryType.GetField("callstackTextStartUTF8", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _logModeClassifier = new ConsoleLogModeClassifier();

            // Missing members would otherwise surface as silently empty or zeroed log data,
            // so an internal Unity API change must fail here instead.
            if (_consoleFlagsProperty == null || _getCountMethod == null || _getEntryInternalMethod == null ||
                _messageField == null || _modeField == null || _callstackTextStartField == null)
            {
                throw new InvalidOperationException(
                    "Required LogEntries/LogEntry members not found. Unity version compatibility issue.");
            }
        }

        /// <summary>
        /// Gets all console logs regardless of current mask settings
        /// </summary>
        public List<LogEntryDto> GetAllLogs()
        {
            // Save original mask to restore later
            int originalMask = GetCurrentMask();

            using (CreateFilteringTextScope())
            {
                try
                {
                    // Temporarily set mask to show all log types (0x387 = Error + Warning + Log + Base)
                    SetMask(7); // This will convert to Unity's 0x387

                    List<LogEntryDto> logs = new();
                    int logCount = GetLogCount();

                    for (int i = 0; i < logCount; i++)
                    {
                        LogEntryDto entry = GetLogEntryAt(i);
                        if (entry != null)
                        {
                            logs.Add(entry);
                        }
                        else
                        {
                            Debug.LogWarning($"GetAllLogs: Failed to get log at index {i}");
                        }
                    }

                    return logs;
                }
                finally
                {
                    // Always restore original mask, even if an exception occurred
                    RestoreMask(originalMask);
                }
            }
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
        /// Gets logs of a specific type, temporarily adjusting mask if necessary
        /// </summary>
        public List<LogEntryDto> GetLogsByType(LogType logType)
        {
            // Save original mask to restore later
            int originalMask = GetCurrentMask();

            using (CreateFilteringTextScope())
            {
                try
                {
                    // Temporarily enable the specific log type we want
                    int targetMask = GetMaskForLogType(logType);
                    if (targetMask > 0)
                    {
                        SetMask(targetMask);
                    }
                    else
                    {
                        // If unknown type, show all types
                        SetMask(7);
                    }

                    List<LogEntryDto> logs = new();
                    int logCount = GetLogCount();
                    string targetUnityCliLoopLogType = ConvertLogTypeToUnityCliLoopLogType(logType);

                    for (int i = 0; i < logCount; i++)
                    {
                        LogEntryDto entry = GetLogEntryAt(i);
                        if (entry != null && entry.LogType == targetUnityCliLoopLogType)
                        {
                            logs.Add(entry);
                        }
                    }

                    return logs;
                }
                finally
                {
                    // Always restore original mask
                    RestoreMask(originalMask);
                }
            }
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
            int originalMask = GetCurrentMask();
            using (CreateFilteringTextScope())
            {
                try
                {
                    SetMask(7);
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
                finally
                {
                    RestoreMask(originalMask);
                }
            }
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

        /// <summary>
        /// Gets the appropriate mask value for a specific log type
        /// </summary>
        private int GetMaskForLogType(LogType logType)
        {
            return logType switch
            {
                LogType.Error => 1,
                LogType.Warning => 2,
                LogType.Log => 4,
                _ => 0
            };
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
