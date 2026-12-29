using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor.Compilation;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Creates raw CompileResult instances before CompileResponseFactory shapes them into CompileResponse DTOs.
    /// </summary>
    internal static class CompileResultFactory
    {
        private const string MissingWarningsMessage =
            "This Unity version does not report the messages of assemblies whose output did not change, " +
            "so warnings can be missing.";

        private const string UpToDateMessage =
            "No scripts changed since the last successful compile, so Unity did not compile " +
            "and the domain reload was skipped. Pass --force-recompile to rebuild anyway.";

        // Why not "the same errors as before": Unity also compiles by itself, and then the caller has not seen them yet.
        private const string RepeatedErrorsMessage =
            "No scripts changed since Unity last compiled, so these are the errors of that compile.";

        // Why its own text: loading packages compiles every changed script, so the compile that follows finds
        // nothing to do although scripts did change, and it cannot report that compile's warnings.
        private const string UpToDateAfterPackageLoadMessage =
            "Nothing was left to compile after Unity loaded the packages, which compiles changed scripts too. " +
            "WarningCount does not include warnings from that: run 'uloop get-logs --log-type Warning' to read them.";

        /// <summary>
        /// Creates the result of a compile that Unity finished.
        /// </summary>
        /// <param name="rawCompileMessages">The collected compiler messages, which can hold duplicates.</param>
        /// <param name="canMissWarnings">True when Unity compiled assemblies whose messages it did not hand over,
        /// so the result has to say that its warnings are not complete.</param>
        /// <param name="repeatsFailedCompile">True when no script changed since a compile that failed, so the result
        /// has to say which compile its errors are from.</param>
        internal static CompileResult CreateCompileResult(
            CompilerMessage[] rawCompileMessages,
            bool canMissWarnings,
            bool repeatsFailedCompile)
        {
            CompilerMessage[] compileMessages = RemoveDuplicates(rawCompileMessages);
            int errorCount = compileMessages.Count(m => m.type == CompilerMessageType.Error);
            int warningCount = compileMessages.Count(m => m.type == CompilerMessageType.Warning);

            CompilerMessage[] errors = compileMessages.Where(m => m.type == CompilerMessageType.Error).ToArray();
            CompilerMessage[] warnings = compileMessages.Where(m => m.type == CompilerMessageType.Warning).ToArray();

            return new CompileResult(
                success: errorCount == 0,
                errorCount: errorCount,
                warningCount: warningCount,
                completedAt: DateTime.Now,
                messages: compileMessages,
                errors: errors,
                warnings: warnings,
                message: DescribeCompile(canMissWarnings, repeatsFailedCompile && errorCount > 0)
            );
        }

        private static string DescribeCompile(bool canMissWarnings, bool hasRepeatedErrors)
        {
            if (canMissWarnings)
            {
                return MissingWarningsMessage;
            }

            return hasRepeatedErrors ? RepeatedErrorsMessage : null;
        }

        /// <summary>
        /// Creates the result used when Unity stops compiling before the finish callback is received.
        /// </summary>
        internal static CompileResult CreateStoppedWithoutFinishResult(
            AssemblyDefinitionConsoleErrorResult assemblyDefinitionErrors,
            CompilerMessage[] compileMessages,
            string message)
        {
            UnityEngine.Debug.Assert(assemblyDefinitionErrors != null, "assemblyDefinitionErrors must not be null");
            UnityEngine.Debug.Assert(compileMessages != null, "compileMessages must not be null");

            if (assemblyDefinitionErrors.HasErrors)
            {
                return CreateAssemblyDefinitionFailureResult(assemblyDefinitionErrors);
            }

            return CreateIndeterminateCompileResultFromMessages(compileMessages, message);
        }

        /// <summary>
        /// Creates an unknown compile result from the compiler messages already observed by this request.
        /// </summary>
        private static CompileResult CreateIndeterminateCompileResultFromMessages(
            CompilerMessage[] rawCompileMessages,
            string message)
        {
            UnityEngine.Debug.Assert(rawCompileMessages != null, "compileMessages must not be null");
            CompilerMessage[] compileMessages = RemoveDuplicates(rawCompileMessages);

            CompilerMessage[] errors = compileMessages.Where(m => m.type == CompilerMessageType.Error).ToArray();
            CompilerMessage[] warnings = compileMessages.Where(m => m.type == CompilerMessageType.Warning).ToArray();
            return new CompileResult(
                success: null,
                errorCount: errors.Length,
                warningCount: warnings.Length,
                completedAt: DateTime.Now,
                messages: compileMessages,
                errors: errors,
                warnings: warnings,
                isIndeterminate: true,
                message: message
            );
        }

        /// <summary>
        /// Creates the result used when Unity accepted the compile request but never raised compilationStarted
        /// within the pending-start timeout. The request is still queued inside the Editor, so the result is
        /// indeterminate and carries the Editor state that explains why the compile is being withheld.
        /// </summary>
        internal static CompileResult CreateNotStartedResult(CompileStartPendingDiagnostics diagnostics)
        {
            UnityEngine.Debug.Assert(diagnostics != null, "diagnostics must not be null");

            return new CompileResult(
                success: false,
                errorCount: 0,
                warningCount: 0,
                completedAt: DateTime.Now,
                messages: Array.Empty<CompilerMessage>(),
                errors: Array.Empty<CompilerMessage>(),
                warnings: Array.Empty<CompilerMessage>(),
                isIndeterminate: true,
                message: BuildNotStartedMessage(diagnostics),
                errorCode: CompileLifecycleErrorCodes.CompileNotStartedErrorCodeText,
                nextActions: CreateNotStartedNextActions(),
                details: diagnostics.ToDetails()
            );
        }

        // Why split on the window-active flag: with the Editor in the background the fix is to focus it,
        // while an active window that still withholds the compile most often points at a mouse button Unity
        // believes is held, which focusing alone does not always clear. "Most often" because a reload lock
        // held by another tool leaves the same CanReloadAssemblies reading, so the message must not claim more.
        private static string BuildNotStartedMessage(CompileStartPendingDiagnostics diagnostics)
        {
            string pendingSeconds = diagnostics.PendingSeconds.ToString("0", CultureInfo.InvariantCulture);
            if (diagnostics.IsEditorWindowActive)
            {
                return
                    $"Unity accepted the compile request but did not start compiling within {pendingSeconds} seconds " +
                    "although the Editor window is active. This most often means Unity believes a mouse button is still held. " +
                    "Release any mouse button and click inside the Unity window, then rerun the command " +
                    "(`uloop compile`, or `uloop run-tests` when its compile stalled).";
            }

            return
                $"Unity accepted the compile request but did not start compiling within {pendingSeconds} seconds " +
                "while the Editor window was in the background. " +
                "Click inside the Unity window, then rerun the command " +
                "(`uloop compile`, or `uloop run-tests` when its compile stalled).";
        }

        // Why name both commands: run-tests compiles implicitly and stops on this error, so sending
        // its user to `uloop compile` alone would leave the tests unrun.
        private static string[] CreateNotStartedNextActions()
        {
            return new[]
            {
                "Click inside the Unity Editor window, then rerun the command " +
                "(`uloop compile`, or `uloop run-tests` when its compile stalled).",
                "If it stalls again, pause input-sharing tools such as Mouse Without Borders or remote-desktop software " +
                "that can swallow a mouse-up event, and check that no mouse button is physically held.",
                "If clicking inside the Editor does not let the compile start, restart the Editor with `uloop launch -r`."
            };
        }

        // Unity can deliver the same diagnostic more than once for one compile, so without this
        // every count and list repeats it. Only an exact match is dropped: two diagnostics that
        // differ in any field are different findings.
        private static CompilerMessage[] RemoveDuplicates(CompilerMessage[] compileMessages)
        {
            HashSet<(CompilerMessageType, string, int, int, string)> seen =
                new HashSet<(CompilerMessageType, string, int, int, string)>();
            List<CompilerMessage> unique = new List<CompilerMessage>(compileMessages.Length);
            foreach (CompilerMessage compileMessage in compileMessages)
            {
                if (seen.Add((
                        compileMessage.type,
                        compileMessage.file,
                        compileMessage.line,
                        compileMessage.column,
                        compileMessage.message)))
                {
                    unique.Add(compileMessage);
                }
            }

            return unique.Count == compileMessages.Length ? compileMessages : unique.ToArray();
        }

        /// <summary>
        /// Creates the result used when the asset refresh found nothing to compile and the last compile
        /// succeeded, so compile returns without asking Unity to compile or reload the domain.
        /// </summary>
        internal static CompileResult CreateUpToDateResult(bool afterPackageLoad)
        {
            return new CompileResult(
                success: true,
                errorCount: 0,
                warningCount: 0,
                completedAt: DateTime.Now,
                messages: Array.Empty<CompilerMessage>(),
                errors: Array.Empty<CompilerMessage>(),
                warnings: Array.Empty<CompilerMessage>(),
                message: afterPackageLoad ? UpToDateAfterPackageLoadMessage : UpToDateMessage
            );
        }

        /// <summary>
        /// Creates a failed compile result from Assembly Definition and Assembly Reference Console errors.
        /// </summary>
        internal static CompileResult CreateAssemblyDefinitionFailureResult(
            AssemblyDefinitionConsoleErrorResult assemblyDefinitionErrors)
        {
            CompilerMessage[] errors = CreateAssemblyDefinitionCompilerMessages(assemblyDefinitionErrors.Errors);
            return new CompileResult(
                success: false,
                errorCount: errors.Length,
                warningCount: 0,
                completedAt: DateTime.Now,
                messages: errors,
                errors: errors,
                warnings: Array.Empty<CompilerMessage>(),
                message: assemblyDefinitionErrors.Message
            );
        }

        /// <summary>
        /// Creates a failed compile result for external Scene changes that cannot be auto-resolved.
        /// </summary>
        internal static CompileResult CreateExternalSceneChangeFailureResult(
            (bool CanProceed, string Message, string[] ScenePaths) sceneChangeResult)
        {
            UnityEngine.Debug.Assert(!sceneChangeResult.CanProceed, "sceneChangeResult must be a failure");

            CompilerMessage[] errors = CreateExternalSceneChangeCompilerMessages(sceneChangeResult);
            return new CompileResult(
                success: false,
                errorCount: errors.Length,
                warningCount: 0,
                completedAt: DateTime.Now,
                messages: errors,
                errors: errors,
                warnings: Array.Empty<CompilerMessage>(),
                message: sceneChangeResult.Message
            );
        }

        /// <summary>
        /// Converts unresolved external Scene changes into compiler-shaped errors for compile responses.
        /// </summary>
        private static CompilerMessage[] CreateExternalSceneChangeCompilerMessages(
            (bool CanProceed, string Message, string[] ScenePaths) sceneChangeResult)
        {
            UnityEngine.Debug.Assert(sceneChangeResult.ScenePaths != null, "scene paths must not be null");
            UnityEngine.Debug.Assert(sceneChangeResult.ScenePaths.Length > 0, "scene paths must not be empty");

            CompilerMessage[] errors = new CompilerMessage[sceneChangeResult.ScenePaths.Length];
            for (int i = 0; i < sceneChangeResult.ScenePaths.Length; i++)
            {
                errors[i] = new CompilerMessage
                {
                    type = CompilerMessageType.Error,
                    message = sceneChangeResult.Message,
                    file = sceneChangeResult.ScenePaths[i],
                    line = 0
                };
            }

            return errors;
        }

        /// <summary>
        /// Converts Assembly Definition and Assembly Reference Console errors into compiler messages.
        /// </summary>
        private static CompilerMessage[] CreateAssemblyDefinitionCompilerMessages(
            AssemblyDefinitionConsoleError[] assemblyDefinitionErrors)
        {
            CompilerMessage[] messages = new CompilerMessage[assemblyDefinitionErrors.Length];
            for (int i = 0; i < assemblyDefinitionErrors.Length; i++)
            {
                AssemblyDefinitionConsoleError error = assemblyDefinitionErrors[i];
                messages[i] = new CompilerMessage
                {
                    type = CompilerMessageType.Error,
                    message = error.Message,
                    file = error.File,
                    line = error.Line
                };
            }

            return messages;
        }
    }
}
