using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Practical tests for ConsoleLogRetriever functionality
    /// Validates mask operations and reflection features in real scenarios
    /// </summary>
    public class ConsoleLogRetrieverTests
    {
        private ConsoleLogRetriever retriever;
        private int originalMask;
        private UnityEngine.StackTraceLogType originalErrorStackTraceType;
        private UnityEngine.StackTraceLogType originalLogStackTraceType;

        [SetUp]
        public void SetUp()
        {
            retriever = new ConsoleLogRetriever();
            originalMask = retriever.GetCurrentMask();
            // Why pin this: uloop run-tests turns log stack traces off by default, and these tests are
            // about how the retriever splits a log entry that has one.
            originalErrorStackTraceType = UnityEngine.Application.GetStackTraceLogType(UnityEngine.LogType.Error);
            UnityEngine.Application.SetStackTraceLogType(UnityEngine.LogType.Error, UnityEngine.StackTraceLogType.ScriptOnly);
            originalLogStackTraceType = UnityEngine.Application.GetStackTraceLogType(UnityEngine.LogType.Log);
            UnityEngine.Application.SetStackTraceLogType(UnityEngine.LogType.Log, UnityEngine.StackTraceLogType.ScriptOnly);
        }

        [TearDown]
        public void TearDown()
        {
            // The filter belongs to the person using this Editor, and Unity keeps it for every other Editor on the machine.
            retriever.RestoreMask(originalMask);
            UnityEngine.Application.SetStackTraceLogType(UnityEngine.LogType.Error, originalErrorStackTraceType);
            UnityEngine.Application.SetStackTraceLogType(UnityEngine.LogType.Log, originalLogStackTraceType);
        }

        [Test]
        public void GetAllLogs_WithMaskAllOff_StillReturnsAllLogs()
        {
            // This test verifies that GetAllLogs() can retrieve all console logs
            // even when the console mask is set to 0 (all types hidden).
            // This is the core functionality requirement - bypassing mask restrictions.
            
            // Arrange - Generate unique test logs
            string uniqueTestId = System.Guid.NewGuid().ToString("N")[..8];
            string testLogMessage = $"TestLog_{uniqueTestId}";
            string testWarningMessage = $"TestWarning_{uniqueTestId}";
            string testErrorMessage = $"TestError_{uniqueTestId}";

            LogAssert.Expect(UnityEngine.LogType.Log, testLogMessage);
            LogAssert.Expect(UnityEngine.LogType.Warning, testWarningMessage);
            LogAssert.Expect(UnityEngine.LogType.Error, testErrorMessage);

            Debug.Log(testLogMessage);
            Debug.LogWarning(testWarningMessage);
            Debug.LogError(testErrorMessage);

            // Set mask to completely off (normally nothing would be visible)
            retriever.SetMask(0);

            // Act - GetAllLogs should retrieve all logs regardless of mask
            List<LogEntryDto> allLogs = retriever.GetAllLogs();

            // Assert - All logs should be retrieved even with mask off
            Assert.IsNotNull(allLogs);
            Assert.IsTrue(allLogs.Any(log => log.Message.Contains(testLogMessage)), 
                "Log should be retrieved even with mask off");
            Assert.IsTrue(allLogs.Any(log => log.Message.Contains(testWarningMessage)), 
                "Warning should be retrieved even with mask off");
            Assert.IsTrue(allLogs.Any(log => log.Message.Contains(testErrorMessage)), 
                "Error should be retrieved even with mask off");
        }

        /// <summary>
        /// What: GetAllLogs routes assertion mode flags through the classifier and returns Error severity.
        /// </summary>
        [Test]
        public void GetAllLogs_WhenDebugAssertFails_ReturnsErrorEntry()
        {
            string uniqueTestId = System.Guid.NewGuid().ToString("N")[..8];
            string testMessage = $"AssertionMode_{uniqueTestId}";
            LogAssert.Expect(LogType.Assert, testMessage);
            Debug.Assert(false, testMessage);

            List<LogEntryDto> logs = new ConsoleLogRetriever().GetAllLogs();

            LogEntryDto assertionLog = logs.FirstOrDefault(log => log.Message.Contains(testMessage));
            Assert.IsNotNull(assertionLog, "Assertion log should be found");
            Assert.That(assertionLog.LogType, Is.EqualTo(UnityCliLoopLogType.Error));
        }


        /// <summary>
        /// Verifies a read leaves the Console filter as the person using this Editor set it.
        /// </summary>
        [Test]
        public void GetAllLogs_WithWarningsOnlyShown_LeavesTheFilterAsItWas()
        {
            retriever.SetMask(2); // Warning only
            int maskBeforeCall = retriever.GetCurrentMask();

            retriever.GetAllLogs();

            Assert.That(retriever.GetCurrentMask(), Is.EqualTo(maskBeforeCall));
        }

        /// <summary>
        /// Verifies a read that fails half way also leaves the Console filter as the person using this Editor set it.
        /// </summary>
        [Test]
        public void GetLogs_WhenAMatchFails_LeavesTheFilterAsItWas()
        {
            Debug.Log("any log");
            retriever.SetMask(2); // Warning only
            int maskBeforeCall = retriever.GetCurrentMask();

            Assert.Throws<TimeoutException>(() => retriever.GetLogs(_ => throw new TimeoutException()));

            Assert.That(retriever.GetCurrentMask(), Is.EqualTo(maskBeforeCall));
        }

        /// <summary>
        /// Verifies an entry is split where its stack trace starts, whatever the message looks like, and that both parts come
        /// without the space around them.
        /// </summary>
        [TestCase("two\nlines")]
        [TestCase("  space around it  ")]
        [TestCase("a line break at the end\n")]
        [TestCase("日本語と🎮の\n二行")]
        public void GetAllLogs_WithAStackTrace_SplitsTheEntryWhereItStarts(string message)
        {
            Debug.Log(message);

            LogEntryDto log = retriever.GetAllLogs().Last();

            Assert.That(log.Message, Is.EqualTo(message.Trim()));
            Assert.That(log.StackTrace, Does.StartWith("UnityEngine.Debug:Log (object)\n"));
            Assert.That(log.StackTrace, Does.EndWith(")"));
        }

        /// <summary>
        /// Verifies the whole text of an entry without a stack trace is its message.
        /// </summary>
        [TestCase("two\nlines")]
        [TestCase("")]
        public void GetAllLogs_WithoutAStackTrace_ReturnsTheWholeTextAsTheMessage(string message)
        {
            UnityEngine.Application.SetStackTraceLogType(UnityEngine.LogType.Log, UnityEngine.StackTraceLogType.None);
            Debug.Log(message);

            LogEntryDto log = retriever.GetAllLogs().Last();

            Assert.That(log.Message, Is.EqualTo(message));
            Assert.That(log.StackTrace, Is.Empty);
        }

        /// <summary>
        /// Verifies an empty log is returned with its stack trace as the message, which tells where the log came from.
        /// </summary>
        [Test]
        public void GetAllLogs_WithAnEmptyLog_ReturnsItsStackTraceAsTheMessage()
        {
            Debug.Log("");

            LogEntryDto log = retriever.GetAllLogs().Last();

            Assert.That(log.Message, Does.StartWith("UnityEngine.Debug:Log (object)\n"));
            Assert.That(log.StackTrace, Is.Empty);
        }

        /// <summary>
        /// Verifies a Console that collapses repeated logs into one still gives each of them.
        /// </summary>
        [Test]
        public void GetAllLogs_WithRepeatedLogsCollapsed_ReturnsEachOfThem()
        {
            string message = $"Collapsed_{System.Guid.NewGuid().ToString("N")[..8]}";
            retriever.RestoreMask(retriever.GetCurrentMask() | 1); // Unity's Collapse flag

            for (int i = 0; i < 3; i++)
            {
                Debug.Log(message);
            }

            Assert.That(retriever.GetAllLogs().Count(log => log.Message == message), Is.EqualTo(3));
        }

        /// <summary>
        /// Verifies the reader itself stops at the limit, because an answer looks the same when it reads all logs and only the
        /// newest ones are shown.
        /// </summary>
        [Test]
        public void GetLogsAfter_WithMoreLogsThanMaxCount_ReturnsTheNewestAndCountsAll()
        {
            ConsoleUtility.ClearConsole();
            Debug.Log("oldest");
            Debug.Log("middle");
            Debug.Log("newest");

            (LogDisplayDto logs, _, _) = retriever.GetLogsAfter(null, _ => true, 2, () => 0);

            Assert.That(logs.LogEntries.Select(log => log.Message), Is.EqualTo(new[] { "middle", "newest" }));
            Assert.That(logs.TotalCount, Is.EqualTo(3));
        }

        /// <summary>
        /// Verifies a log of another thread, which Unity reports a moment before it adds the entry, is not taken for a loss.
        /// </summary>
        [Test]
        public void GetLogsAfter_WithAnEntryThatComesAfterItsReport_KeepsThePosition()
        {
            Debug.Log("before");
            (_, ConsoleLogPosition position, _) = ReadLogsAfter(null, () => 0);
            int looks = 0;

            (LogEntryDto[] logs, _, bool isPositionLost) = ReadLogsAfter(position, () =>
            {
                looks++;
                if (looks == 2)
                {
                    Debug.Log("late");
                }

                return 1;
            });

            Assert.That(isPositionLost, Is.False);
            Assert.That(logs.Select(log => log.Message), Is.EqualTo(new[] { "late" }));
        }

        /// <summary>
        /// Verifies a read behind a position is quick. Asked for all lines of one log, Unity alone takes half a second.
        /// </summary>
        [Test]
        public void GetLogsAfter_WithAPosition_DoesNotHoldTheEditorUp()
        {
            ConsoleUtility.ClearConsole();
            Debug.Log("before");
            (_, ConsoleLogPosition position, _) = ReadLogsAfter(null, () => 0);

            double fastest = double.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                ReadLogsAfter(position, () => 0);
                fastest = System.Math.Min(fastest, watch.Elapsed.TotalMilliseconds);
            }

            Assert.That(fastest, Is.LessThan(100));
        }

        /// <summary>
        /// Verifies logs that come while a position is checked do not stand in for one that was cleared.
        /// </summary>
        [Test]
        public void GetLogsAfter_WithLogsThatComeDuringTheCheck_NoticesTheClear()
        {
            ConsoleUtility.ClearConsole();
            (_, ConsoleLogPosition position, _) = ReadLogsAfter(null, () => 0);

            Debug.Log("cleared");
            ConsoleUtility.ClearConsole();
            int reported = 1;
            (_, _, bool isPositionLost) = ReadLogsAfter(position, () =>
            {
                int reportedBefore = reported;
                if (reported < 4)
                {
                    reported++;
                    Debug.Log("meanwhile");
                }

                return reportedBefore;
            });

            Assert.That(isPositionLost, Is.True);
        }

        /// <summary>
        /// Verifies a new log is not left out because the last log before the position came again behind it within the same
        /// second.
        /// </summary>
        [Test]
        public void GetLogsAfter_WithANewLogInFrontOfTheSameLastOne_NoticesTheClear()
        {
            // The stack traces would tell the two last logs apart as well.
            UnityEngine.Application.SetStackTraceLogType(UnityEngine.LogType.Log, UnityEngine.StackTraceLogType.None);
            ConsoleUtility.ClearConsole();
            Debug.Log("old");
            Debug.Log("the same log");
            (_, ConsoleLogPosition position, _) = ReadLogsAfter(null, () => 0);

            ConsoleUtility.ClearConsole();
            Debug.Log("new");
            Debug.Log("the same log");
            (LogEntryDto[] logs, _, bool isPositionLost) = ReadLogsAfter(position, () => 0);

            Assert.That(isPositionLost, Is.True);
            Assert.That(logs.Select(log => log.Message), Is.EqualTo(new[] { "new", "the same log" }));
        }

        /// <summary>
        /// Verifies the time of a log tells it from the same log before a clear, when Unity reported neither of them and the
        /// Console shows no times.
        /// </summary>
        [Test]
        public async Task GetLogsAfter_WithTheSameUnreportedLogASecondLater_NoticesTheClear()
        {
            retriever.RestoreMask(retriever.GetCurrentMask() & ~(1 << 10)); // Unity's Show Timestamp flag
            // The stack traces would tell the two logs apart as well.
            UnityEngine.Application.SetStackTraceLogType(UnityEngine.LogType.Log, UnityEngine.StackTraceLogType.None);

            ConsoleUtility.ClearConsole();
            Debug.Log("the same log");
            (_, ConsoleLogPosition position, _) = ReadLogsAfter(null, () => 0);

            await Task.Delay(1100);
            ConsoleUtility.ClearConsole();
            Debug.Log("the same log");
            (_, _, bool isPositionLost) = ReadLogsAfter(position, () => 0);

            Assert.That(isPositionLost, Is.True);
        }

        /// <summary>
        /// Verifies a filter read with GetCurrentMask comes back exactly after another one was set.
        /// </summary>
        [Test]
        public void RestoreMask_WithAFilterReadBefore_PutsItBack()
        {
            retriever.SetMask(1);
            int errorsOnly = retriever.GetCurrentMask();
            retriever.SetMask(6);

            retriever.RestoreMask(errorsOnly);

            Assert.That(retriever.GetCurrentMask(), Is.EqualTo(errorsOnly));
        }

        [Test]
        public void SetMask_WithUnityInternalValues_WorksCorrectly()
        {
            // This test verifies that SetMask() correctly converts simple mask values
            // to Unity's internal mask format and that the conversion works properly.
            // Tests the mask conversion logic (0x387, 0x200, 0x100, 0x80).
            
            // Arrange & Act - Test Unity internal mask values
            // 7 = Error(1) + Warning(2) + Log(4) = show all types
            retriever.SetMask(7);
            int allMask = retriever.GetCurrentMask();

            retriever.SetMask(1); // Error only
            int errorMask = retriever.GetCurrentMask();

            retriever.SetMask(2); // Warning only  
            int warningMask = retriever.GetCurrentMask();

            retriever.SetMask(4); // Log only
            int logMask = retriever.GetCurrentMask();

            // Assert - Mask settings should be reflected correctly
            Assert.Greater(allMask, errorMask, "All mask should have higher value than error only");
            Assert.Greater(allMask, warningMask, "All mask should have higher value than warning only");
            Assert.Greater(allMask, logMask, "All mask should have higher value than log only");
            
            // Unity internal value conversion should work correctly (0x387, 0x200, 0x100, 0x80)
            Assert.IsTrue((allMask & 0x200) != 0, "All mask should include error bit");
            Assert.IsTrue((allMask & 0x100) != 0, "All mask should include warning bit");
            Assert.IsTrue((allMask & 0x80) != 0, "All mask should include log bit");
        }

        [Test]
        public void LogEntry_MessageSeparation_WorksCorrectly()
        {
            // This test verifies that callstackTextStartUTF16 correctly separates
            // message content from stack trace content, regardless of whether
            // stack trace is present or not.
            // NOTE: Please check that Console settings are configured to show stack traces
            
            // Arrange - Generate simple log message
            string uniqueTestId = System.Guid.NewGuid().ToString("N")[..8];
            string testMessage = $"MessageSeparation_{uniqueTestId}";
            
            LogAssert.Expect(UnityEngine.LogType.Log, testMessage);
            Debug.Log(testMessage);

            // Act
            List<LogEntryDto> logs = retriever.GetAllLogs();

            // Assert - Message separation should work correctly
            LogEntryDto testLog = logs.FirstOrDefault(log => log.Message.Contains(testMessage));
            Assert.IsNotNull(testLog, "Test log should be found");
            
            // Message should be exactly what we logged (clean separation)
            Assert.AreEqual(testMessage, testLog.Message.Trim(), 
                "Message should match exactly what was logged");
            
            // Message should not contain stack trace patterns
            Assert.IsFalse(testLog.Message.Contains("Debug:Log") || testLog.Message.Contains("Debug.Log"), 
                "Message should not contain Debug.Log calls");
            Assert.IsFalse(testLog.Message.Contains("(at "), 
                "Message should not contain file location patterns");
            
            // If stack trace exists, it should not contain our message
            if (!string.IsNullOrEmpty(testLog.StackTrace))
            {
                Assert.IsFalse(testLog.StackTrace.Contains(uniqueTestId), 
                    "Stack trace should not contain our unique message content");
            }
            
            // Verify that message and stack trace are properly separated
            Assert.IsNotNull(testLog.Message, "Message should never be null");
            Assert.IsNotNull(testLog.StackTrace, "StackTrace should never be null (may be empty)");
        }

        [Test]
        public void LogEntry_MessageWithStackTrace_SeparatedCorrectly()
        {
            // This test verifies that Debug.Log with context object generates stack trace
            // and that callstackTextStartUTF16 correctly separates message from stack trace.
            // NOTE: Please check that Console settings are configured to show stack traces
            
            // Arrange - Generate log with stack trace by providing context
            string uniqueTestId = System.Guid.NewGuid().ToString("N")[..8];
            string testMessage = $"MessageWithStack_{uniqueTestId}";
            
            // Create a dummy GameObject to use as context (this generates stack trace)
            GameObject testObject = new("TestObject");
            
            LogAssert.Expect(UnityEngine.LogType.Log, testMessage);
            Debug.Log(testMessage, testObject);

            // Act
            List<LogEntryDto> logs = retriever.GetAllLogs();

            // Assert - Message and stack trace should be separated
            LogEntryDto testLog = logs.FirstOrDefault(log => log.Message.Contains(testMessage));
            Assert.IsNotNull(testLog, "Test log should be found");
            
            // Message should contain only our message, not stack trace
            Assert.AreEqual(testMessage, testLog.Message.Trim(), 
                "Message should contain only the logged message");
            
            Assert.IsTrue(testLog.StackTrace.Contains("Debug:Log") || testLog.StackTrace.Contains("Debug.Log"), 
                "Stack trace should contain Debug.Log reference");
            
            // Message should not contain stack trace content
            Assert.IsFalse(testLog.Message.Contains("Debug:Log") || testLog.Message.Contains("Debug.Log"), 
                "Message should not contain stack trace content");
            
            // Cleanup
            UnityEngine.Object.DestroyImmediate(testObject);
        }

        [Test]
        public void LogEntry_MessageWithColons_NotConfusedWithStackTrace()
        {
            // This test verifies that messages containing colons (like timestamps, URLs, etc.)
            // are not incorrectly treated as stack traces when using callstackTextStartUTF16.
            
            // Arrange - Generate message with colons that could confuse string-based parsing
            string uniqueTestId = System.Guid.NewGuid().ToString("N")[..8];
            string testMessage = $"Time: 12:34:56, URL: https://example.com:8080, Test_{uniqueTestId}";
            
            LogAssert.Expect(UnityEngine.LogType.Log, testMessage);
            Debug.Log(testMessage);

            // Act
            List<LogEntryDto> logs = retriever.GetAllLogs();

            // Assert - Message with colons should be properly identified
            LogEntryDto testLog = logs.FirstOrDefault(log => log.Message.Contains(uniqueTestId));
            Assert.IsNotNull(testLog, "Test log should be found");
            
            // Entire message should be in message field, not stack trace
            Assert.IsTrue(testLog.Message.Contains("Time: 12:34:56"), 
                "Message should contain timestamp with colons");
            Assert.IsTrue(testLog.Message.Contains("https://example.com:8080"), 
                "Message should contain URL with colons and port");
            
            // Stack trace should not contain our message content
            if (!string.IsNullOrEmpty(testLog.StackTrace))
            {
                Assert.IsFalse(testLog.StackTrace.Contains(uniqueTestId), 
                    "Stack trace should not contain our message content");
            }
        }

        [Test]
        public void LogEntry_ErrorWithStackTrace_SeparatedCorrectly()
        {
            // This test verifies that error logs with automatic stack traces
            // are correctly separated using callstackTextStartUTF16.
            // NOTE: Please check that Console settings are configured to show stack traces
            
            // Arrange - Generate error log (errors automatically include stack trace)
            string uniqueTestId = System.Guid.NewGuid().ToString("N")[..8];
            string testErrorMessage = $"TestError_{uniqueTestId}";
            
            LogAssert.Expect(UnityEngine.LogType.Error, testErrorMessage);
            Debug.LogError(testErrorMessage);

            // Act
            List<LogEntryDto> logs = retriever.GetAllLogs();

            // Assert - Error should have message and stack trace separated
            LogEntryDto testLog = logs.FirstOrDefault(log => 
                log.LogType == UnityCliLoopLogType.Error && log.Message.Contains(testErrorMessage));
            Assert.IsNotNull(testLog, "Test error log should be found");
            
            // Message should be clean
            Assert.AreEqual(testErrorMessage, testLog.Message.Trim(), 
                "Error message should be clean without stack trace");
            
            // Error should have stack trace
            Assert.IsFalse(string.IsNullOrEmpty(testLog.StackTrace), 
                "Error log should have stack trace");
            
            // Stack trace should contain meaningful content
            Assert.IsTrue(testLog.StackTrace.Contains("Debug:LogError") || 
                         testLog.StackTrace.Contains("Debug.LogError") ||
                         testLog.StackTrace.Contains("ConsoleLogRetrieverTests"), 
                "Stack trace should contain Debug.LogError or test method reference");
        }

        [Test]
        public void GetLogCount_ReflectionAccess_ReturnsCurrentCount()
        {
            // This test verifies that GetLogCount() uses reflection to access Unity's
            // internal log count and returns a valid count value.
            // This validates the reflection-based log counting functionality.
            
            // Arrange - Record count before adding new log
            int countBefore = retriever.GetLogCount();

            string uniqueTestId = System.Guid.NewGuid().ToString("N")[..8];
            string testMessage = $"CountTest_{uniqueTestId}";
            
            Debug.Log(testMessage);

            // Act
            int countAfter = retriever.GetLogCount();

            // Assert - Reflection should return a valid count even when Unity reports zero visible entries.
            Assert.GreaterOrEqual(countAfter, countBefore, 
                "Log count should not decrease after adding a log");
            Assert.GreaterOrEqual(countAfter, 0, "Log count should not be negative");
        }

        [Test]
        public void ConsoleLogRetriever_ReflectionInitialization_SucceedsWithoutException()
        {
            // This test verifies that ConsoleLogRetriever can be initialized using reflection
            // to access Unity's internal LogEntries and ConsoleWindow types without errors.
            // This validates the core reflection setup and type discovery.

            // Act & Assert - Reflection-based initialization should succeed
            Assert.DoesNotThrow(() => {
                ConsoleLogRetriever newRetriever = new();

                // Basic reflection functionality should work
                int count = newRetriever.GetLogCount();
                int mask = newRetriever.GetCurrentMask();
                List<LogEntryDto> logs = newRetriever.GetAllLogs();

                Assert.GreaterOrEqual(count, 0);
                Assert.GreaterOrEqual(mask, 0);
                Assert.IsNotNull(logs);
            }, "ConsoleLogRetriever should initialize and work without exceptions");
        }

        [Test]
        public void LogEntry_MultiByte_JapaneseMessage_SeparatedCorrectly()
        {
            // Unity gives the start of the stack trace both in UTF-8 bytes and in characters, and
            // string.Substring() requires characters. For multi-byte characters like Japanese
            // (3 bytes per char in UTF-8), the boundary will be wrong if the bytes are used.

            // Arrange - Generate log with Japanese message
            string uniqueTestId = System.Guid.NewGuid().ToString("N")[..8];
            string japaneseMessage = $"日本語テスト_{uniqueTestId}";

            LogAssert.Expect(UnityEngine.LogType.Log, japaneseMessage);
            Debug.Log(japaneseMessage);

            // Act
            List<LogEntryDto> logs = retriever.GetAllLogs();

            // Assert - Japanese message should be properly separated
            LogEntryDto testLog = logs.FirstOrDefault(log => log.Message.Contains(uniqueTestId));
            Assert.IsNotNull(testLog, "Test log should be found");

            // Message should contain the full Japanese text without being cut off
            Assert.IsTrue(testLog.Message.Contains("日本語テスト"),
                "Message should contain full Japanese text without corruption");

            // Message should exactly match what was logged (no truncation due to UTF-8 byte position bug)
            Assert.AreEqual(japaneseMessage, testLog.Message.Trim(),
                $"Message should match exactly. Expected: '{japaneseMessage}', Actual: '{testLog.Message.Trim()}'");

            // Stack trace should not contain our message content
            if (!string.IsNullOrEmpty(testLog.StackTrace))
            {
                Assert.IsFalse(testLog.StackTrace.Contains("日本語テスト"),
                    "Stack trace should not contain our Japanese message content");
            }
        }

        [Test]
        public void LogEntry_MultiByte_MixedContent_SeparatedCorrectly()
        {
            // Unicode characters like emojis and CJK characters use multiple UTF-8 bytes.
            // This test verifies correct handling of mixed ASCII and multi-byte content.

            // Arrange - Generate log with mixed ASCII and multi-byte content
            string uniqueTestId = System.Guid.NewGuid().ToString("N")[..8];
            string mixedMessage = $"Hello こんにちは World 世界 Test_{uniqueTestId}";

            LogAssert.Expect(UnityEngine.LogType.Log, mixedMessage);
            Debug.Log(mixedMessage);

            // Act
            List<LogEntryDto> logs = retriever.GetAllLogs();

            // Assert - Mixed content should be properly separated
            LogEntryDto testLog = logs.FirstOrDefault(log => log.Message.Contains(uniqueTestId));
            Assert.IsNotNull(testLog, "Test log should be found");

            // All content should be present in the message
            Assert.IsTrue(testLog.Message.Contains("Hello"),
                "Message should contain ASCII 'Hello'");
            Assert.IsTrue(testLog.Message.Contains("こんにちは"),
                "Message should contain Japanese greeting");
            Assert.IsTrue(testLog.Message.Contains("World"),
                "Message should contain ASCII 'World'");
            Assert.IsTrue(testLog.Message.Contains("世界"),
                "Message should contain Japanese word '世界'");

            // Full message should match exactly
            Assert.AreEqual(mixedMessage, testLog.Message.Trim(),
                $"Mixed message should match exactly. Expected: '{mixedMessage}', Actual: '{testLog.Message.Trim()}'");
        }

        private (LogEntryDto[] logs, ConsoleLogPosition next, bool isPositionLost) ReadLogsAfter(
            ConsoleLogPosition position,
            Func<int> countReportedLogs)
        {
            (LogDisplayDto logs, ConsoleLogPosition next, bool isPositionLost) =
                retriever.GetLogsAfter(position, _ => true, int.MaxValue, countReportedLogs);
            return (logs.LogEntries, next, isPositionLost);
        }

        /// <summary>
        /// Unit tests for temporarily clearing Unity Console text filtering.
        /// </summary>
        public class ConsoleFilteringTextScopeTests
        {
            private string filteringText;
            private List<string> assignedFilteringTexts;

            [SetUp]
            public void SetUp()
            {
                filteringText = "active-filter";
                assignedFilteringTexts = new List<string>();
            }

            [Test]
            public void Dispose_RestoresOriginalFilteringText()
            {
                // This test verifies that the scope restores Console state after retrieval.
                using (new ConsoleFilteringTextScope(GetFilteringText, SetFilteringText))
                {
                    Assert.AreEqual(string.Empty, filteringText);
                }

                Assert.AreEqual("active-filter", filteringText);
                CollectionAssert.AreEqual(new[] { string.Empty, "active-filter" }, assignedFilteringTexts);
            }

            [Test]
            public void Constructor_WhenFilteringTextIsEmpty_DoesNotAssignEmptyText()
            {
                // This test verifies that an inactive text filter does not trigger redundant Console writes.
                filteringText = string.Empty;

                using (new ConsoleFilteringTextScope(GetFilteringText, SetFilteringText))
                {
                    Assert.AreEqual(string.Empty, filteringText);
                }

                CollectionAssert.IsEmpty(assignedFilteringTexts);
            }

            [Test]
            public void Dispose_WhenFilteringTextChangedInsideScope_RestoresOriginalFilteringText()
            {
                // This test verifies that cleanup restores the original filter even after internal changes.
                using (new ConsoleFilteringTextScope(GetFilteringText, SetFilteringText))
                {
                    filteringText = "changed-during-retrieval";
                }

                Assert.AreEqual("active-filter", filteringText);
            }

            private string GetFilteringText()
            {
                return filteringText;
            }

            private void SetFilteringText(string value)
            {
                filteringText = value;
                assignedFilteringTexts.Add(value);
            }
        }
    }
}
