using System;
using System.Collections.Generic;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Infrastructure;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.DynamicCodeToolTests
{
    /// <summary>
    /// Verifies the hints attached to compile diagnostics for ambiguous identifiers and wrapper-only lines,
    /// when the wrapped code is returned, the diagnostics summary line, and that the user-snippet exception
    /// line is not inserted twice.
    /// </summary>
    public sealed class DynamicCodeExecutionResponseHintTests
    {
        private const string UserSnippet = "int x = 1;";

        private const string WrapperOriginHint =
            "This diagnostic line does not map to the user snippet; it likely refers to generated wrapper code.";

        private DynamicCodeExecutionResponseFactory _factory;

        [SetUp]
        public void SetUp()
        {
            _factory = new DynamicCodeExecutionResponseFactory();
        }

        /// <summary>
        /// Verifies an unknown identifier with several auto-using candidates lists each candidate namespace.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WithAnAmbiguousIdentifier_SuggestsEachCandidate()
        {
            ExecutionResult result = CreateFailure(new CompilationError
            {
                Line = 1,
                ErrorCode = "CS0103",
                Message = "The name 'Random' does not exist in the current context"
            });
            result.AmbiguousTypeCandidates = new Dictionary<string, List<string>>
            {
                { "Random", new List<string> { "UnityEngine", "System" } }
            };

            CompilationErrorDto diagnostic = _factory.ConvertExecutionResultToResponse(result).CompilationErrors[0];

            Assert.That(
                diagnostic.Hint,
                Is.EqualTo("Auto-using resolution found multiple candidates for 'Random': UnityEngine, System. Use a fully-qualified name or add the correct using directive."));
            Assert.That(diagnostic.Suggestions, Is.EqualTo(new List<string> { "Use UnityEngine.Random", "Use System.Random" }));
        }

        /// <summary>
        /// Verifies an ambiguous reference error tells the caller to qualify the name.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WithAnAmbiguousReference_SuggestsQualifyingIt()
        {
            ExecutionResult result = CreateFailure(new CompilationError
            {
                Line = 1,
                ErrorCode = "CS0104",
                Message = "'Object' is an ambiguous reference between 'UnityEngine.Object' and 'object'"
            });

            CompilationErrorDto diagnostic = _factory.ConvertExecutionResultToResponse(result).CompilationErrors[0];

            Assert.That(diagnostic.Hint, Is.EqualTo("Identifier is ambiguous; qualify explicitly (e.g., UnityEngine.Object)."));
            Assert.That(diagnostic.Suggestions, Is.EqualTo(new List<string> { "Qualify with full namespace (e.g., UnityEngine.Object)" }));
        }

        /// <summary>
        /// Verifies a diagnostic on a line outside the user snippet gets the wrapper-origin note after its hint.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WithALineOutsideTheUserSnippet_AppendsTheWrapperOriginHint()
        {
            ExecutionResult result = CreateFailure(new CompilationError
            {
                Line = 5,
                ErrorCode = "CS0104",
                Message = "'Object' is an ambiguous reference between 'UnityEngine.Object' and 'object'"
            });
            result.UpdatedCode = "class Wrapper\n{\n"
                + WrapperTemplate.UserCodeStartMarker + "\nint x = 1;\n"
                + WrapperTemplate.UserCodeEndMarker + "\n}";

            CompilationErrorDto diagnostic = _factory
                .ConvertExecutionResultToResponse(result, "int x = 1;")
                .CompilationErrors[0];

            Assert.That(
                diagnostic.Hint,
                Is.EqualTo("Identifier is ambiguous; qualify explicitly (e.g., UnityEngine.Object). " + WrapperOriginHint));
        }

        /// <summary>
        /// Verifies a diagnostic inside the user snippet gets no wrapper-origin note.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WithALineInsideTheUserSnippet_KeepsTheHintAlone()
        {
            ExecutionResult result = CreateFailure(new CompilationError
            {
                Line = 1,
                ErrorCode = "CS0104",
                Message = "'Object' is an ambiguous reference between 'UnityEngine.Object' and 'object'"
            });
            result.UpdatedCode = "class Wrapper\n{\n"
                + WrapperTemplate.UserCodeStartMarker + "\nint x = 1;\n"
                + WrapperTemplate.UserCodeEndMarker + "\n}";

            CompilationErrorDto diagnostic = _factory
                .ConvertExecutionResultToResponse(result, "int x = 1;")
                .CompilationErrors[0];

            Assert.That(diagnostic.Hint, Is.EqualTo("Identifier is ambiguous; qualify explicitly (e.g., UnityEngine.Object)."));
        }

        /// <summary>
        /// Verifies the user-snippet exception line is not inserted again when the logs already start with it.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WhenTheLogsAlreadyStartWithTheSnippetLine_DoesNotRepeatIt()
        {
            ExecutionResult result = new ExecutionResult
            {
                Success = false,
                ErrorMessage = "boom"
            };
            // The failure path replaces ErrorMessage with the friendly message, so the header is built from it.
            string friendlyMessage = new DynamicCodeFriendlyErrorConverter().Convert(result).FriendlyMessage;
            string header = $"Exception at user snippet line 3: {friendlyMessage}";
            result.Logs = new List<string> { header, "at Snippet in user-snippet.cs:line 3" };

            ExecuteDynamicCodeResponse response = _factory.ConvertExecutionResultToResponse(result);

            Assert.That(response.Logs[0], Is.EqualTo(header));
            Assert.That(response.Logs.FindAll(line => line == header), Has.Count.EqualTo(1));
        }

        /// <summary>
        /// Verifies a failure whose diagnostics all point inside the user snippet omits the wrapped code from the JSON.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WithOnlyDiagnosticsInsideTheSnippet_OmitsUpdatedCode()
        {
            ExecutionResult result = CreateWrappedFailure(CreateAmbiguousReferenceError(1, null));

            JObject serialized = Serialize(_factory.ConvertExecutionResultToResponse(result, UserSnippet));

            Assert.That(serialized.Property("UpdatedCode"), Is.Null);
        }

        /// <summary>
        /// Verifies one diagnostic outside the user snippet, next to one inside it, returns the wrapped code.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WithADiagnosticOutsideTheSnippet_ReturnsUpdatedCode()
        {
            ExecutionResult result = CreateWrappedFailure(
                CreateAmbiguousReferenceError(1, null),
                CreateAmbiguousReferenceError(5, null));

            ExecuteDynamicCodeResponse response = _factory.ConvertExecutionResultToResponse(result, UserSnippet);

            Assert.That(response.UpdatedCode, Is.EqualTo(result.UpdatedCode));
        }

        /// <summary>
        /// Verifies wrapped code without the user-snippet markers is returned, since no diagnostic can be placed in the snippet.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WithoutTheSnippetMarkers_ReturnsUpdatedCode()
        {
            ExecutionResult result = CreateFailure(CreateAmbiguousReferenceError(1, null));
            result.UpdatedCode = "return MissingType.Value;";

            ExecuteDynamicCodeResponse response = _factory.ConvertExecutionResultToResponse(result, UserSnippet);

            Assert.That(response.UpdatedCode, Is.EqualTo(result.UpdatedCode));
        }

        /// <summary>
        /// Verifies a failure without compilation errors, such as a runtime exception, omits the wrapped code from the JSON.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WithARuntimeFailure_OmitsUpdatedCode()
        {
            ExecutionResult result = new ExecutionResult
            {
                Success = false,
                ErrorMessage = "boom",
                Exception = new InvalidOperationException("boom"),
                UpdatedCode = WrapSnippet()
            };

            JObject serialized = Serialize(_factory.ConvertExecutionResultToResponse(result, UserSnippet));

            Assert.That(serialized.Property("UpdatedCode"), Is.Null);
        }

        /// <summary>
        /// Verifies that without the original snippet no diagnostic can be placed in it, so the wrapped code is returned.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WithoutTheOriginalSnippet_ReturnsUpdatedCode()
        {
            ExecutionResult result = CreateWrappedFailure(CreateAmbiguousReferenceError(1, null));

            ExecuteDynamicCodeResponse response = _factory.ConvertExecutionResultToResponse(result);

            Assert.That(response.UpdatedCode, Is.EqualTo(result.UpdatedCode));
        }

        /// <summary>
        /// Verifies a diagnostic whose line falls in the snippet's range but whose file is the wrapper source is treated
        /// as outside the snippet: the wrapped code is returned and the wrapper-origin note is attached.
        /// </summary>
        [TestCase("/tmp/x/DynamicCommand.cs")]
        [TestCase("C:\\Temp\\DynamicCommand.cs")]
        public void ConvertExecutionResultToResponse_WithAWrapperFileInsideTheSnippetRange_TreatsItAsOutside(string file)
        {
            ExecutionResult result = CreateWrappedFailure(CreateAmbiguousReferenceError(1, file));

            ExecuteDynamicCodeResponse response = _factory.ConvertExecutionResultToResponse(result, UserSnippet);

            Assert.That(response.UpdatedCode, Is.EqualTo(result.UpdatedCode));
            Assert.That(response.CompilationErrors[0].Hint, Does.EndWith(WrapperOriginHint));
        }

        /// <summary>
        /// Verifies a diagnostic in the user-snippet file, with or without a directory, stays inside the snippet:
        /// the wrapped code is omitted and no wrapper-origin note is attached.
        /// </summary>
        [TestCase("user-snippet.cs")]
        [TestCase("C:\\Temp\\user-snippet.cs")]
        public void ConvertExecutionResultToResponse_WithTheUserSnippetFile_TreatsItAsInside(string file)
        {
            ExecutionResult result = CreateWrappedFailure(CreateAmbiguousReferenceError(1, file));

            ExecuteDynamicCodeResponse response = _factory.ConvertExecutionResultToResponse(result, UserSnippet);

            Assert.That(Serialize(response).Property("UpdatedCode"), Is.Null);
            Assert.That(response.CompilationErrors[0].Hint, Does.Not.Contain(WrapperOriginHint));
        }

        /// <summary>
        /// Verifies a failure response no longer carries the duplicated Diagnostics, DiagnosticsSummary, and Error keys.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WithAFailure_OmitsTheDuplicatedKeys()
        {
            ExecutionResult result = CreateWrappedFailure(CreateAmbiguousReferenceError(5, null));

            JObject serialized = Serialize(_factory.ConvertExecutionResultToResponse(result, UserSnippet));

            Assert.That(serialized.Property("Diagnostics"), Is.Null);
            Assert.That(serialized.Property("DiagnosticsSummary"), Is.Null);
            Assert.That(serialized.Property("Error"), Is.Null);
            Assert.That(serialized.Property("ErrorMessage"), Is.Not.Null);
            Assert.That(serialized.Property("CompilationErrors"), Is.Not.Null);
        }

        /// <summary>
        /// Verifies the summary line names the error code once when the message already starts with it.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WhenTheMessageStartsWithItsCode_SummarizesTheCodeOnce()
        {
            ExecutionResult result = CreateFailure(new CompilationError
            {
                Line = 1,
                ErrorCode = "CS0117",
                Message = "CS0117: 'GameObject' does not contain a definition for 'Fnd'"
            });

            ExecuteDynamicCodeResponse response = _factory.ConvertExecutionResultToResponse(result, UserSnippet);

            Assert.That(
                response.Logs,
                Has.Member("Errors: 1 unique (1 total). First at L1: CS0117: 'GameObject' does not contain a definition for 'Fnd'"));
        }

        /// <summary>
        /// Verifies the summary line puts the error code in front of a message that does not start with it.
        /// </summary>
        [Test]
        public void ConvertExecutionResultToResponse_WhenTheMessageLacksItsCode_PrefixesTheCode()
        {
            ExecutionResult result = CreateFailure(new CompilationError
            {
                Line = 1,
                ErrorCode = "CS0103",
                Message = "The name 'x' does not exist"
            });

            ExecuteDynamicCodeResponse response = _factory.ConvertExecutionResultToResponse(result, UserSnippet);

            Assert.That(
                response.Logs,
                Has.Some.EndsWith("First at L1: CS0103 The name 'x' does not exist"));
        }

        private static CompilationError CreateAmbiguousReferenceError(int line, string file)
        {
            return new CompilationError
            {
                Line = line,
                ErrorCode = "CS0104",
                Message = "'Object' is an ambiguous reference between 'UnityEngine.Object' and 'object'",
                File = file
            };
        }

        private static ExecutionResult CreateWrappedFailure(params CompilationError[] errors)
        {
            return new ExecutionResult
            {
                Success = false,
                ErrorMessage = "Compilation failed",
                CompilationErrors = new List<CompilationError>(errors),
                UpdatedCode = WrapSnippet()
            };
        }

        private static string WrapSnippet()
        {
            return "class Wrapper\n{\n"
                + WrapperTemplate.UserCodeStartMarker + "\n" + UserSnippet + "\n"
                + WrapperTemplate.UserCodeEndMarker + "\n}";
        }

        private static JObject Serialize(ExecuteDynamicCodeResponse response)
        {
            return JObject.Parse(JsonConvert.SerializeObject(response, JsonRpcResponseSerializer.Settings));
        }

        private static ExecutionResult CreateFailure(CompilationError error)
        {
            return new ExecutionResult
            {
                Success = false,
                ErrorMessage = "Compilation failed",
                CompilationErrors = new List<CompilationError> { error }
            };
        }
    }
}
