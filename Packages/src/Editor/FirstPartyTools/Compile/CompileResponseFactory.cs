using System;
using System.Linq;
using Debug = UnityEngine.Debug;

using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Creates CompileResponse DTOs from raw CompileResult values produced by CompileResultFactory.
    /// </summary>
    internal static class CompileResponseFactory
    {
        private const string MissingTestFrameworkReferenceHint =
            "Possible test asmdef issue: Unity test framework symbols are missing. Make sure com.unity.test-framework is installed and add optionalUnityReferences: [\"TestAssemblies\"] or enable testAssemblies on the test asmdef.";

        private static readonly string[] ExternalSceneChangeNextActions =
        {
            "Reload each changed Scene with execute-dynamic-code, for example: " +
            "`uloop execute-dynamic-code --code 'using UnityEditor.SceneManagement; using UnityEngine.SceneManagement; " +
            "EditorSceneManager.OpenScene(\"<SCENE_ASSET_PATH>\", OpenSceneMode.Single);'` " +
            "using the Scene path from Errors[].File. OpenSceneMode.Single discards unsaved in-editor Scene changes.",
            "If the Scene has unsaved in-editor changes that conflict with the external change, decide first: " +
            "save the Scene to keep editor changes, or reload it to take the external content."
        };

        internal static CompileResponse CreateResponse(
            CompileResult result,
            bool forceRecompile,
            string playModeStopWarning)
        {
            Debug.Assert(result != null, "result must not be null");

            CompileResponse response = CreateResponseWithoutApiUpdaterConsent(
                result,
                forceRecompile,
                playModeStopWarning);
            CompileApiUpdaterConsentResponseComposer.Apply(response, result.ApiUpdaterConsentDeclined);
            if (ShouldApplyErrorNextActions(result, forceRecompile))
            {
                CompileErrorNextActionsComposer.Apply(response, result.Errors);
            }

            return response;
        }

        /// <summary>
        /// Why: force-compile and indeterminate results withhold reliable issue lists.
        /// Appending a rewrite action from those errors would misdirect agents again.
        /// </summary>
        private static bool ShouldApplyErrorNextActions(CompileResult result, bool forceRecompile)
        {
            if (result.IsIndeterminate)
            {
                return false;
            }

            if (forceRecompile && !result.PreserveDetailsWhenForceRecompile)
            {
                return false;
            }

            return true;
        }

        private static CompileResponse CreateResponseWithoutApiUpdaterConsent(
            CompileResult result,
            bool forceRecompile,
            string playModeStopWarning)
        {
            if (forceRecompile && !result.PreserveDetailsWhenForceRecompile)
            {
                return CreateForceCompileResult(result, playModeStopWarning);
            }

            if (result.IsIndeterminate)
            {
                CompileResponse indeterminateResponse = new CompileResponse(
                    success: result.Success == true,
                    errorCount: result.ErrorCount,
                    warningCount: result.WarningCount,
                    errors: null,
                    warnings: null,
                    message: result.Message ?? "Compilation status is unknown. Use get-logs to inspect the compiler output.");
                indeterminateResponse.ErrorCode = result.ErrorCode;
                indeterminateResponse.NextActions = result.NextActions;
                indeterminateResponse.Details = result.Details;
                indeterminateResponse.Warning = playModeStopWarning;
                return indeterminateResponse;
            }

            CompileResponse response = new CompileResponse(
                success: result.Success == true,
                errorCount: result.Errors?.Length ?? 0,
                warningCount: result.Warnings?.Length ?? 0,
                errors: ToIssues(result.Errors),
                warnings: ToIssues(result.Warnings),
                message: AddMissingTestFrameworkReferenceHint(result.Message, result.Errors));
            response.NextActions = CreateExternalSceneChangeNextActions(result.Message);
            response.Warning = playModeStopWarning;
            return response;
        }

        private static string[] CreateExternalSceneChangeNextActions(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return null;
            }

            if (!message.Contains("externally changed Scene files", StringComparison.Ordinal))
            {
                return null;
            }

            return ExternalSceneChangeNextActions;
        }

        private static CompileResponse CreateForceCompileResult(CompileResult result, string playModeStopWarning)
        {
            ForceCompileUnknownResult unknownResult = ForceCompileUnknownResult.Create();
            CompileResponse response = new CompileResponse(
                success: unknownResult.Success,
                errorCount: unknownResult.ErrorCount,
                warningCount: unknownResult.WarningCount,
                errors: null,
                warnings: null,
                message: unknownResult.Message);
            response.ErrorCode = ForceCompileUnknownResult.ErrorCodeText;
            response.NextActions = new[] { ForceCompileUnknownResult.NextActionText };
            response.Warning = playModeStopWarning;
            return response;
        }

        private static CompileIssue[] ToIssues(UnityEditor.Compilation.CompilerMessage[] messages)
        {
            if (messages == null)
            {
                return null;
            }

            return messages.Select(message => new CompileIssue(message.message, message.file, message.line)).ToArray();
        }

        private static string AddMissingTestFrameworkReferenceHint(
            string message,
            UnityEditor.Compilation.CompilerMessage[] errors)
        {
            if (!ContainsMissingTestFrameworkReference(errors))
            {
                return message;
            }

            if (string.IsNullOrWhiteSpace(message))
            {
                return MissingTestFrameworkReferenceHint;
            }

            if (message.Contains(MissingTestFrameworkReferenceHint, StringComparison.Ordinal))
            {
                return message;
            }

            return $"{message} {MissingTestFrameworkReferenceHint}";
        }

        private static bool ContainsMissingTestFrameworkReference(
            UnityEditor.Compilation.CompilerMessage[] errors)
        {
            if (errors == null)
            {
                return false;
            }

            foreach (UnityEditor.Compilation.CompilerMessage error in errors)
            {
                string errorMessage = error.message ?? string.Empty;
                if (errorMessage.Contains("UnityTestAttribute", StringComparison.Ordinal)
                    || errorMessage.Contains("UnityEngine.TestTools", StringComparison.Ordinal)
                    || errorMessage.Contains("NUnit.Framework", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
