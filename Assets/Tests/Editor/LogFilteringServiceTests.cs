using System;
using System.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Unit tests for LogFilteringService
    /// Related classes: LogFilteringService, GetLogsUseCase, LogEntry
    /// </summary>
    [TestFixture]
    public class LogFilteringServiceTests
    {
        private LogFilteringService _service;

        [SetUp]
        public void SetUp()
        {
            _service = new LogFilteringService();
        }

        private static UnityCliLoopConsoleLogEntry CreateEntry(string message)
        {
            return new UnityCliLoopConsoleLogEntry(UnityCliLoopLogType.Log, message, $"stack of {message}");
        }

        /// <summary>
        /// Verifies entries are returned newest-first (input order reversed)
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_ReturnsEntriesNewestFirst()
        {
            UnityCliLoopConsoleLogEntry[] entries = { CreateEntry("oldest"), CreateEntry("middle"), CreateEntry("newest") };

            LogEntry[] result = _service.FilterAndLimitLogs(entries, 10, includeStackTrace: false);

            Assert.That(result.Length, Is.EqualTo(3));
            Assert.That(result[0].Message, Is.EqualTo("newest"));
            Assert.That(result[1].Message, Is.EqualTo("middle"));
            Assert.That(result[2].Message, Is.EqualTo("oldest"));
        }

        /// <summary>
        /// Verifies maxCount keeps only the newest entries when input exceeds the limit
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_LimitsToNewestEntries()
        {
            UnityCliLoopConsoleLogEntry[] entries = { CreateEntry("first"), CreateEntry("second"), CreateEntry("third"), CreateEntry("fourth") };

            LogEntry[] result = _service.FilterAndLimitLogs(entries, 2, includeStackTrace: false);

            Assert.That(result.Length, Is.EqualTo(2));
            Assert.That(result[0].Message, Is.EqualTo("fourth"));
            Assert.That(result[1].Message, Is.EqualTo("third"));
        }

        /// <summary>
        /// Verifies stack traces are included when includeStackTrace is true
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_IncludesStackTraceWhenRequested()
        {
            UnityCliLoopConsoleLogEntry[] entries = { CreateEntry("message") };

            LogEntry[] result = _service.FilterAndLimitLogs(entries, 10, includeStackTrace: true);

            Assert.That(result[0].StackTrace, Is.EqualTo("stack of message"));
        }

        /// <summary>
        /// Verifies stack traces are null when includeStackTrace is false
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_OmitsStackTraceWhenNotRequested()
        {
            UnityCliLoopConsoleLogEntry[] entries = { CreateEntry("message") };

            LogEntry[] result = _service.FilterAndLimitLogs(entries, 10, includeStackTrace: false);

            Assert.That(result[0].StackTrace, Is.Null);
        }

        /// <summary>
        /// Verifies the same log several times in a row becomes one entry with its count, and the order stays
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_JoinsTheSameLogInARow()
        {
            UnityCliLoopConsoleLogEntry[] entries = { CreateEntry("a"), CreateEntry("a"), CreateEntry("b"), CreateEntry("a") };

            LogEntry[] result = _service.FilterAndLimitLogs(entries, 10, includeStackTrace: true);

            Assert.That(result.Select(log => $"{log.Message} x{log.Count}"), Is.EqualTo(new[] { "a x1", "b x1", "a x2" }));
        }

        /// <summary>
        /// Verifies maxCount counts every log, not the entries they are joined into
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_CountsRepeatsAgainstMaxCount()
        {
            UnityCliLoopConsoleLogEntry[] entries = { CreateEntry("a"), CreateEntry("b"), CreateEntry("b"), CreateEntry("b") };

            LogEntry[] result = _service.FilterAndLimitLogs(entries, 2, includeStackTrace: false);

            Assert.That(result.Select(log => $"{log.Message} x{log.Count}"), Is.EqualTo(new[] { "b x2" }));
        }

        /// <summary>
        /// Verifies logs with the same message stay apart when their type differs
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_KeepsLogsOfDifferentTypesApart()
        {
            UnityCliLoopConsoleLogEntry[] entries =
            {
                new(UnityCliLoopLogType.Warning, "message", "stack"),
                new(UnityCliLoopLogType.Error, "message", "stack")
            };

            LogEntry[] result = _service.FilterAndLimitLogs(entries, 10, includeStackTrace: false);

            Assert.That(result.Select(log => log.Type), Is.EqualTo(new[] { UnityCliLoopLogType.Error, UnityCliLoopLogType.Warning }));
        }

        /// <summary>
        /// Verifies the same message from two places is joined only when the answer does not show where it came from
        /// </summary>
        [TestCase(false, 1)]
        [TestCase(true, 2)]
        public void FilterAndLimitLogs_KeepsDifferentStackTracesApartWhenShown(bool includeStackTrace, int expectedEntryCount)
        {
            UnityCliLoopConsoleLogEntry[] entries =
            {
                new(UnityCliLoopLogType.Log, "message", "stack one"),
                new(UnityCliLoopLogType.Log, "message", "stack two")
            };

            LogEntry[] result = _service.FilterAndLimitLogs(entries, 10, includeStackTrace);

            Assert.That(result.Length, Is.EqualTo(expectedEntryCount));
        }

        /// <summary>
        /// Verifies a stack trace is printed once, and later entries name the entry of the answer that has it
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_PrintsEachStackTraceOnce()
        {
            UnityCliLoopConsoleLogEntry[] entries =
            {
                new(UnityCliLoopLogType.Log, "fourth", "stack one"),
                new(UnityCliLoopLogType.Log, "third", "stack two"),
                new(UnityCliLoopLogType.Log, "second", "stack two"),
                new(UnityCliLoopLogType.Log, "first", "stack one"),
                new(UnityCliLoopLogType.Log, "first", "stack one")
            };

            LogEntry[] result = _service.FilterAndLimitLogs(entries, 10, includeStackTrace: true);

            Assert.That(
                result.Select(log => $"{log.Message}: {log.StackTrace}"),
                Is.EqualTo(new[]
                {
                    "first: stack one", "second: stack two", "third: same as Logs[1]", "fourth: same as Logs[0]"
                }));
        }

        /// <summary>
        /// Verifies logs without a stack trace do not point at each other
        /// </summary>
        [TestCase("")]
        [TestCase(null)]
        public void FilterAndLimitLogs_LeavesMissingStackTracesAsTheyAre(string missingStackTrace)
        {
            UnityCliLoopConsoleLogEntry[] entries =
            {
                new(UnityCliLoopLogType.Log, "older", missingStackTrace),
                new(UnityCliLoopLogType.Log, "newer", missingStackTrace)
            };

            LogEntry[] result = _service.FilterAndLimitLogs(entries, 10, includeStackTrace: true);

            Assert.That(result.Select(log => log.StackTrace), Is.EqualTo(new[] { missingStackTrace, missingStackTrace }));
        }

        /// <summary>
        /// Verifies maxCount of zero returns an empty array
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_WithZeroMaxCount_ReturnsEmptyArray()
        {
            UnityCliLoopConsoleLogEntry[] entries = { CreateEntry("message") };

            LogEntry[] result = _service.FilterAndLimitLogs(entries, 0, includeStackTrace: false);

            Assert.That(result, Is.Empty);
        }

        /// <summary>
        /// Verifies empty input returns an empty array
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_WithEmptyInput_ReturnsEmptyArray()
        {
            LogEntry[] result = _service.FilterAndLimitLogs(Array.Empty<UnityCliLoopConsoleLogEntry>(), 10, includeStackTrace: false);

            Assert.That(result, Is.Empty);
        }

        /// <summary>
        /// Verifies null entries are rejected with ArgumentNullException
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_WithNullEntries_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => _service.FilterAndLimitLogs(null, 10, includeStackTrace: false));
        }

        /// <summary>
        /// Verifies negative maxCount is rejected with ArgumentOutOfRangeException
        /// </summary>
        [Test]
        public void FilterAndLimitLogs_WithNegativeMaxCount_ThrowsArgumentOutOfRangeException()
        {
            UnityCliLoopConsoleLogEntry[] entries = { CreateEntry("message") };

            Assert.Throws<ArgumentOutOfRangeException>(() => _service.FilterAndLimitLogs(entries, -1, includeStackTrace: false));
        }
    }
}
