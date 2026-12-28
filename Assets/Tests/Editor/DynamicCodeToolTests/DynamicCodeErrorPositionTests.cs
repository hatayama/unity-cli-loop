using System;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.DynamicCodeToolTests
{
    /// <summary>
    /// Verifies that the position of a compile error in the answer is the position in the snippet the caller
    /// wrote, although the compiler sees a source in which parameters replace the literals. The tests only
    /// compile; they never run the snippet.
    /// </summary>
    public sealed class DynamicCodeErrorPositionTests
    {
        private const string Missing = "CS0103";

        /// <summary>
        /// Verifies the line, the column and the ^ of an error, with literals before it, behind it, on other
        /// lines, in declared types, and with an error at a literal itself.
        /// </summary>
        [TestCase("Debug.Log(\"a\" + 5 + missing);", Missing, 1, 21)]
        [TestCase("int x = 1; int y = 2; int z = missing;", Missing, 1, 31)]
        [TestCase("Debug.Log(\"x\")", "CS1002", 1, 15)]
        [TestCase("object a = null; Debug.Log(missing);", Missing, 1, 28)]
        [TestCase("Debug.Log(missing + 5 + \"a\");", Missing, 1, 11)]
        [TestCase("Debug.Log(\"a\" + 5);\n  int b = 12345 + missing;", Missing, 2, 19)]
        [TestCase("int a = 5;\r\nint b = 6;\r\nint c = 7 + missing;", Missing, 3, 13)]
        [TestCase("string s = @\"a\n 5 \"; int b = 5 + missing;", Missing, 2, 19)]
        [TestCase("Debug.Log(\"\\\"\\u0041\\n\" + missing);", Missing, 1, 26)]
        [TestCase("Debug.Log(\"a long text that is longer than a name\" + missing);", Missing, 1, 54)]
        [TestCase("long a = 5L; long b = 5L + missing;", Missing, 1, 28)]
        [TestCase("int a = 5; int b = \"text\";", "CS0029", 1, 20)]
        [TestCase("Debug.Log($\"{5}\" + 5 + missing);", Missing, 1, 24)]
        [TestCase("class T { } Debug.Log(5 + missing);", Missing, 1, 27)]
        [TestCase("class T { int a = 5; int b = 5 + missing; } int c = 5;", Missing, 1, 34)]
        [TestCase("int c = 5; Debug.Log(\"a\"); class T { int a = 5 + missing; }", Missing, 1, 50)]
        [TestCase("Debug.Log(\"a\");\nclass T { int a = 5 + missing; }", Missing, 2, 23)]
        [TestCase("class T {\n} int c = 5; Debug.Log(5 + missing);", Missing, 2, 28)]
        [TestCase("int a = 5; Debug.Log(\"open);\nDebug.Log(\"b\");", "CS1010", 1, 22)]
        [TestCase("Debug.Log(\"open);\nDebug.Log(\"b\" + missing;", "CS1026", 2, 24)]
        public async Task CompileError_IsReportedAtItsPositionInTheSnippet(
            string snippet,
            string errorCode,
            int line,
            int column)
        {
            CompilationErrorDto error = await FindErrorAsync(snippet, errorCode);

            Assert.That((error.Line, error.Column, error.PointerColumn), Is.EqualTo((line, column, column)));
            string[] contextLines = error.Context.Replace("\r\n", "\n").Split('\n');
            int errorLineIndex = Array.FindIndex(contextLines, text => text.StartsWith($"L{line}:", StringComparison.Ordinal));
            Assert.That(contextLines[errorLineIndex + 1].IndexOf('^'), Is.EqualTo($"L{line}:".Length + column - 1));
        }

        private static async Task<CompilationErrorDto> FindErrorAsync(string snippet, string errorCode)
        {
            using DynamicCodeCompiler compiler = new();
            CompilationResult compiled = await compiler.CompileAsync(
                new CompilationRequest
                {
                    Code = snippet,
                    ClassName = DynamicCodeConstants.DEFAULT_CLASS_NAME,
                    Namespace = DynamicCodeConstants.DEFAULT_NAMESPACE
                },
                CancellationToken.None);
            ExecuteDynamicCodeResponse response = new DynamicCodeExecutionResponseFactory().ConvertExecutionResultToResponse(
                new ExecutionResult
                {
                    Success = compiled.Success,
                    ErrorMessage = "Compilation error occurred",
                    UpdatedCode = compiled.UpdatedCode,
                    CompilationErrors = compiled.Errors
                },
                snippet);

            CompilationErrorDto error = response.CompilationErrors.Find(candidate => candidate.ErrorCode == errorCode);
            Assert.That(error, Is.Not.Null, "Precondition: the compiler must report the error.");
            return error;
        }
    }
}
