using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

using Newtonsoft.Json.Linq;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Converts dynamic-code execution results into wire-visible tool responses.
    /// </summary>
    internal sealed class DynamicCodeExecutionResponseFactory
    {
        private readonly DynamicCodeFriendlyErrorConverter _friendlyErrorConverter;

        internal DynamicCodeExecutionResponseFactory()
        {
            _friendlyErrorConverter = new DynamicCodeFriendlyErrorConverter();
        }

        internal static bool IsCancelledResult(ExecutionResult executionResult)
        {
            return executionResult != null
                && !executionResult.Success
                && string.Equals(
                    executionResult.ErrorMessage,
                    UnityCliLoopConstants.ERROR_MESSAGE_EXECUTION_CANCELLED,
                    StringComparison.Ordinal);
        }

        internal static bool IsRuntimeRestartingResult(ExecutionResult executionResult)
        {
            return executionResult != null
                && !executionResult.Success
                && string.Equals(
                    executionResult.ErrorMessage,
                    UnityCliLoopConstants.ERROR_MESSAGE_DYNAMIC_CODE_RUNTIME_RESTARTING,
                    StringComparison.Ordinal);
        }

        internal static ExecuteDynamicCodeResponse CreateCancelledResponse(ExecutionResult executionResult = null)
        {
            return new ExecuteDynamicCodeResponse
            {
                Success = false,
                Result = string.Empty,
                Logs = new List<string> { "Execution cancelled" },
                CompilationErrors = new List<CompilationErrorDto>(),
                ErrorMessage = UnityCliLoopConstants.ERROR_MESSAGE_EXECUTION_CANCELLED,
                PartialResults = executionResult?.PartialResults != null
                    ? new Dictionary<string, string>(executionResult.PartialResults)
                    : new Dictionary<string, string>()
            };
        }

        internal static ExecuteDynamicCodeResponse CreateRuntimeRestartingResponse()
        {
            return new ExecuteDynamicCodeResponse
            {
                Success = false,
                Result = string.Empty,
                Logs = new List<string>
                {
                    UnityCliLoopConstants.ERROR_MESSAGE_DYNAMIC_CODE_RUNTIME_RESTARTING
                },
                CompilationErrors = new List<CompilationErrorDto>(),
                ErrorMessage = UnityCliLoopConstants.ERROR_MESSAGE_DYNAMIC_CODE_RUNTIME_RESTARTING,
                NextActions = UnityCliLoopConstants.DYNAMIC_CODE_RUNTIME_RESTARTING_NEXT_ACTIONS
            };
        }

        internal static ExecutionResult CreateRuntimeRestartingExecutionResult()
        {
            return new ExecutionResult
            {
                Success = false,
                ErrorMessage = UnityCliLoopConstants.ERROR_MESSAGE_DYNAMIC_CODE_RUNTIME_RESTARTING,
                Logs = new List<string>
                {
                    UnityCliLoopConstants.ERROR_MESSAGE_DYNAMIC_CODE_RUNTIME_RESTARTING
                }
            };
        }

        internal ExecuteDynamicCodeResponse ConvertExecutionResultToResponse(
            ExecutionResult result,
            string originalUserSnippet = null)
        {
            ExecuteDynamicCodeResponse response = new()            {
                Success = result.Success,
                Result = result.Result is JToken ? result.Result : result.Result?.ToString() ?? string.Empty,
                ResultOmitted = result.ResultOmitted,
                Logs = result.Logs ?? new List<string>(),
                CompilationErrors = new List<CompilationErrorDto>(),
                ErrorMessage = result.ErrorMessage ?? string.Empty,
                PartialResults = result.PartialResults != null
                    ? new Dictionary<string, string>(result.PartialResults)
                    : new Dictionary<string, string>(),
                Timings = result.Timings != null ? new List<string>(result.Timings) : new List<string>(),
                NextActions = result.NextActions.Count > 0 ? result.NextActions.ToArray() : null
            };

            if (!result.Success)
            {
                ApplyFailureResponseDetails(response, result, originalUserSnippet);
            }

            if (result.Exception != null)
            {
                ApplyExceptionResponseDetails(response, result.Exception);
            }
            else
            {
                // Why also scan Logs: CommandRunner puts runtime stacks into Logs without setting
                // ExecutionResult.Exception, so ApplyExceptionResponseDetails alone would miss them.
                PrependUserSnippetExceptionLine(response, null);
            }

            if (result.AutoInjectedNamespaces != null && result.AutoInjectedNamespaces.Count > 0)
            {
                AddAutoInjectedNamespaceHints(response, result.AutoInjectedNamespaces);
            }

            return response;
        }

        private void ApplyFailureResponseDetails(
            ExecuteDynamicCodeResponse response,
            ExecutionResult result,
            string originalUserSnippet)
        {
            DynamicCodeFriendlyError friendlyError = _friendlyErrorConverter.Convert(result);
            response.ErrorMessage = friendlyError.FriendlyMessage;
            response.Logs = result.Logs != null ? new List<string>(result.Logs) : new List<string>();
            AddFriendlyFailureDetails(response.Logs, friendlyError);
            bool hasDiagnosticOutsideUserSnippet = ApplyCompilationDiagnostics(response, result, originalUserSnippet);
            // The wrapped code only helps when a diagnostic points into it; for errors in the
            // caller's own lines it repeats their snippet inside boilerplate.
            response.UpdatedCode = hasDiagnosticOutsideUserSnippet ? result.UpdatedCode : null;
        }

        // Returns whether any diagnostic points outside the user snippet.
        private static bool ApplyCompilationDiagnostics(
            ExecuteDynamicCodeResponse response,
            ExecutionResult result,
            string originalUserSnippet)
        {
            if (result.CompilationErrors?.Any() != true)
            {
                return false;
            }

            BuiltDiagnostics built = BuildDiagnostics(
                result.CompilationErrors,
                result.UpdatedCode,
                originalUserSnippet,
                result.AmbiguousTypeCandidates);
            response.CompilationErrors = built.Items;
            response.Logs.Add(CreateDiagnosticsSummary(built.Items, result.CompilationErrors.Count));
            return built.HasDiagnosticOutsideUserSnippet;
        }

        // Why totalBeforeDeduplication is a parameter: BuildDiagnostics already deduplicated the
        // list, so counting it here can only ever reproduce the unique count — the raw total must
        // come from the pre-deduplication source.
        private static string CreateDiagnosticsSummary(
            List<CompilationErrorDto> diagnostics,
            int totalBeforeDeduplication)
        {
            int unique = diagnostics.Count;
            CompilationErrorDto first = diagnostics.First();
            // Compiler messages often already start with "CS0117:", and repeating the code reads as two errors.
            string firstText = first.Message != null
                && first.Message.StartsWith(first.ErrorCode + ":", StringComparison.Ordinal)
                    ? first.Message
                    : $"{first.ErrorCode} {first.Message}";
            return $"Errors: {unique} unique ({totalBeforeDeduplication} total). First at L{first.Line}: {firstText}";
        }

        private static void ApplyExceptionResponseDetails(
            ExecuteDynamicCodeResponse response,
            Exception exception)
        {
            response.Logs ??= new List<string>();
            PrependUserSnippetExceptionLine(response, exception);
            response.Logs.Add($"Exception: {exception.Message}");
            if (!string.IsNullOrEmpty(exception.StackTrace))
            {
                response.Logs.Add($"Stack Trace: {exception.StackTrace}");
            }
        }

        // Why prepend: agents scan Logs top-down; the raw stack still follows for detail.
        private static void PrependUserSnippetExceptionLine(
            ExecuteDynamicCodeResponse response,
            Exception exception)
        {
            response.Logs ??= new List<string>();
            string stackHaystack = exception?.StackTrace;
            if (string.IsNullOrEmpty(stackHaystack))
            {
                stackHaystack = string.Join("\n", response.Logs);
            }

            if (!TryExtractUserSnippetLineNumber(stackHaystack, out int userSnippetLine))
            {
                return;
            }

            string message = exception?.Message;
            if (string.IsNullOrEmpty(message))
            {
                message = response.ErrorMessage ?? string.Empty;
            }

            string header = $"Exception at user snippet line {userSnippetLine}: {message}";
            if (response.Logs.Count > 0 && string.Equals(response.Logs[0], header, StringComparison.Ordinal))
            {
                return;
            }

            response.Logs.Insert(0, header);
        }

        // Why string parse only: wrapper already emits #line 1 "user-snippet.cs", so a portable
        // PDB records user lines directly — no wrapper-to-user conversion table.
        // Why both formats: .NET uses "user-snippet.cs:line N"; Unity/Mono often uses
        // "…/user-snippet.cs:N" without the "line" keyword.
        internal static bool TryExtractUserSnippetLineNumber(string stackTrace, out int lineNumber)
        {
            lineNumber = 0;
            if (string.IsNullOrEmpty(stackTrace))
            {
                return false;
            }

            Match match = Regex.Match(stackTrace, @"user-snippet\.cs:(?:line )?(\d+)");
            if (!match.Success)
            {
                return false;
            }

            return int.TryParse(match.Groups[1].Value, out lineNumber) && lineNumber > 0;
        }

        private static void AddAutoInjectedNamespaceHints(
            ExecuteDynamicCodeResponse response,
            List<AutoInjectedNamespace> autoInjectedNamespaces)
        {
            response.Logs ??= new List<string>();
            List<string> hints = AutoInjectedNamespaceHintBuilder.BuildHints(autoInjectedNamespaces);
            foreach (string hint in hints)
            {
                response.Logs.Add(hint);
            }
        }

        private static void AddFriendlyFailureDetails(
            List<string> logs,
            DynamicCodeFriendlyError friendlyError)
        {
            UnityEngine.Debug.Assert(logs != null, "logs must not be null");
            UnityEngine.Debug.Assert(friendlyError != null, "friendlyError must not be null");

            AddLogIfNotEmpty(logs, "Explanation: ", friendlyError.Explanation);
            AddLogIfNotEmpty(logs, "Example: ", friendlyError.Example);

            if (friendlyError.SuggestedSolutions.Count == 0)
            {
                return;
            }

            logs.Add("Solutions:");
            foreach (string solution in friendlyError.SuggestedSolutions)
            {
                logs.Add("- " + solution);
            }
        }

        private static void AddLogIfNotEmpty(List<string> logs, string prefix, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            logs.Add(prefix + value);
        }

        private static BuiltDiagnostics BuildDiagnostics(
            List<CompilationError> errors,
            string updatedCode,
            string originalUserSnippet,
            Dictionary<string, List<string>> ambiguousCandidates = null)
        {
            List<CompilationErrorDto> list = new();
            bool hasDiagnosticOutsideUserSnippet = false;
            bool hasUserSnippetRegion = WrappedDynamicCodeUserSnippetExtractor.TryExtract(updatedCode, out _);
            string[] originalUserLines = DynamicCodeUserSnippetLines.Split(originalUserSnippet);
            string[] fallbackLines = string.IsNullOrEmpty(updatedCode)
                ? System.Array.Empty<string>()
                : updatedCode.Split(new[] { '\n' }, StringSplitOptions.None);

            foreach (CompilationError error in errors)
            {
                (string hint, List<string> suggestions) = GetHintAndSuggestions(error, ambiguousCandidates);
                // Why the file too: the caller's using directives and hoisted literals sit before the
                // #line directive, so their diagnostics keep physical line numbers that can fall in range.
                bool useOriginalUserContext = hasUserSnippetRegion
                    && IsUserSnippetFile(error.File)
                    && DynamicCodeDiagnosticContextBuilder.IsUserSnippetLineInRange(originalUserLines, error.Line);
                if (!useOriginalUserContext)
                {
                    hasDiagnosticOutsideUserSnippet = true;
                }

                string[] contextLines = useOriginalUserContext ? originalUserLines : fallbackLines;
                // why: compiler column is measured on hoisted wrapped source while Context shows original
                // user text; literals hoisted on the same line before the error site can shift column a few
                // positions even after indent subtraction.
                int contextColumn = useOriginalUserContext
                    ? DynamicCodeDiagnosticColumnMapper.MapWrappedColumnToUserColumn(error.Column)
                    : error.Column;
                int reportedColumn = useOriginalUserContext ? contextColumn : error.Column;
                string context = ExtractContext(contextLines, error.Line, contextColumn);
                if (hasUserSnippetRegion && !useOriginalUserContext && error.Line > 0)
                {
                    hint = AppendWrapperOriginHint(hint);
                }

                list.Add(new CompilationErrorDto
                {
                    Line = error.Line,
                    Column = reportedColumn,
                    Message = error.Message,
                    ErrorCode = error.ErrorCode,
                    Hint = hint,
                    Suggestions = suggestions,
                    Context = context,
                    PointerColumn = reportedColumn
                });
            }

            List<CompilationErrorDto> unique = list
                .GroupBy(diagnostic => new
                {
                    diagnostic.Line,
                    diagnostic.Column,
                    diagnostic.ErrorCode,
                    diagnostic.Message
                })
                .Select(group => group.First())
                .ToList();
            return new BuiltDiagnostics(unique, hasDiagnosticOutsideUserSnippet);
        }

        // An empty file keeps the line-only check, so a compiler path that reports no file
        // behaves as before. Both separators count because Path.GetFileName on macOS ignores backslashes.
        private static bool IsUserSnippetFile(string file)
        {
            if (string.IsNullOrEmpty(file))
            {
                return true;
            }

            int separator = file.LastIndexOfAny(new[] { '/', '\\' });
            string name = separator < 0 ? file : file.Substring(separator + 1);
            return string.Equals(name, WrapperTemplate.UserSnippetFileName, StringComparison.Ordinal);
        }

        /// <summary>
        /// Deduplicated diagnostics together with whether any of them points outside the user snippet.
        /// </summary>
        private sealed class BuiltDiagnostics
        {
            internal BuiltDiagnostics(List<CompilationErrorDto> items, bool hasDiagnosticOutsideUserSnippet)
            {
                Items = items;
                HasDiagnosticOutsideUserSnippet = hasDiagnosticOutsideUserSnippet;
            }

            internal List<CompilationErrorDto> Items { get; }

            internal bool HasDiagnosticOutsideUserSnippet { get; }
        }

        private static string AppendWrapperOriginHint(string hint)
        {
            const string wrapperOriginHint =
                "This diagnostic line does not map to the user snippet; it likely refers to generated wrapper code.";
            if (string.IsNullOrEmpty(hint))
            {
                return wrapperOriginHint;
            }

            if (hint.Contains(wrapperOriginHint, StringComparison.Ordinal))
            {
                return hint;
            }

            return hint + " " + wrapperOriginHint;
        }

        private static (string hint, List<string> suggestions) GetHintAndSuggestions(
            CompilationError error,
            Dictionary<string, List<string>> ambiguousCandidates = null)
        {
            string hint = string.Empty;
            List<string> suggestions = new();

            // A missing type that hot reload introduced is a design limit of this tool, not a
            // spelling or using-directive problem, so it is explained before the generic hints.
            if (TryBuildIntroducedTypeHint(
                    error,
                    ambiguousCandidates,
                    out string introducedTypeHint,
                    out List<string> introducedTypeSuggestions))
            {
                return (introducedTypeHint, introducedTypeSuggestions);
            }

            // A member hot reload added is the same kind of design limit, and it is explained after
            // the introduced type: a CS0103 can name either, and the type is the larger fact.
            if (TryBuildAddedMemberHint(
                    error,
                    out string addedMemberHint,
                    out List<string> addedMemberSuggestions))
            {
                return (addedMemberHint, addedMemberSuggestions);
            }

            switch (error.ErrorCode)
            {
                case "CS0246":
                    return BuildTypeNotFoundHint(error, ambiguousCandidates);

                case "CS0103":
                    string identifierName = CompilationDiagnosticMessageParser.ExtractTypeNameFromMessage(error.Message);
                    if (identifierName != null
                        && ambiguousCandidates != null
                        && ambiguousCandidates.TryGetValue(identifierName, out List<string> identifierCandidates))
                    {
                        string candidateList = string.Join(", ", identifierCandidates);
                        hint = $"Auto-using resolution found multiple candidates for '{identifierName}': {candidateList}. Use a fully-qualified name or add the correct using directive.";
                        foreach (string ns in identifierCandidates)
                        {
                            suggestions.Add($"Use {ns}.{identifierName}");
                        }

                        return (hint, suggestions);
                    }

                    hint = "Identifier does not exist in the current context. Check spelling, declaration scope, and whether this should be a type name.";
                    suggestions.Add("Declare the identifier before use");
                    suggestions.Add("If this is a type name, use a fully-qualified name or add the correct using directive");
                    return (hint, suggestions);

                case "CS0104":
                    hint = "Identifier is ambiguous; qualify explicitly (e.g., UnityEngine.Object).";
                    suggestions.Add("Qualify with full namespace (e.g., UnityEngine.Object)");
                    return (hint, suggestions);

                default:
                    (bool matched, string constraintHint, string constraintSuggestion) = DynamicCodeTranspilerConstraintHints.TryBuildHint(
                        error.ErrorCode,
                        error.Message);
                    if (matched)
                    {
                        hint = constraintHint;
                        if (!string.IsNullOrEmpty(constraintSuggestion))
                        {
                            suggestions.Add(constraintSuggestion);
                        }
                    }

                    return (hint, suggestions);
            }
        }

        private static (string hint, List<string> suggestions) BuildTypeNotFoundHint(
            CompilationError error,
            Dictionary<string, List<string>> ambiguousCandidates)
        {
            List<string> suggestions = new();
            string typeName = CompilationDiagnosticMessageParser.ExtractTypeNameFromMessage(error.Message);
            if (typeName != null
                && ambiguousCandidates != null
                && ambiguousCandidates.TryGetValue(typeName, out List<string> candidates))
            {
                string candidateList = string.Join(", ", candidates);
                string ambiguousHint = $"Auto-using resolution found multiple candidates for '{typeName}': {candidateList}. Use a fully-qualified name or add the correct using directive.";
                foreach (string ns in candidates)
                {
                    suggestions.Add($"Use {ns}.{typeName}");
                }

                return (ambiguousHint, suggestions);
            }

            suggestions.Add("Use fully-qualified name (e.g., UnityEngine.Mathf, System.Linq.Enumerable)");
            suggestions.Add("Add the appropriate using directive at the top of the snippet");
            return (
                "Auto-using resolution was attempted but could not resolve this identifier. Use a fully-qualified name (e.g., UnityEngine.Mathf) or add the correct using directive.",
                suggestions);
        }

        private static bool TryBuildIntroducedTypeHint(
            CompilationError error,
            Dictionary<string, List<string>> ambiguousCandidates,
            out string hint,
            out List<string> suggestions)
        {
            IReadOnlyList<string> introducedTypeNames =
                HotReloadIntroducedTypeCoordination.DescribeActiveTypeNames?.Invoke();
            if (!IntroducedTypeDiagnosticHint.TryBuild(
                    error.ErrorCode,
                    error.Message,
                    introducedTypeNames,
                    out hint,
                    out suggestions))
            {
                return false;
            }

            // The ambiguous candidates stay available behind the introduced-type ones: the
            // diagnostic cannot tell which of the two the caller meant.
            AppendAmbiguousCandidateSuggestions(error, ambiguousCandidates, suggestions);
            return true;
        }

        private static bool TryBuildAddedMemberHint(
            CompilationError error,
            out string hint,
            out List<string> suggestions)
        {
            IReadOnlyList<string> addedMemberNames =
                HotReloadAddedMemberCoordination.DescribeActiveAddedMemberNames?.Invoke();
            return AddedMemberDiagnosticHint.TryBuild(
                error.ErrorCode,
                error.Message,
                addedMemberNames,
                out hint,
                out suggestions);
        }

        private static void AppendAmbiguousCandidateSuggestions(
            CompilationError error,
            Dictionary<string, List<string>> ambiguousCandidates,
            List<string> suggestions)
        {
            if (ambiguousCandidates == null)
            {
                return;
            }

            string typeName = CompilationDiagnosticMessageParser.ExtractTypeNameFromMessage(error.Message);
            if (typeName == null
                || !ambiguousCandidates.TryGetValue(typeName, out List<string> candidates))
            {
                return;
            }

            foreach (string ns in candidates)
            {
                suggestions.Add($"Use {ns}.{typeName}");
            }
        }

        private static string ExtractContext(
            string[] lines,
            int lineNumber1Based,
            int column1Based)
        {
            return DynamicCodeDiagnosticContextBuilder.BuildContext(lines, lineNumber1Based, column1Based);
        }
    }
}
