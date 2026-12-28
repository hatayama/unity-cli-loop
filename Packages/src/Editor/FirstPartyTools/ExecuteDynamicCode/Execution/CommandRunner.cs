using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Runs the prepared wrapper entry point while keeping Undo and cancellation handling consistent.
    /// </summary>
    public class CommandRunner : ICompiledCommandInvoker
    {
        private static readonly TimeSpan CancelledCommandGracePeriod = TimeSpan.FromMilliseconds(500);

        private readonly CompiledCommandEntryPointResolver _entryPointResolver;
        private readonly CommandRunnerUndoHooks _undoHooks;
        private readonly CommandRunnerExecutionSlot _executionSlot = new();

        public bool IsRunning => _executionSlot.IsRunning;

        public CommandRunner()
            : this(DynamicCodeServices.CommandEntryPointResolver, null)
        {
        }

        internal CommandRunner(
            CompiledCommandEntryPointResolver entryPointResolver,
            CommandRunnerUndoHooks undoHooks = null)
        {
            _entryPointResolver = entryPointResolver;
            _undoHooks = undoHooks;
        }

        private static void LogExecutionError(Exception ex, string correlationId)
        {
            VibeLogger.LogError(
                "command_execution_error",
                "Command execution failed with exception",
                new { 
                    error = ex.Message,
                    stackTrace = ex.StackTrace
                },
                correlationId,
                "Unexpected execution error occurred",
                "Investigate execution failures and improve error handling"
            );
        }

        private CancellationTokenSource CreateCombinedCancellationTokenSource(
            ExecutionContext context,
            CancellationTokenSource executionCancellationTokenSource)
        {
            return CancellationTokenSource.CreateLinkedTokenSource(
                executionCancellationTokenSource.Token,
                context.CancellationToken
            );
        }

        public async Task<ExecutionResult> ExecuteAsync(ExecutionContext context)
        {
            string correlationId = UnityCliLoopConstants.GenerateCorrelationId();
            // Why switch first: callers often resume off-thread via ConfigureAwait(false), but
            // BeginUndoGroup / EndExecution use Unity Undo APIs that require the main thread.
            try
            {
                await MainThreadSwitcher.SwitchToMainThread(context.CancellationToken);
            }
            catch (OperationCanceledException)
            {
                // Why catch here: a pre-cancelled token throws before TryBeginExecution,
                // and callers expect a cancelled ExecutionResult rather than a leaked OCE.
                return CreateCancelledResult();
            }

            if (context.Undoable && EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return CreateUndoableInPlayModeResult();
            }

            if (context.Undoable)
            {
                // Why increment first: the open group can still hold the user's last edit, and a failed
                // command takes back its whole group.
                Undo.IncrementCurrentGroup();
            }

            if (!TryBeginExecution(out int undoGroup, out CancellationTokenSource executionCancellationTokenSource))
            {
                return CreateErrorResult(UnityCliLoopConstants.ERROR_MESSAGE_EXECUTION_IN_PROGRESS);
            }

            try
            {
                using ISceneChangeWatch sceneChanges = context.Undoable
                    ? UndoableSceneChanges.Begin(undoGroup)
                    : SceneLeftovers.Begin();
                using CancellationTokenSource combinedCts = CreateCombinedCancellationTokenSource(
                    context,
                    executionCancellationTokenSource);
                (ExecutionResult result, CommandOutcome outcome) = await ExecuteToOutcomeAsync(
                    context,
                    combinedCts.Token,
                    correlationId).ConfigureAwait(false);
                await MainThreadSwitcher.SwitchToMainThread();
                result.SceneChanges = sceneChanges.End(outcome);
                return result;
            }
            finally
            {
                EndExecution(undoGroup);
            }
        }

        private async Task<(ExecutionResult Result, CommandOutcome Outcome)> ExecuteToOutcomeAsync(
            ExecutionContext context,
            CancellationToken cancellationToken,
            string correlationId)
        {
            try
            {
                ExecutionResult result = await ExecuteInternalAsync(context, cancellationToken).ConfigureAwait(false);
                return (result, result.Success ? CommandOutcome.Succeeded : CommandOutcome.Failed);
            }
            catch (AbandonedCommandException ex)
            {
                // Why wait: a command that looks at its token still needs a moment to stop, and what it
                // cleans up on the way must not land in scenes that are already put back.
                if (context.Undoable)
                {
                    await Task.WhenAny(ex.Command, Task.Delay(CancelledCommandGracePeriod)).ConfigureAwait(false);
                }

                CommandOutcome outcome = ex.Command.IsCompleted
                    ? CommandOutcome.Failed
                    : CommandOutcome.CancelledButRunning;
                return (CapturePartialResults(CreateCancelledResult()), outcome);
            }
            catch (OperationCanceledException)
            {
                return (CapturePartialResults(CreateCancelledResult()), CommandOutcome.Failed);
            }
            catch (Exception ex)
            {
                LogExecutionError(ex, correlationId);
                ExecutionResult result = CreateErrorResult(
                    ex.Message,
                    new List<string> { $"Exception: {ex.Message}" });
                return (CapturePartialResults(result), CommandOutcome.Failed);
            }
        }

        private bool TryBeginExecution(
            out int undoGroup,
            out CancellationTokenSource executionCancellationTokenSource)
        {
            return _executionSlot.TryBegin(BeginUndoGroup, out undoGroup, out executionCancellationTokenSource);
        }

        private void EndExecution(int undoGroup)
        {
            _executionSlot.End(undoGroup, FinishUndoGroup);
        }

        private int BeginUndoGroup()
        {
            if (_undoHooks != null)
            {
                UnityEngine.Debug.Assert(_undoHooks.GetCurrentGroup != null, "GetCurrentGroup must be set");
                return _undoHooks.GetCurrentGroup();
            }

            // Why no SetCurrentGroupName: naming the group appends an empty history entry for every
            // read-only command and opens a PropertyUndoManager recording that outlives the command.
            return Undo.GetCurrentGroup();
        }

        private void FinishUndoGroup(int undoGroup)
        {
            if (_undoHooks != null)
            {
                UnityEngine.Debug.Assert(
                    _undoHooks.CollapseUndoOperations != null,
                    "CollapseUndoOperations must be set");
                UnityEngine.Debug.Assert(
                    _undoHooks.IncrementCurrentGroup != null,
                    "IncrementCurrentGroup must be set");
                _undoHooks.CollapseUndoOperations(undoGroup);
                _undoHooks.IncrementCurrentGroup();
                return;
            }

            Undo.CollapseUndoOperations(undoGroup);
            // Why increment: recordings made during the command leave the PropertyUndoManager in a
            // "has recordings" state that CollapseUndoOperations does not clear;
            // DrivenRectTransformTracker then records RectTransforms during later layout rebuilds and
            // dirties scenes the command never touched (issue #2626). IncrementCurrentGroup closes
            // the group and clears that state.
            Undo.IncrementCurrentGroup();
        }

        private static ExecutionResult CreateErrorResult(string errorMessage, List<string> logs = null)
        {
            return new ExecutionResult
            {
                Success = false,
                ErrorMessage = errorMessage,
                ExecutionTime = TimeSpan.Zero,
                Logs = logs ?? new List<string>()
            };
        }

        private static ExecutionResult CreateCancelledResult()
        {
            return CreateErrorResult(
                UnityCliLoopConstants.ERROR_MESSAGE_EXECUTION_CANCELLED,
                new List<string> { "Execution cancelled" });
        }

        private static ExecutionResult CreateUndoableInPlayModeResult()
        {
            ExecutionResult result = CreateErrorResult(
                "--undoable works in Edit Mode only, and Play Mode is running. The snippet was not run.");
            result.NextActions = new List<string>
            {
                "Leave out --undoable: scene changes made in Play Mode go away when it stops",
                "Or stop Play Mode first with `uloop control-play-mode --action Stop`"
            };
            return result;
        }

        // Must run on the main thread: the conversion reads Unity objects and runs the snippet's lazy queries.
        private static ExecutionResult CreateSuccessResult(object returnedValue, List<string> logs = null)
        {
            SnippetResultValue result = SnippetResultConverter.Convert(returnedValue);
            return new ExecutionResult
            {
                Success = true,
                Result = result.Value,
                ResultOmitted = result.Omitted,
                ExecutionTime = TimeSpan.Zero, // Will be set by the caller
                Logs = logs ?? new List<string> { "Execution completed successfully" }
            };
        }

        private static ExecutionResult CapturePartialResults(ExecutionResult result)
        {
            UnityEngine.Debug.Assert(result != null, "result must not be null");
            result.PartialResults = UloopDynamicCodePartialResults.Snapshot();
            return result;
        }

        private static object CreateInstance(Type targetType)
        {
            return Activator.CreateInstance(targetType);
        }

        private static object InvokeExecuteMethod(
            MethodInfo executeMethod,
            object instance,
            Dictionary<string, object> parameters,
            CancellationToken cancellationToken)
        {
            object[] callArgs = BuildSupportedArguments(executeMethod, parameters, cancellationToken);
            return executeMethod.Invoke(instance, callArgs);
        }

        private ExecutionResult ExecuteInternal(ExecutionContext context, CancellationToken cancellationToken)
        {
            UloopDynamicCodePartialResults.OpenExecutionScope();
            if (context.CompiledAssembly == null)
            {
                return CapturePartialResults(
                    CreateErrorResult(UnityCliLoopConstants.ERROR_MESSAGE_NO_COMPILED_ASSEMBLY));
            }

            try
            {
                // Find executable type from assembly (sync only)
                (Type targetType, MethodInfo executeMethod) = _entryPointResolver.TryFindExecuteMethod(
                    context.CompiledAssembly);
                
                if (targetType == null || executeMethod == null)
                {
                    ExecutionResult result = CreateErrorResult(
                        UnityCliLoopConstants.ERROR_MESSAGE_NO_EXECUTE_METHOD,
                        new List<string> { "Assembly types checked but no Execute method found" });
                    result.NextActions = new List<string>(
                        UnityCliLoopConstants.DYNAMIC_CODE_NO_EXECUTE_METHOD_NEXT_ACTIONS);
                    return CapturePartialResults(result);
                }

                // Create instance
                object instance = CreateInstance(targetType);
                if (instance == null)
                {
                    return CapturePartialResults(
                        CreateErrorResult(UnityCliLoopConstants.ERROR_MESSAGE_FAILED_TO_CREATE_INSTANCE));
                }

                // Check cancellation
                    cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    // Execute method
                    object executionResult = InvokeExecuteMethod(
                        executeMethod,
                        instance,
                        context.Parameters,
                        cancellationToken);
                    
                    return CapturePartialResults(CreateSuccessResult(executionResult));
                }
                catch (NotSupportedException ex)
                {
                    return CapturePartialResults(
                        CreateErrorResult(
                            UnityCliLoopConstants.ERROR_MESSAGE_UNSUPPORTED_SIGNATURE,
                            new List<string> { ex.Message }));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (TargetInvocationException ex)
            {
                // Retrieve actual exception
                Exception innerException = ex.InnerException ?? ex;
                if (innerException is OperationCanceledException)
                {
                    throw innerException;
                }
                
                return CapturePartialResults(
                    CreateErrorResult(
                        innerException.Message,
                        new List<string>
                        {
                            $"Target invocation exception: {innerException.Message}",
                            $"Stack trace: {innerException.StackTrace}"
                        }));
            }
            catch (Exception ex)
            {
                return CapturePartialResults(
                    CreateErrorResult(
                        ex.Message,
                        new List<string>
                        {
                            $"Execution exception: {ex.Message}",
                            $"Stack trace: {ex.StackTrace}"
                        }));
            }
        }

        private async Task<ExecutionResult> ExecuteInternalAsync(ExecutionContext context, CancellationToken cancellationToken)
        {
            UloopDynamicCodePartialResults.OpenExecutionScope();
            if (context.CompiledAssembly == null)
            {
                return CapturePartialResults(
                    CreateErrorResult(UnityCliLoopConstants.ERROR_MESSAGE_NO_COMPILED_ASSEMBLY));
            }

            try
            {
                // Prefer async ExecuteAsync; fallback to sync Execute
                (Type asyncType, MethodInfo executeAsyncMethod) = _entryPointResolver.TryFindExecuteAsyncMethod(
                    context.CompiledAssembly);
                if (asyncType != null && executeAsyncMethod != null)
                {
                    object instance = CreateInstance(asyncType);
                    if (instance == null)
                    {
                        return CapturePartialResults(
                            CreateErrorResult(UnityCliLoopConstants.ERROR_MESSAGE_FAILED_TO_CREATE_INSTANCE));
                    }

                    cancellationToken.ThrowIfCancellationRequested();

                    object[] callArgs = BuildSupportedArguments(
                        executeAsyncMethod,
                        context.Parameters,
                        cancellationToken);
                    object invoked = executeAsyncMethod.Invoke(instance, callArgs);

                    // Why the returned-awaitable walk: the wrapper is itself async, so a snippet that returns a
                    // task hands back that task as its value; awaiting it too gives the snippet's value, fault, or
                    // cancellation the same path as a task the snippet awaited itself.
                    object awaitedResult = await AwaitableHelper.AwaitReturnedAwaitablesAsync(invoked, cancellationToken)
                        .ConfigureAwait(false);
                    // Without the token: the snippet has finished, so a late cancellation must not drop its result.
                    await MainThreadSwitcher.SwitchToMainThread();
                    return CapturePartialResults(CreateSuccessResult(awaitedResult));
                }

                // Fallback to sync path if no async method found
                ExecutionResult syncResult = ExecuteInternal(context, cancellationToken);
                return syncResult;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (TargetInvocationException ex)
            {
                Exception innerException = ex.InnerException ?? ex;
                if (innerException is OperationCanceledException)
                {
                    throw innerException;
                }

                return CapturePartialResults(
                    CreateErrorResult(
                        innerException.Message,
                        new List<string>
                        {
                            $"Target invocation exception: {innerException.Message}",
                            $"Stack trace: {innerException.StackTrace}"
                        }));
            }
            catch (Exception ex)
            {
                return CapturePartialResults(
                    CreateErrorResult(
                        ex.Message,
                        new List<string>
                        {
                            $"Execution exception: {ex.Message}",
                            $"Stack trace: {ex.StackTrace}"
                        }));
            }
        }

        private static object[] BuildSupportedArguments(
            MethodInfo method,
            Dictionary<string, object> parameters,
            CancellationToken cancellationToken)
        {
            System.Reflection.ParameterInfo[] methodParameters = method.GetParameters();
            if (methodParameters.Length == 0)
            {
                return null;
            }
            if (methodParameters.Length == 2 && methodParameters[0].ParameterType == typeof(Dictionary<string, object>) && methodParameters[1].ParameterType == typeof(CancellationToken))
            {
                return new object[] { parameters, cancellationToken };
            }
            if (methodParameters.Length == 1 && methodParameters[0].ParameterType == typeof(Dictionary<string, object>))
            {
                return new object[] { parameters };
            }
            if (methodParameters.Length == 1 && methodParameters[0].ParameterType == typeof(CancellationToken))
            {
                return new object[] { cancellationToken };
            }

            throw new NotSupportedException(
                "Expected Execute/ExecuteAsync overloads with Dictionary<string,object> and/or CancellationToken");
        }
    }
}
