using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Unit tests for GetLogsUseCase
    /// Related classes: GetLogsUseCase, LogRetrievalService, LogFilteringService
    /// Test philosophy: Following Kent Beck's TDD and t-wada's testing principles
    /// </summary>
    [TestFixture]
    public class GetLogsUseCaseTests
    {
        private GetLogsUseCase _useCase;
        private CancellationTokenSource _cancellationTokenSource;
        private StackTraceLogType _originalLogStackTraceType;

        [SetUp]
        public void SetUp()
        {
            // Clear console to ensure test isolation FIRST
            Debug.ClearDeveloperConsole();
            
            // Clean setup for each test
            _useCase = new GetLogsUseCase(new LogRetrievalService(), new LogFilteringService());
            _cancellationTokenSource = new CancellationTokenSource();
            // uloop run-tests turns the stack traces of plain logs off by default, and some of these tests search them.
            _originalLogStackTraceType = UnityEngine.Application.GetStackTraceLogType(LogType.Log);
            UnityEngine.Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.ScriptOnly);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Application.SetStackTraceLogType(LogType.Log, _originalLogStackTraceType);
            _cancellationTokenSource?.Dispose();
        }

        #region Normal Cases

        /// <summary>
        /// Verifies successful execution with default parameters
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithDefaultParameters_ReturnsValidResponse()
        {
            // Arrange
            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.All,
                MaxCount = 100,
            };

            // Act
            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result, "Response should not be null");
            Assert.IsNotNull(result.Logs, "Logs array should not be null");
            Assert.GreaterOrEqual(result.TotalCount, 0, "TotalCount should be non-negative");
            Assert.GreaterOrEqual(result.DisplayedCount, 0, "DisplayedCount should be non-negative");
            Assert.LessOrEqual(result.DisplayedCount, result.TotalCount, "DisplayedCount should not exceed TotalCount");
            Assert.AreEqual(UnityCliLoopLogType.All, result.LogType, "LogType should match request");
            Assert.AreEqual(100, result.MaxCount, "MaxCount should match request");
        }

        /// <summary>
        /// Verifies correct filtering of Log type
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithLogType_FiltersOnlyLogs()
        {
            // Arrange
            LogAssert.Expect(LogType.Log, "Test Log 1");
            LogAssert.Expect(LogType.Log, "Test Log 2");
            LogAssert.Expect(LogType.Error, "Test Error - should not appear");
            LogAssert.Expect(LogType.Warning, "Test Warning - should not appear");
            
            Debug.Log("Test Log 1");
            Debug.Log("Test Log 2");
            Debug.LogError("Test Error - should not appear");
            Debug.LogWarning("Test Warning - should not appear");

            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.Log,
                MaxCount = 100,
            };

            // Act
            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.Logs);
            
            // All returned logs should be Log type
            foreach (LogEntry log in result.Logs)
            {
                Assert.AreEqual(UnityCliLoopLogType.Log, log.Type,
                    $"Expected all logs to be Log type, but found {log.Type}: {log.Message}");
            }
            
            // Should find at least our test logs
            Assert.GreaterOrEqual(result.DisplayedCount, 2,
                "Should find at least the 2 test info logs we created");
        }

        /// <summary>
        /// Verifies that lowercase error log type is handled as Error.
        /// </summary>
        [Test]
        public async Task Tool_WithLowercaseErrorLogType_FiltersOnlyErrors()
        {
            // Arrange
            string uniqueTestId = Guid.NewGuid().ToString("N")[..8];
            string errorMessage = $"LowercaseError_{uniqueTestId}";
            string warningMessage = $"LowercaseWarning_{uniqueTestId}";
            string logMessage = $"LowercaseLog_{uniqueTestId}";

            LogAssert.Expect(LogType.Error, errorMessage);
            LogAssert.Expect(LogType.Warning, warningMessage);
            LogAssert.Expect(LogType.Log, logMessage);

            Debug.LogError(errorMessage);
            Debug.LogWarning(warningMessage);
            Debug.Log(logMessage);

            JObject parameters = new() { ["LogType"] = "error" };

            // Act
            GetLogsResponse result =
                (GetLogsResponse)await new GetLogsTool().ExecuteAsync(parameters, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual(UnityCliLoopLogType.Error, result.LogType);
            Assert.IsNotNull(result.Logs);
            Assert.Greater(result.Logs.Length, 0, "Expected at least one log for lowercase error filter");
            Assert.IsTrue(result.Logs.All(log => log.Type == UnityCliLoopLogType.Error),
                "All returned logs should be Error type when logType is 'error'");
            Assert.IsTrue(result.Logs.Any(log => log.Message.Contains(errorMessage)),
                "Expected the generated error log to be returned");
        }

        /// <summary>
        /// Verifies that Error filter includes Error and Exception logs.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithErrorLogType_IncludesErrorAndException()
        {
            // Arrange
            string uniqueTestId = Guid.NewGuid().ToString("N")[..8];
            string errorMessage = $"ErrorFamilyError_{uniqueTestId}";
            string exceptionMessage = $"ErrorFamilyException_{uniqueTestId}";
            string warningMessage = $"ErrorFamilyWarning_{uniqueTestId}";

            LogAssert.Expect(LogType.Error, errorMessage);
            LogAssert.Expect(LogType.Exception, new Regex($".*{Regex.Escape(exceptionMessage)}.*"));
            LogAssert.Expect(LogType.Warning, warningMessage);

            Debug.LogError(errorMessage);
            Debug.LogException(new InvalidOperationException(exceptionMessage));
            Debug.LogWarning(warningMessage);

            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.Error,
                MaxCount = 100,
            };

            // Act
            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.Logs);
            Assert.Greater(result.Logs.Length, 0, "Expected at least one log for Error filter");
            Assert.IsTrue(result.Logs.All(log => log.Type == UnityCliLoopLogType.Error),
                "All returned logs should be normalized to Error type");
            Assert.IsTrue(result.Logs.Any(log => log.Message.Contains(errorMessage)),
                "Expected Error log to be included");
            Assert.IsTrue(result.Logs.Any(log => log.Message.Contains(exceptionMessage)),
                "Expected Exception log to be included in Error filter");
            Assert.IsFalse(result.Logs.Any(log => log.Message.Contains(warningMessage)),
                "Warning log should not be included in Error filter");
        }

        /// <summary>
        /// Verifies that plain logs containing assert text are not treated as errors.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithErrorLogType_DoesNotIncludePlainAssertTextLogs()
        {
            // Arrange
            string uniqueTestId = Guid.NewGuid().ToString("N")[..8];
            string normalAssertLikeMessage = $"Please assert your identity {uniqueTestId}";
            string warningAssertLikeMessage = $"All assertions passed {uniqueTestId}";
            string errorMessage = $"ErrorFamilyError_{uniqueTestId}";

            LogAssert.Expect(LogType.Log, normalAssertLikeMessage);
            LogAssert.Expect(LogType.Warning, warningAssertLikeMessage);
            LogAssert.Expect(LogType.Error, errorMessage);

            Debug.Log(normalAssertLikeMessage);
            Debug.LogWarning(warningAssertLikeMessage);
            Debug.LogError(errorMessage);

            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.Error,
                MaxCount = 100,
            };

            // Act
            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.Logs);
            Assert.IsTrue(result.Logs.All(log => log.Type == UnityCliLoopLogType.Error),
                "All returned logs should be normalized to Error type");
            Assert.IsTrue(result.Logs.Any(log => log.Message.Contains(errorMessage)),
                "Expected Error log to be included");
            Assert.IsFalse(result.Logs.Any(log => log.Message.Contains(normalAssertLikeMessage)),
                "Plain Log entries containing assert text should not be included");
            Assert.IsFalse(result.Logs.Any(log => log.Message.Contains(warningAssertLikeMessage)),
                "Warning entries containing assert text should not be included");
        }

        /// <summary>
        /// Verifies that Error filter includes compiler error messages from csc.rsp
        /// that Unity classifies as LogType.Log (issue #761)
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithErrorLogType_IncludesCompilerErrorMessages()
        {
            // Arrange
            string uniqueTestId = Guid.NewGuid().ToString("N")[..8];
            string compilerErrorMessage = $"Assets/Scripts/Test.cs(10,15): error CS8618: Non-nullable field 'name' {uniqueTestId}";
            string normalLogMessage = $"NormalLog_{uniqueTestId}";

            LogAssert.Expect(LogType.Log, compilerErrorMessage);
            LogAssert.Expect(LogType.Log, normalLogMessage);

            // csc.rsp compiler errors are logged as LogType.Log by Unity
            Debug.Log(compilerErrorMessage);
            Debug.Log(normalLogMessage);

            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.Error,
                MaxCount = 100,
            };

            // Act
            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.Logs);
            Assert.IsTrue(result.Logs.Any(log => log.Message.Contains(uniqueTestId) && log.Message.Contains("error CS8618")),
                "Compiler error message should be included in Error filter");
            Assert.IsTrue(result.Logs.Where(log => log.Message.Contains(uniqueTestId)).All(log => log.Type == UnityCliLoopLogType.Error),
                "Compiler error messages should be normalized to Error type");
            Assert.IsFalse(result.Logs.Any(log => log.Message.Contains(normalLogMessage)),
                "Normal Log entries should not be included in Error filter");
        }

        /// <summary>
        /// Verifies that Warning filter includes compiler warning messages from csc.rsp
        /// that Unity classifies as LogType.Log (issue #761)
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithWarningLogType_IncludesCompilerWarningMessages()
        {
            // Arrange
            string uniqueTestId = Guid.NewGuid().ToString("N")[..8];
            string compilerWarningMessage = $"Assets/Scripts/Test.cs(10,15): warning CS8618: Non-nullable field 'name' {uniqueTestId}";
            string normalLogMessage = $"NormalLog_{uniqueTestId}";

            LogAssert.Expect(LogType.Log, compilerWarningMessage);
            LogAssert.Expect(LogType.Log, normalLogMessage);

            // csc.rsp compiler warnings are logged as LogType.Log by Unity
            Debug.Log(compilerWarningMessage);
            Debug.Log(normalLogMessage);

            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.Warning,
                MaxCount = 100,
            };

            // Act
            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.Logs);
            Assert.IsTrue(result.Logs.Any(log => log.Message.Contains(uniqueTestId) && log.Message.Contains("warning CS8618")),
                "Compiler warning message should be included in Warning filter");
            Assert.IsTrue(result.Logs.Where(log => log.Message.Contains(uniqueTestId)).All(log => log.Type == UnityCliLoopLogType.Warning),
                "Compiler warning messages should be normalized to Warning type");
            Assert.IsFalse(result.Logs.Any(log => log.Message.Contains(normalLogMessage)),
                "Normal Log entries should not be included in Warning filter");
        }

        /// <summary>
        /// Verifies correct search operation with SearchText
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithSearchText_FiltersCorrectly()
        {
            // Arrange
            Debug.Log("This is a unique search term XYZ123");
            Debug.Log("This is another message without the term");
            Debug.Log("XYZ123 appears here too");

            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.All,
                SearchText = "XYZ123",
                UseRegex = false,
                MaxCount = 100,
            };

            // Act
            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.Logs);
            
            // All returned logs should contain the search text
            foreach (LogEntry log in result.Logs)
            {
                Assert.IsTrue(log.Message.Contains("XYZ123"),
                    $"Log message should contain search text 'XYZ123': {log.Message}");
            }
            
            // Should find at least our test logs with the search term
            Assert.GreaterOrEqual(result.DisplayedCount, 2,
                "Should find at least 2 logs containing 'XYZ123'");
        }

        /// <summary>
        /// Verifies correct regex search operation
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithRegexSearch_FiltersCorrectly()
        {
            // Arrange
            Debug.Log("Test123");
            Debug.Log("Test456");
            Debug.Log("NoMatch");

            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.All,
                SearchText = @"Test\d+",
                UseRegex = true,
                MaxCount = 100,
            };

            // Act
            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.Logs);
            
            // All returned logs should match the regex pattern
            foreach (LogEntry log in result.Logs)
            {
                bool matchesPattern = Regex.IsMatch(log.Message, @"Test\d+");
                Assert.IsTrue(matchesPattern,
                    $"Log message should match regex pattern 'Test\\d+': {log.Message}");
            }
            
            // Should find at least our test logs matching the pattern
            Assert.GreaterOrEqual(result.DisplayedCount, 2,
                "Should find at least 2 logs matching the regex pattern");
        }

        /// <summary>
        /// Verifies correct behavior of enabling/disabling StackTrace display
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithIncludeStackTrace_ControlsStackTraceDisplay()
        {
            // Arrange - Create an error with stack trace
            LogAssert.Expect(LogType.Error, "Test Error with Stack Trace");
            Debug.LogError("Test Error with Stack Trace");

            // Test with StackTrace included
            GetLogsSchema schemaWithStack = new()
            {
                LogType = ConsoleLogTypeFilter.Error,
                IncludeStackTrace = true,
                MaxCount = 10,
            };

            // Act
            GetLogsResponse resultWithStack = await _useCase.ExecuteAsync(schemaWithStack, _cancellationTokenSource.Token);

            // Assert - With stack trace
            Assert.IsNotNull(resultWithStack);
            Assert.IsNotNull(resultWithStack.Logs);
            Assert.IsTrue(resultWithStack.IncludeStackTrace, "IncludeStackTrace should be true");
            
            if (resultWithStack.Logs.Length > 0)
            {
                // At least one error log should have stack trace when available
                // Note: Stack trace might not always be available in test environment
                // We don't assert this because stack trace availability depends on Unity's compilation mode
            }

            // Test without StackTrace
            GetLogsSchema schemaWithoutStack = new()
            {
                LogType = ConsoleLogTypeFilter.Error,
                IncludeStackTrace = false,
                MaxCount = 10,
            };

            // Act
            GetLogsResponse resultWithoutStack = await _useCase.ExecuteAsync(schemaWithoutStack, _cancellationTokenSource.Token);

            // Assert - Without stack trace
            Assert.IsNotNull(resultWithoutStack);
            Assert.IsNotNull(resultWithoutStack.Logs);
            Assert.IsFalse(resultWithoutStack.IncludeStackTrace, "IncludeStackTrace should be false");
            
            // All logs should have null or empty stack trace when IncludeStackTrace is false
            foreach (LogEntry log in resultWithoutStack.Logs)
            {
                Assert.IsTrue(string.IsNullOrEmpty(log.StackTrace),
                    "Stack trace should be empty when IncludeStackTrace is false");
            }
        }

        /// <summary>
        /// Verifies DisplayedCount counts the logs behind joined entries, so it can be compared with TotalCount
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithRepeatedLogs_CountsEachOfThem()
        {
            UnityCliLoopConsoleLogEntry repeated = new(UnityCliLoopLogType.Log, "repeated", "stack");
            GetLogsUseCase useCase = new(
                new FixedConsoleLogService(repeated, repeated, repeated), new LogFilteringService());

            GetLogsResponse result = await useCase.ExecuteAsync(new GetLogsSchema(), _cancellationTokenSource.Token);

            Assert.That(result.Logs.Length, Is.EqualTo(1));
            Assert.That(result.DisplayedCount, Is.EqualTo(3));
        }

        /// <summary>
        /// Verifies a limit leaves the newest logs that were asked for, and that TotalCount still counts all of them
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithMoreLogsThanMaxCount_ShowsTheNewestAndCountsAll()
        {
            ConsoleUtility.ClearConsole();
            Debug.LogWarning("oldest");
            Debug.LogWarning("middle");
            Debug.Log("of another type");
            Debug.LogWarning("newest");
            Debug.Log("of another type");

            GetLogsResponse result = await _useCase.ExecuteAsync(
                new GetLogsSchema { LogType = ConsoleLogTypeFilter.Warning, MaxCount = 2 }, _cancellationTokenSource.Token);

            Assert.That(result.Logs.Select(log => log.Message), Is.EqualTo(new[] { "newest", "middle" }));
            Assert.That(result.DisplayedCount, Is.EqualTo(2));
            Assert.That(result.TotalCount, Is.EqualTo(3));
        }

        /// <summary>
        /// Verifies a plain log written inside an assertion method is found as an error by its stack trace, and that a message
        /// that only names such a method is not
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithErrorLogType_FindsLogsOfAnAssertionMethodByTheirStackTrace()
        {
            string message = $"Assertion_{Guid.NewGuid().ToString("N")[..8]}";
            OtherDebug.Assert(message);
            Debug.Log($"{message} was not written by Debug:Assert");

            GetLogsResponse result = await _useCase.ExecuteAsync(
                new GetLogsSchema { LogType = ConsoleLogTypeFilter.Error, SearchText = message }, _cancellationTokenSource.Token);

            Assert.That(result.Logs.Select(log => $"{log.Type}: {log.Message}"), Is.EqualTo(new[] { $"Error: {message}" }));
        }

        /// <summary>
        /// Verifies the stack traces are searched only when asked for, and as texts of their own: ^ and $ are the start and the
        /// end of a stack trace, not of the entry it shares with the message
        /// </summary>
        [TestCase("debug:log (object)", false, false, 0)]
        [TestCase("debug:log (object)", false, true, 1)]
        [TestCase("^UnityEngine\\.Debug:Log", true, false, 0)]
        [TestCase("^UnityEngine\\.Debug:Log", true, true, 1)]
        [TestCase("^message\\n", true, true, 0)]
        [TestCase("\\)$", true, true, 1)]
        public async Task ExecuteAsync_WithSearchInStackTrace_SearchesItAsATextOfItsOwn(
            string searchText,
            bool useRegex,
            bool searchInStackTrace,
            int expectedCount)
        {
            ConsoleUtility.ClearConsole();
            Debug.Log("message");

            GetLogsResponse result = await _useCase.ExecuteAsync(
                new GetLogsSchema { SearchText = searchText, UseRegex = useRegex, SearchInStackTrace = searchInStackTrace },
                _cancellationTokenSource.Token);

            Assert.That(result.TotalCount, Is.EqualTo(expectedCount));
        }

        /// <summary>
        /// Verifies a pattern that matches empty text does not find a log by the stack trace it does not have
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithSearchInStackTrace_DoesNotMatchAMissingOne()
        {
            ConsoleUtility.ClearConsole();
            UnityEngine.Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            Debug.Log("message");

            GetLogsResponse result = await _useCase.ExecuteAsync(
                new GetLogsSchema { SearchText = "^$", UseRegex = true, SearchInStackTrace = true },
                _cancellationTokenSource.Token);

            Assert.That(result.TotalCount, Is.Zero);
        }

        #endregion

        #region Reading On From A Position

        /// <summary>
        /// Verifies the position of an answer leads to later logs only, and that older ones are not counted
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithThePositionOfAnEarlierAnswer_ReturnsOnlyLaterLogs()
        {
            Debug.Log("before");
            GetLogsResponse earlier = await _useCase.ExecuteAsync(new GetLogsSchema(), _cancellationTokenSource.Token);

            Debug.Log("after 1");
            Debug.Log("after 2");
            GetLogsResponse later = await _useCase.ExecuteAsync(
                new GetLogsSchema { After = earlier.Next }, _cancellationTokenSource.Token);

            Assert.That(later.Logs.Select(log => log.Message), Is.EqualTo(new[] { "after 2", "after 1" }));
            Assert.That(later.TotalCount, Is.EqualTo(2));
            Assert.That(later.Message, Is.Null);
        }

        /// <summary>
        /// Verifies the position lies behind the newest log also when the answer left that log out
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithThePositionOfAFilteredAnswer_DoesNotReturnTheLogsItLeftOut()
        {
            Debug.LogWarning("found");
            Debug.Log("left out");
            GetLogsResponse earlier = await _useCase.ExecuteAsync(
                new GetLogsSchema { LogType = ConsoleLogTypeFilter.Warning, MaxCount = 1 }, _cancellationTokenSource.Token);

            GetLogsResponse later = await _useCase.ExecuteAsync(
                new GetLogsSchema { After = earlier.Next }, _cancellationTokenSource.Token);

            Assert.That(later.Logs, Is.Empty);
            Assert.That(later.Message, Is.Null);
        }

        /// <summary>
        /// Verifies the other options choose among the later logs
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithAPositionAndFilters_ReturnsTheLaterLogsThatFit()
        {
            Debug.LogWarning("wanted before");
            GetLogsResponse earlier = await _useCase.ExecuteAsync(new GetLogsSchema(), _cancellationTokenSource.Token);

            Debug.LogWarning("wanted after");
            Debug.LogWarning("other text");
            Debug.Log("wanted, but of another type");
            GetLogsResponse later = await _useCase.ExecuteAsync(
                new GetLogsSchema { After = earlier.Next, LogType = ConsoleLogTypeFilter.Warning, SearchText = "wanted" },
                _cancellationTokenSource.Token);

            Assert.That(later.Logs.Select(log => log.Message), Is.EqualTo(new[] { "wanted after" }));
        }

        /// <summary>
        /// Verifies a log that comes again right after a clear is returned, and that the answer says the Console was cleared
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithAPositionFromBeforeAClear_ReturnsAllLogsAndSaysSo()
        {
            GetLogsResponse answer = null;
            // One line for both logs, because its number would tell them apart.
            for (int i = 0; i < 2; i++)
            {
                ConsoleUtility.ClearConsole();
                Debug.Log("the same log");
                answer = await _useCase.ExecuteAsync(
                    new GetLogsSchema { After = answer?.Next }, _cancellationTokenSource.Token);
            }

            Assert.That(answer.Logs.Select(log => log.Message), Is.EqualTo(new[] { "the same log" }));
            Assert.That(answer.Message, Does.Contain("no longer holds the logs up to that position"));
        }

        /// <summary>
        /// Verifies text that is no position is refused with the place it has to come from
        /// </summary>
        [TestCase("")]
        [TestCase("5")]
        public void ExecuteAsync_WithTextThatIsNoPosition_RefusesIt(string after)
        {
            UnityCliLoopToolParameterValidationException exception =
                Assert.ThrowsAsync<UnityCliLoopToolParameterValidationException>(
                    () => _useCase.ExecuteAsync(new GetLogsSchema { After = after }, _cancellationTokenSource.Token));

            Assert.That(exception.Message, Does.Contain("--after must be the Next value of an earlier get-logs answer"));
            Assert.That(exception.Message, Does.Contain($"but was '{after}'"));
        }

        #endregion

        #region Boundary Value Tests

        /// <summary>
        /// Verifies behavior with MaxCount = 1
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithMaxCountOne_ReturnsOneLog()
        {
            // Arrange
            Debug.Log("Test Log 1");
            Debug.Log("Test Log 2");
            Debug.Log("Test Log 3");

            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.All,
                MaxCount = 1,
            };

            // Act
            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.Logs);
            Assert.LessOrEqual(result.DisplayedCount, 1, "DisplayedCount should not exceed MaxCount of 1");
            Assert.LessOrEqual(result.Logs.Length, 1, "Should return at most 1 log");
        }

        /// <summary>
        /// Verifies behavior with very large MaxCount
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithLargeMaxCount_HandlesCorrectly()
        {
            // Arrange
            // Create multiple logs
            for (int i = 0; i < 10; i++)
            {
                Debug.Log($"Test Log {i}");
            }

            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.All,
                MaxCount = int.MaxValue,
            };

            // Act
            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.Logs);
            Assert.AreEqual(result.TotalCount, result.DisplayedCount, 
                "With very large MaxCount, all available logs should be returned");
            Assert.GreaterOrEqual(result.DisplayedCount, 10,
                "Should return at least the 10 test logs we created");
        }

        /// <summary>
        /// Verifies a limit that leaves no log to show is refused, and that the message names the option and the value
        /// </summary>
        [TestCase(0)]
        [TestCase(-5)]
        public void ExecuteAsync_WithMaxCountBelowOne_RefusesTheValue(int maxCount)
        {
            GetLogsSchema schema = new() { MaxCount = maxCount };

            UnityCliLoopToolParameterValidationException exception =
                Assert.ThrowsAsync<UnityCliLoopToolParameterValidationException>(
                    () => _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token));

            Assert.That(exception.Message, Does.Contain("--max-count"));
            Assert.That(exception.Message, Does.EndWith($"but was {maxCount}."));
        }

        #endregion

        #region Error Cases

        /// <summary>
        /// Verifies behavior when executing with null parameters
        /// </summary>
        [Test]
        public void ExecuteAsync_WithNullParameters_ThrowsException()
        {
            // Act & Assert
            Assert.ThrowsAsync<ArgumentNullException>(async () =>
            {
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type
                await _useCase.ExecuteAsync(null, _cancellationTokenSource.Token);
#pragma warning restore CS8625
            });
        }

        /// <summary>
        /// Verifies an unknown log type is refused with the valid values instead of answering with no entries
        /// </summary>
        [TestCase("Exception")]
        [TestCase("Errors")]
        [TestCase("Bogus")]
        public void Tool_WithUnknownLogType_RefusesTheValueAndListsTheValidOnes(string logType)
        {
            GetLogsTool tool = new();
            JObject parameters = new() { ["LogType"] = logType };

            UnityCliLoopToolParameterValidationException exception =
                Assert.ThrowsAsync<UnityCliLoopToolParameterValidationException>(
                    () => tool.ExecuteAsync(parameters, _cancellationTokenSource.Token));

            Assert.That(exception.Message, Does.Contain(logType));
            Assert.That(exception.Message, Does.Contain("Error, Warning, Log, All"));
        }

        /// <summary>
        /// Verifies the tool publishes the valid log types, which is what lets the CLI refuse any other value
        /// </summary>
        [Test]
        public void Tool_ParameterSchema_ListsTheValidLogTypes()
        {
            ParameterInfo logType = new GetLogsTool().ParameterSchema.Properties["LogType"];

            Assert.That(logType.Enum, Is.EqualTo(new[] { "Error", "Warning", "Log", "All" }));
            Assert.That(logType.DefaultValue.ToString(), Is.EqualTo("All"));
        }

        /// <summary>
        /// Verifies the console reader refuses an unknown log type instead of reading it as plain logs
        /// </summary>
        [Test]
        public void GetLogs_WithUnknownLogType_ThrowsArgumentException()
        {
            LogRetrievalService service = new();

            Assert.Throws<ArgumentException>(() => service.GetLogs("Exception"));
        }

        /// <summary>
        /// Verifies interruption with cancellation token
        /// </summary>
        [Test]
        public void ExecuteAsync_WithCancellation_ThrowsTaskCanceledException()
        {
            // Arrange
            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.All,
                MaxCount = 100,
            };
            
            // Cancel immediately
            _cancellationTokenSource.Cancel();

            // Act & Assert
            // TaskCanceledException is thrown by async operations when cancelled
            Assert.ThrowsAsync<TaskCanceledException>(async () =>
            {
                await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);
            });
        }

        /// <summary>
        /// Verifies a pattern that cannot be parsed is refused with the reason of the parser
        /// </summary>
        [Test]
        public void ExecuteAsync_WithInvalidRegexPattern_RefusesItWithTheReason()
        {
            GetLogsSchema schema = new() { SearchText = "[", UseRegex = true };

            UnityCliLoopToolParameterValidationException exception =
                Assert.ThrowsAsync<UnityCliLoopToolParameterValidationException>(
                    () => _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token));

            Assert.That(exception.Message, Does.Contain("--search-text"));
            Assert.That(exception.Message, Does.Contain("Unterminated [] set"));
        }

        /// <summary>
        /// Verifies an option that only says how to search is refused when there is no text to search for: ignored, all
        /// logs would look like the ones that match
        /// </summary>
        [TestCase("", true, false, "--use-regex")]
        [TestCase(null, true, false, "--use-regex")]
        [TestCase("", false, true, "--search-in-stack-trace")]
        [TestCase("", true, true, "--use-regex and --search-in-stack-trace")]
        public void ExecuteAsync_WithSearchOptionsButNoText_RefusesThem(
            string searchText,
            bool useRegex,
            bool searchInStackTrace,
            string options)
        {
            GetLogsSchema schema = new()
            {
                SearchText = searchText, UseRegex = useRegex, SearchInStackTrace = searchInStackTrace
            };

            UnityCliLoopToolParameterValidationException exception =
                Assert.ThrowsAsync<UnityCliLoopToolParameterValidationException>(
                    () => _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token));

            Assert.That(exception.Message, Does.StartWith($"{options} "));
            Assert.That(exception.Message, Does.Contain("--search-text"));
        }

        /// <summary>
        /// Verifies text that is no valid pattern is still searched for when no regular expression was asked for
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithBracketAsPlainText_SearchesForIt()
        {
            GetLogsSchema schema = new() { SearchText = "[", UseRegex = false };

            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            Assert.That(result.SearchText, Is.EqualTo("["));
        }

        #endregion

        #region Integration Tests

        /// <summary>
        /// Verifies complex search combining multiple conditions
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithComplexSearch_FiltersCorrectly()
        {
            // Arrange
            LogAssert.Expect(LogType.Error, "Error: Connection failed");
            LogAssert.Expect(LogType.Error, "Error: Timeout occurred");
            LogAssert.Expect(LogType.Warning, "Warning: Low memory");
            LogAssert.Expect(LogType.Log, "Info: Operation completed");
            
            Debug.LogError("Error: Connection failed");
            Debug.LogError("Error: Timeout occurred");
            Debug.LogWarning("Warning: Low memory");
            Debug.Log("Info: Operation completed");

            GetLogsSchema schema = new()
            {
                LogType = ConsoleLogTypeFilter.Error,
                SearchText = "failed",
                UseRegex = false,
                SearchInStackTrace = false,
                MaxCount = 5,
                IncludeStackTrace = false,
            };

            // Act
            GetLogsResponse result = await _useCase.ExecuteAsync(schema, _cancellationTokenSource.Token);

            // Assert
            Assert.IsNotNull(result);
            Assert.IsNotNull(result.Logs);
            
            // Should only find Error logs containing "failed"
            foreach (LogEntry log in result.Logs)
            {
                Assert.AreEqual(UnityCliLoopLogType.Error, log.Type, "Should only return Error type");
                Assert.IsTrue(log.Message.Contains("failed"), "Should contain search text 'failed'");
                Assert.IsTrue(string.IsNullOrEmpty(log.StackTrace), "Stack trace should be empty");
            }
            
            Assert.GreaterOrEqual(result.DisplayedCount, 1, "Should find at least one matching error");
            Assert.LessOrEqual(result.DisplayedCount, 5, "Should respect MaxCount limit");
        }

        #endregion

        #region Service Layer Error Tests

        /// <summary>
        /// Verifies constructor behavior when LogRetrievalService is null
        /// </summary>
        [Test]
        public void Constructor_WithNullRetrievalService_ThrowsArgumentNullException()
        {
            // Act & Assert
            ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() =>
            {
                GetLogsUseCase _ = new(null, new LogFilteringService());
            });
            Assert.IsNotNull(ex, "Should throw ArgumentNullException for null LogRetrievalService");
        }

        /// <summary>
        /// Verifies constructor behavior when LogFilteringService is null
        /// </summary>
        [Test]
        public void Constructor_WithNullFilteringService_ThrowsArgumentNullException()
        {
            // Act & Assert
            ArgumentNullException filterEx = Assert.Throws<ArgumentNullException>(() =>
            {
                GetLogsUseCase _ = new(new LogRetrievalService(), null);
            });
            Assert.IsNotNull(filterEx, "Should throw ArgumentNullException for null LogFilteringService");
        }

        #endregion

        /// <summary>
        /// Ends with the name of Unity's own class, so that a log written by its assertion looks like one of Unity's.
        /// </summary>
        private static class OtherDebug
        {
            // Without this, the method can be missing in the stack trace.
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal static void Assert(string message)
            {
                Debug.Log(message);
            }
        }

        /// <summary>
        /// Console that always holds the given logs, so a test does not depend on what else was logged.
        /// </summary>
        private sealed class FixedConsoleLogService : IUnityCliLoopConsoleLogService
        {
            private readonly UnityCliLoopConsoleLogEntry[] _entries;

            public FixedConsoleLogService(params UnityCliLoopConsoleLogEntry[] entries)
            {
                _entries = entries;
            }

            public UnityCliLoopConsoleLogResult GetLogs(string logType)
            {
                return new UnityCliLoopConsoleLogResult(_entries, _entries.Length);
            }

            public UnityCliLoopConsoleLogReading GetLogsAfter(
                ConsoleLogPosition position,
                string logType,
                string searchText,
                bool useRegex,
                bool searchInStackTrace,
                int maxCount)
            {
                ConsoleLogPosition next = ConsoleLogPosition.AtEndOf(_entries.Length, 0, _ => string.Empty);
                return new UnityCliLoopConsoleLogReading(_entries, _entries.Length, next, isPositionLost: false);
            }
        }
    }
}
