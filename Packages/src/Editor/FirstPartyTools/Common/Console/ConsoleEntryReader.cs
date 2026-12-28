using System;
using System.Reflection;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads single entries of the Console through Unity's internal API. An index counts the entries the Console shows at that
    /// moment.
    /// </summary>
    internal sealed class ConsoleEntryReader
    {
        private delegate void GetLinesAndMode(int index, int lineCount, ref int mode, ref string lines);

        private readonly Type _logEntryType;
        private readonly MethodInfo _getEntryInternalMethod;
        private readonly GetLinesAndMode _getLinesAndMode;
        private readonly FieldInfo _messageField;
        private readonly FieldInfo _stackTraceStartField;
        private readonly ConsoleLogModeClassifier _logModeClassifier = new();

        internal ConsoleEntryReader(Type logEntriesType, Type logEntryType)
        {
            _logEntryType = logEntryType;
            // The members are looked up once, because these methods run once per entry.
            _getEntryInternalMethod = logEntriesType.GetMethod("GetEntryInternal", BindingFlags.Public | BindingFlags.Static);
            MethodInfo getLinesMethod = logEntriesType.GetMethod("GetLinesAndModeFromEntryInternal", BindingFlags.Public | BindingFlags.Static);
            _messageField = logEntryType.GetField("message", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _stackTraceStartField = logEntryType.GetField("callstackTextStartUTF16", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            // Missing members would otherwise surface as silently empty or zeroed log data,
            // so an internal Unity API change must fail here instead.
            if (_getEntryInternalMethod == null || getLinesMethod == null || _messageField == null || _stackTraceStartField == null)
            {
                throw new InvalidOperationException(
                    "Required LogEntries/LogEntry members not found. Unity version compatibility issue.");
            }

            // Called through reflection, the read of a type takes three times as long.
            _getLinesAndMode = (GetLinesAndMode)Delegate.CreateDelegate(typeof(GetLinesAndMode), getLinesMethod);
        }

        /// <summary>
        /// Reads the type of an entry without its text, which takes a small part of the time.
        /// </summary>
        internal string ReadLogType(int index)
        {
            return _logModeClassifier.Classify(ReadMode(index)) switch
            {
                LogType.Error => UnityCliLoopLogType.Error,
                LogType.Assert => UnityCliLoopLogType.Error,
                LogType.Exception => UnityCliLoopLogType.Error,
                LogType.Warning => UnityCliLoopLogType.Warning,
                _ => UnityCliLoopLogType.Log
            };
        }

        internal bool IsScriptCompileError(int index)
        {
            return _logModeClassifier.IsScriptCompileError(ReadMode(index));
        }

        /// <summary>
        /// Reads the message and the stack trace of an entry, which Unity keeps as one text, and where in it the stack trace
        /// starts.
        /// </summary>
        internal (string text, int stackTraceStart) ReadText(int index)
        {
            object entry = Activator.CreateInstance(_logEntryType);
            if (!(bool)_getEntryInternalMethod.Invoke(null, new object[] { index, entry }))
            {
                throw new InvalidOperationException($"The Console has no entry {index}.");
            }

            string text = (string)_messageField.GetValue(entry) ?? string.Empty;
            int stackTraceStart = (int)_stackTraceStartField.GetValue(entry);
            // An empty log has it at 0. Its stack trace is then taken for the message, which would show nothing otherwise.
            bool hasBothParts = stackTraceStart > 0 && stackTraceStart < text.Length;
            return (text, hasBothParts ? stackTraceStart : text.Length);
        }

        /// <summary>
        /// Reads the first lines of an entry as the Console window shows them, with the time of the log when it shows times.
        /// </summary>
        internal string ReadShownLines(int index, int lineCount)
        {
            return ReadLinesAndMode(index, lineCount).lines;
        }

        private int ReadMode(int index)
        {
            // Asked for no line, Unity gives no mode either.
            return ReadLinesAndMode(index, 1).mode;
        }

        private (string lines, int mode) ReadLinesAndMode(int index, int lineCount)
        {
            int mode = 0;
            string lines = string.Empty;
            _getLinesAndMode(index, lineCount, ref mode, ref lines);
            return (lines, mode);
        }
    }
}
