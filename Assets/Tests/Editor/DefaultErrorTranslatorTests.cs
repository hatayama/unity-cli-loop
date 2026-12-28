using System;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Test fixture that verifies Default Error Translator behavior.
    /// </summary>
    [TestFixture]
    public class DefaultErrorTranslatorTests
    {
        private DefaultErrorTranslator _translator;
        private DefaultErrorFormatter _formatter;

        [SetUp]
        public void SetUp()
        {
            _translator = new DefaultErrorTranslator();
            _formatter = new DefaultErrorFormatter();
        }

        // ── ToolDisabledException ──────────────────────────────────────

        [Test]
        public void TranslateFromException_ToolDisabled_ShouldReturnToolNameInMessage()
        {
            ToolDisabledException exception = new("compile");

            TranslationOutput result = _translator.TranslateFromException(exception);

            StringAssert.Contains("compile", result.FriendlyMessage);
            StringAssert.Contains("disabled", result.FriendlyMessage);
        }

        [Test]
        public void TranslateFromException_ToolDisabled_ShouldIncludeMenuPath()
        {
            ToolDisabledException exception = new("compile");

            TranslationOutput result = _translator.TranslateFromException(exception);

            StringAssert.Contains(UnityCliLoopUIConstants.TOOL_SETTINGS_MENU_PATH, result.FriendlyMessage);
        }

        [Test]
        public void TranslateFromException_ToolDisabled_ShouldHaveExplanation()
        {
            ToolDisabledException exception = new("compile");

            TranslationOutput result = _translator.TranslateFromException(exception);

            Assert.IsNotEmpty(result.Explanation);
        }

        [Test]
        public void TranslateFromException_ToolDisabled_ShouldHaveSolution()
        {
            ToolDisabledException exception = new("get-logs");

            TranslationOutput result = _translator.TranslateFromException(exception);

            Assert.AreEqual(1, result.Solutions.Count);
            StringAssert.Contains("get-logs", result.Solutions[0]);
        }

        // ── Severity ───────────────────────────────────────────────────

        [Test]
        public void DetermineSeverity_ToolDisabled_ShouldBeMedium()
        {
            ToolDisabledException exception = new("compile");
            TranslationOutput translation = _translator.TranslateFromException(exception);

            UserFriendlyErrorDto dto = _formatter.Format(translation, exception.Message, exception);

            Assert.AreEqual(ErrorSeverity.Medium, dto.Severity);
        }

        [Test]
        public void DetermineSeverity_ParameterValidation_ShouldBeLow()
        {
            // Verifies parameter validation exceptions remain user-correctable low severity.
            UnityCliLoopToolParameterValidationException exception = new("invalid params");
            TranslationOutput translation = _translator.TranslateFromException(exception);

            UserFriendlyErrorDto dto = _formatter.Format(translation, exception.Message, exception);

            Assert.AreEqual(ErrorSeverity.Low, dto.Severity);
        }

        [Test]
        public void DetermineSeverity_CompilerBlockingMessage_ShouldBeHigh()
        {
            // Verifies compiler messages that block execution remain high severity.
            UserFriendlyErrorDto dto = _formatter.Format(
                new TranslationOutput(),
                "Top-level statements must precede namespace declarations");

            Assert.AreEqual(ErrorSeverity.High, dto.Severity);
        }

        [Test]
        public void DetermineSeverity_AmbiguousReferenceMessage_ShouldBeMedium()
        {
            // Verifies ambiguous reference compiler messages remain medium severity.
            UserFriendlyErrorDto dto = _formatter.Format(
                new TranslationOutput(),
                "error CS0104: ambiguous reference");

            Assert.AreEqual(ErrorSeverity.Medium, dto.Severity);
        }

        // ── Other exception types still work ───────────────────────────

        /// <summary>
        /// Verifies an exception of a tool's own is reported with what it says, and with its type when it says nothing.
        /// </summary>
        [TestCase("something went wrong", "something went wrong")]
        [TestCase("", "InvalidOperationException")]
        public void TranslateFromException_WithAnExceptionOfAnotherType_ReturnsWhatItSays(string message, string expected)
        {
            System.InvalidOperationException exception = new(message);

            TranslationOutput result = _translator.TranslateFromException(exception);

            Assert.AreEqual(expected, result.FriendlyMessage);
        }

        [Test]
        public void TranslateFromException_Null_ShouldReturnInternalError()
        {
            TranslationOutput result = _translator.TranslateFromException(null);

            Assert.AreEqual("Internal error", result.FriendlyMessage);
        }

        [Test]
        public void ProcessException_WhenExceptionIsNull_ShouldUseHighSeverity()
        {
            // Verifies null exception conversion uses the same domain severity policy as formatted exceptions.
            UserFriendlyErrorConverter converter = new();

            UserFriendlyErrorDto dto = converter.ProcessException(null);

            Assert.AreEqual(ErrorSeverity.High, dto.Severity);
        }

        /// <summary>
        /// Verifies a timeout exception is translated into a request-timeout message that keeps the original text as explanation.
        /// </summary>
        [Test]
        public void TranslateFromException_WhenTimeout_ReturnsRequestTimeoutWithSolution()
        {
            DefaultErrorTranslator translator = new DefaultErrorTranslator();
            TimeoutException exception = new TimeoutException("operation took too long");

            TranslationOutput result = translator.TranslateFromException(exception);

            Assert.That(result.FriendlyMessage, Is.EqualTo("Request timeout"));
            Assert.That(result.Explanation, Is.EqualTo("operation took too long"));
            Assert.That(
                result.Solutions,
                Is.EqualTo(new[] { "Increase timeout or optimize the operation to complete faster" }));
        }

        /// <summary>
        /// Verifies a timeout exception is formatted with medium severity as a recoverable execution state.
        /// </summary>
        [Test]
        public void Format_WhenTimeoutException_UsesMediumSeverity()
        {
            DefaultErrorFormatter formatter = new DefaultErrorFormatter();
            TimeoutException exception = new TimeoutException("operation took too long");

            UserFriendlyErrorDto dto = formatter.Format(new TranslationOutput(), exception.Message, exception);

            Assert.That(dto.Severity, Is.EqualTo(ErrorSeverity.Medium));
        }

        /// <summary>
        /// Verifies an unrecognized exception type is formatted with high severity.
        /// </summary>
        [Test]
        public void Format_WhenUnknownExceptionType_UsesHighSeverity()
        {
            DefaultErrorFormatter formatter = new DefaultErrorFormatter();
            InvalidOperationException exception = new InvalidOperationException("unexpected");

            UserFriendlyErrorDto dto = formatter.Format(new TranslationOutput(), exception.Message, exception);

            Assert.That(dto.Severity, Is.EqualTo(ErrorSeverity.High));
        }

        /// <summary>
        /// Verifies a plain message without an exception or compiler markers is formatted with low severity.
        /// </summary>
        [Test]
        public void Format_WhenPlainMessageWithoutException_UsesLowSeverity()
        {
            DefaultErrorFormatter formatter = new DefaultErrorFormatter();

            UserFriendlyErrorDto dto = formatter.Format(new TranslationOutput(), "Value must be positive");

            Assert.That(dto.Severity, Is.EqualTo(ErrorSeverity.Low));
        }
    }
}
