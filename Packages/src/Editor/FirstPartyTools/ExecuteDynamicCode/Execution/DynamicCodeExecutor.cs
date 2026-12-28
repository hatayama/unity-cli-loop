using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Bridges compilation and execution so the tool layer can stay focused on request and response shaping.
    /// </summary>
    internal sealed class DynamicCodeExecutor : IDynamicCodeExecutor
    {
        private readonly IDynamicCompilationService _compiler;
        private readonly ICompiledCommandInvoker _invoker;
        private readonly IDynamicCodeSourcePreparationService _sourcePreparationService;

        internal DynamicCodeExecutor(
            IDynamicCompilationService compiler,
            ICompiledCommandInvoker invoker,
            IDynamicCodeSourcePreparationService sourcePreparationService)
        {
            _compiler = compiler ?? throw new ArgumentNullException(nameof(compiler));
            _invoker = invoker ?? throw new ArgumentNullException(nameof(invoker));
            _sourcePreparationService = sourcePreparationService ?? throw new ArgumentNullException(nameof(sourcePreparationService));
        }

        public async Task<ExecutionResult> ExecuteCodeAsync(
            string code,
            string className = DynamicCodeConstants.DEFAULT_CLASS_NAME,
            object[] parameters = null,
            CancellationToken cancellationToken = default,
            bool compileOnly = false,
            bool undoable = false)
        {
            string correlationId = UnityCliLoopConstants.GenerateCorrelationId();
            Stopwatch totalStopwatch = Stopwatch.StartNew();
            Stopwatch sourcePreparationStopwatch = Stopwatch.StartNew();

            try
            {
                PreparedDynamicCode preparedCode = _sourcePreparationService.Prepare(
                    code,
                    DynamicCodeConstants.DEFAULT_NAMESPACE,
                    className);
                sourcePreparationStopwatch.Stop();
                Stopwatch compileTotalStopwatch = Stopwatch.StartNew();
                CompilationResult compilationResult = await CompileCodeAsync(code, className, cancellationToken).ConfigureAwait(false);
                compileTotalStopwatch.Stop();

                ExecutionResult compilationFailureResult = TryCreateCompilationFailureResult(
                    compilationResult,
                    totalStopwatch);
                if (compilationFailureResult != null)
                {
                    AppendExecutorStageTimings(
                        compilationFailureResult.Timings,
                        sourcePreparationStopwatch.Elapsed.TotalMilliseconds,
                        compileTotalStopwatch.Elapsed.TotalMilliseconds);
                    return compilationFailureResult;
                }

                if (compileOnly)
                {
                    ExecutionResult compileOnlyResult = CreateCompileOnlySuccessResult(compilationResult, totalStopwatch.Elapsed);
                    AppendExecutorStageTimings(
                        compileOnlyResult.Timings,
                        sourcePreparationStopwatch.Elapsed.TotalMilliseconds,
                        compileTotalStopwatch.Elapsed.TotalMilliseconds);
                    return compileOnlyResult;
                }

                ExecutionContext context = new()                {
                    CompiledAssembly = compilationResult.CompiledAssembly,
                    Parameters = BuildExecutionParameters(parameters, preparedCode.HoistedLiteralBindings),
                    Undoable = undoable,
                    CancellationToken = cancellationToken
                };

                Stopwatch executionStopwatch = Stopwatch.StartNew();
                ExecutionResult executionResult = await _invoker.ExecuteAsync(context).ConfigureAwait(false);
                executionStopwatch.Stop();

                executionResult.ExecutionTime = totalStopwatch.Elapsed;
                executionResult.AutoInjectedNamespaces = compilationResult.AutoInjectedNamespaces;
                executionResult.Timings = MergeTimings(
                    compilationResult.Timings,
                    executionResult.Timings,
                    $"[Perf] Execution: {executionStopwatch.Elapsed.TotalMilliseconds:F1}ms");
                AppendExecutorStageTimings(
                    executionResult.Timings,
                    sourcePreparationStopwatch.Elapsed.TotalMilliseconds,
                    compileTotalStopwatch.Elapsed.TotalMilliseconds);
                AppendCompilationAdvisories(executionResult.Logs, compilationResult.AdvisoryLogs);

                return executionResult;
            }
            catch (OperationCanceledException)
            {
                return CreateCancelledResult(totalStopwatch.Elapsed);
            }
            catch (Exception ex)
            {
                ExecutionResult failureResult = CreateUnexpectedErrorResult(ex, totalStopwatch.Elapsed);
                LogUnexpectedExecutionException(ex, correlationId, totalStopwatch.ElapsedMilliseconds);
                return failureResult;
            }
        }

        public void Dispose()
        {
            if (_compiler is IDisposable disposableCompiler)
            {
                disposableCompiler.Dispose();
            }
        }

        private async Task<CompilationResult> CompileCodeAsync(
            string code,
            string className,
            CancellationToken ct)
        {
            CompilationRequest request = new()            {
                Code = code,
                ClassName = className,
                Namespace = DynamicCodeConstants.DEFAULT_NAMESPACE,
                AdditionalReferences = CollectIntroducedTypeReferences()
            };

            return await _compiler.CompileAsync(request, ct).ConfigureAwait(false);
        }

        // Why the paths go on the request rather than into the reference set builder: the
        // compilation cache keys on the request's additional references, so a result compiled
        // against one generation of introduced types is not reused after that generation is gone.
        private static List<string> CollectIntroducedTypeReferences()
        {
            IReadOnlyList<string> paths =
                HotReloadIntroducedTypeCoordination.DescribeActiveArtifactReferencePaths?.Invoke();
            return paths == null ? new List<string>() : new List<string>(paths);
        }

        private ExecutionResult TryCreateCompilationFailureResult(
            CompilationResult compilationResult,
            Stopwatch totalStopwatch)
        {
            if (!compilationResult.Success)
            {
                return CreateCompilationFailureResult(
                    "Compilation error occurred",
                    totalStopwatch.Elapsed,
                    compilationResult);
            }

            return null;
        }

        private static ExecutionResult CreateCompileOnlySuccessResult(
            CompilationResult compilationResult,
            TimeSpan executionTime)
        {
            return new ExecutionResult
            {
                Success = true,
                Result = null,
                ExecutionTime = executionTime,
                Logs = MergeCompilationLogs(
                    new List<string> { "Code compiled successfully (no execution)" },
                    compilationResult.AdvisoryLogs),
                AutoInjectedNamespaces = compilationResult.AutoInjectedNamespaces,
                Timings = CloneTimings(compilationResult.Timings)
            };
        }

        private static ExecutionResult CreateCancelledResult(TimeSpan executionTime)
        {
            return new ExecutionResult
            {
                Success = false,
                ErrorMessage = UnityCliLoopConstants.ERROR_MESSAGE_EXECUTION_CANCELLED,
                Logs = new List<string> { "Execution cancelled" },
                ExecutionTime = executionTime,
                Timings = new List<string>()
            };
        }

        private static ExecutionResult CreateCompilationFailureResult(
            string message,
            TimeSpan executionTime,
            CompilationResult compilationResult)
        {
            return new ExecutionResult
            {
                Success = false,
                ErrorMessage = message,
                Logs = MergeCompilationLogs(new List<string>(), compilationResult.AdvisoryLogs),
                ExecutionTime = executionTime,
                CompilationErrors = compilationResult.Errors,
                UpdatedCode = compilationResult.UpdatedCode,
                AmbiguousTypeCandidates = compilationResult.AmbiguousTypeCandidates,
                AutoInjectedNamespaces = compilationResult.AutoInjectedNamespaces,
                Timings = CloneTimings(compilationResult.Timings)
            };
        }

        private static ExecutionResult CreateUnexpectedErrorResult(
            Exception ex,
            TimeSpan executionTime)
        {
            return new ExecutionResult
            {
                Success = false,
                ErrorMessage = "An unexpected error occurred during execution",
                Exception = ex,
                Logs = new List<string> { ex.ToString() },
                ExecutionTime = executionTime,
                Timings = new List<string>()
            };
        }

        private static List<string> MergeCompilationLogs(
            List<string> logs,
            List<string> advisoryLogs)
        {
            List<string> mergedLogs = logs ?? new List<string>();
            AppendCompilationAdvisories(mergedLogs, advisoryLogs);
            return mergedLogs;
        }

        private static void AppendCompilationAdvisories(
            List<string> destination,
            List<string> advisoryLogs)
        {
            if (destination == null || advisoryLogs == null || advisoryLogs.Count == 0)
            {
                return;
            }

            destination.AddRange(advisoryLogs);
        }

        private static Dictionary<string, object> BuildExecutionParameters(
            object[] parameters,
            IReadOnlyCollection<HoistedLiteralBinding> hoistedLiteralBindings)
        {
            Dictionary<string, object> executionParameters = new();

            if (hoistedLiteralBindings != null)
            {
                foreach (HoistedLiteralBinding binding in hoistedLiteralBindings)
                {
                    executionParameters[binding.ParameterName] = binding.Value;
                }
            }

            if (parameters != null)
            {
                for (int i = 0; i < parameters.Length; i++)
                {
                    executionParameters[$"param{i}"] = parameters[i];
                }
            }

            return executionParameters;
        }

        private static List<string> MergeTimings(
            List<string> compilationTimings,
            List<string> executionTimings,
            string executionEntry)
        {
            List<string> mergedTimings = new();
            if (compilationTimings != null)
            {
                mergedTimings.AddRange(compilationTimings);
            }

            if (executionTimings != null)
            {
                mergedTimings.AddRange(executionTimings);
            }

            mergedTimings.Add(executionEntry);
            return mergedTimings;
        }

        private static void AppendExecutorStageTimings(
            List<string> timings,
            double sourcePreparationMilliseconds,
            double compileTotalMilliseconds)
        {
            if (timings == null)
            {
                return;
            }

            timings.Add($"[Perf] SourcePrepare: {sourcePreparationMilliseconds:F1}ms");
            timings.Add($"[Perf] CompileTotal: {compileTotalMilliseconds:F1}ms");
        }

        private static List<string> CloneTimings(List<string> timings)
        {
            return timings != null ? new List<string>(timings) : new List<string>();
        }

        private static void LogUnexpectedExecutionException(
            Exception ex,
            string correlationId,
            long executionTimeMilliseconds)
        {
            VibeLogger.LogError(
                "execute_code_exception",
                "Unexpected error during code execution",
                new
                {
                    exception_type = ex.GetType().Name,
                    execution_time_ms = executionTimeMilliseconds
                },
                correlationId,
                "Dynamic Code Execution Error",
                "Investigating Unexpected Exception");
        }
    }
}
