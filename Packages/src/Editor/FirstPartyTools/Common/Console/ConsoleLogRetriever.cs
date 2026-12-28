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
        private readonly PropertyInfo _consoleFlagsProperty;
        private readonly MethodInfo _getCountMethod;
        private readonly MethodInfo _getFilteringTextMethod;
        private readonly MethodInfo _setFilteringTextMethod;
        private readonly ConsoleEntryReader _entryReader;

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

            Type logEntryType = editorAssembly.GetType("UnityEditor.LogEntry");
            if (logEntryType == null)
            {
                throw new InvalidOperationException("LogEntry type not found. Unity version compatibility issue.");
            }

            _consoleFlagsProperty = _logEntriesType.GetProperty("consoleFlags", BindingFlags.Public | BindingFlags.Static);
            _getCountMethod = _logEntriesType.GetMethod("GetCount", BindingFlags.Public | BindingFlags.Static);
            _getFilteringTextMethod = _logEntriesType.GetMethod(GetFilteringTextMethodName, BindingFlags.Public | BindingFlags.Static);
            _setFilteringTextMethod = _logEntriesType.GetMethod(SetFilteringTextMethodName, BindingFlags.Public | BindingFlags.Static);
            _entryReader = new ConsoleEntryReader(_logEntriesType, logEntryType);

            // Missing members would otherwise surface as silently empty or zeroed log data,
            // so an internal Unity API change must fail here instead.
            if (_consoleFlagsProperty == null || _getCountMethod == null)
            {
                throw new InvalidOperationException(
                    "Required LogEntries members not found. Unity version compatibility issue.");
            }
        }

        /// <summary>
        /// Gets all console logs, whatever the Console window shows of them
        /// </summary>
        public List<LogEntryDto> GetAllLogs()
        {
            return new List<LogEntryDto>(GetLogs(_ => true).LogEntries);
        }

        /// <summary>
        /// Gets the console logs that are wanted, whatever the Console window shows of them
        /// </summary>
        internal LogDisplayDto GetLogs(Func<ConsoleEntry, bool> isWanted)
        {
            return ReadEveryEntry(() => ReadNewestEntries(0, GetLogCount(), isWanted, int.MaxValue));
        }

        /// <summary>
        /// Gets the newest of the wanted console logs behind a position, at most maxCount, with the count of all of them, and
        /// the position behind the newest log of the Console. Without a position, or when the Console no longer holds the logs
        /// in front of it, it goes through all console logs
        /// </summary>
        internal (LogDisplayDto logs, ConsoleLogPosition next, bool isPositionLost) GetLogsAfter(
            ConsoleLogPosition position,
            Func<ConsoleEntry, bool> isWanted,
            int maxCount,
            Func<int> countReportedLogs)
        {
            return ReadEveryEntry(() =>
            {
                bool isPositionLost = position != null && !StillHolds(position, countReportedLogs);
                int firstIndex = position == null || isPositionLost ? 0 : position.EntryCount;
                int entryCount = GetLogCount();
                // Counted after the entries, so that none of their logs counts as a later one.
                ConsoleLogPosition next = ConsoleLogPosition.AtEndOf(entryCount, countReportedLogs(), IdentifyEnd);
                return (ReadNewestEntries(firstIndex, entryCount, isWanted, maxCount), next, isPositionLost);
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

        /// <summary>
        /// Reads the newest of the wanted entries, at most maxCount, and counts all of them
        /// </summary>
        private LogDisplayDto ReadNewestEntries(
            int firstIndex,
            int entryCount,
            Func<ConsoleEntry, bool> isWanted,
            int maxCount)
        {
            List<LogEntryDto> logs = new();
            int wantedCount = 0;
            // From the newest one on, so that the older ones only have to be counted once there are enough logs.
            for (int i = entryCount - 1; i >= firstIndex; i--)
            {
                ConsoleEntry entry = new(_entryReader, i);
                if (!isWanted(entry))
                {
                    continue;
                }

                wantedCount++;
                if (logs.Count < maxCount)
                {
                    logs.Add(entry.ToLog());
                }
            }

            logs.Reverse();
            return new LogDisplayDto(logs.ToArray(), wantedCount);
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
                end.Append(_entryReader.ReadShownLines(i, EndLineCount));
            }

            return end.ToString();
        }

        /// <summary>
        /// Puts back the console settings read with GetCurrentMask.
        /// </summary>
        public void RestoreMask(int maskFromGetCurrentMask)
        {
            _consoleFlagsProperty.SetValue(null, maskFromGetCurrentMask);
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
            for (int i = 0; i < logCount; i++)
            {
                if (_entryReader.IsScriptCompileError(i))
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
