using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Decides when missing-return failures can be retried and combines retry results.
    /// </summary>
    internal static class DynamicCodeMissingReturnRetryPolicy
    {
        private const string GeneratedMethodPrefix =
            "'" + DynamicCodeConstants.DEFAULT_CLASS_NAME + "." + WrapperTemplate.ExecuteMethodName + "(";

        internal static async Task<ExecutionResult> RetryMissingReturnIfNeeded(
            ExecutionResult executionResult,
            string originalCode,
            Func<string, CancellationToken, Task<ExecutionResult>> executeRetryAsync,
            CancellationToken ct)
        {
            if (executionResult.Success)
            {
                return executionResult;
            }

            if (!IsMissingReturnOfSnippet(executionResult) || !CanRetryMissingReturn(originalCode))
            {
                return executionResult;
            }

            string codeWithReturn = AppendReturnIfMissing(originalCode);
            ExecutionResult retryResult = await executeRetryAsync(codeWithReturn, ct)
                .ConfigureAwait(false);
            if (retryResult.Success)
            {
                return retryResult;
            }

            if (retryResult.Logs?.Any() == true)
            {
                retryResult.Logs = MergeLogs(executionResult.Logs, retryResult.Logs);
            }
            else
            {
                retryResult.Logs = CloneLogs(executionResult.Logs);
            }

            return retryResult;
        }

        internal static List<string> MergeLogs(List<string> originalLogs, List<string> retryLogs)
        {
            List<string> mergedLogs = CloneLogs(originalLogs);
            if (retryLogs == null || retryLogs.Count == 0)
            {
                return mergedLogs;
            }

            if (mergedLogs == null)
            {
                return new List<string>(retryLogs);
            }

            mergedLogs.AddRange(retryLogs);
            return mergedLogs;
        }

        private static List<string> CloneLogs(List<string> logs)
        {
            return logs == null ? null : new List<string>(logs);
        }

        /// <summary>
        /// Whether the statements of the snippet lack a return. The compiler names the method, and only the
        /// generated one ends where the snippet ends: a local function or a method of a declared type does not.
        /// </summary>
        internal static bool IsMissingReturnOfSnippet(ExecutionResult executionResult)
        {
            return executionResult.CompilationErrors?.Any(error =>
                error?.ErrorCode == "CS0161"
                && error.Message?.Contains(GeneratedMethodPrefix) == true) == true;
        }

        internal static bool CanRetryMissingReturn(string originalCode)
        {
            SourceShapeResult shape = SourceShaper.Analyze(originalCode ?? string.Empty);
            return shape.HasTopLevelStatements
                   && !shape.HasNamespaceDeclaration;
        }

        internal static string AppendReturnIfMissing(string originalCode)
        {
            string code = originalCode ?? string.Empty;
            string trimmed = code.TrimEnd();
            bool endsWithSemicolon = trimmed.EndsWith(";");
            string builder = endsWithSemicolon ? code : code + ";";
            return builder + "\nreturn null;";
        }
    }
}
