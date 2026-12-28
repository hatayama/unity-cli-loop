using System;
using System.Text.RegularExpressions;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One entry of the Console during a read. It gets its type and its text from Unity when they are first asked for, because
    /// the texts are what takes long in a Console with many entries.
    /// </summary>
    internal sealed class ConsoleEntry
    {
        private readonly ConsoleEntryReader _reader;
        private readonly int _index;
        private string _logType;
        private string _text;
        private string _message;
        private int _stackTraceStart;
        private int _stackTraceLength;

        internal ConsoleEntry(ConsoleEntryReader reader, int index)
        {
            _reader = reader;
            _index = index;
        }

        internal string LogType
        {
            get
            {
                _logType ??= _reader.ReadLogType(_index);
                return _logType;
            }
        }

        internal string Message
        {
            get
            {
                ReadText();
                return _message;
            }
        }

        internal string StackTrace
        {
            get
            {
                ReadText();
                return _text.Substring(_stackTraceStart, _stackTraceLength);
            }
        }

        /// <summary>
        /// Searches the stack trace without a copy of it, which would take as long as the search.
        /// </summary>
        internal bool StackTraceContains(string value, StringComparison comparison)
        {
            ReadText();
            return _text.IndexOf(value, _stackTraceStart, _stackTraceLength, comparison) >= 0;
        }

        /// <summary>
        /// Matches the stack trace as if it stood alone, so that ^ and $ mean its start and its end. An entry without a stack
        /// trace does not match, whatever the pattern.
        /// </summary>
        internal bool StackTraceMatches(Regex pattern)
        {
            ReadText();
            return _stackTraceLength > 0 && pattern.Match(_text, _stackTraceStart, _stackTraceLength).Success;
        }

        internal LogEntryDto ToLog()
        {
            return new LogEntryDto(LogType, Message, StackTrace);
        }

        private void ReadText()
        {
            if (_text != null)
            {
                return;
            }

            (string text, int stackTraceStart) = _reader.ReadText(_index);
            _text = text;
            _message = text.AsSpan(0, stackTraceStart).Trim().ToString();
            _stackTraceStart = text.Length - text.AsSpan(stackTraceStart).TrimStart().Length;
            _stackTraceLength = text.AsSpan(_stackTraceStart).TrimEnd().Length;
        }
    }
}
