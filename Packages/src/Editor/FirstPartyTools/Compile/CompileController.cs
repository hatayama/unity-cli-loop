using UnityEditor;
using UnityEditor.Compilation;
using System.Collections.Generic;
using System;
using System.Threading.Tasks;
using System.Threading;

using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A class that asynchronously executes Unity's compilation process and monitors the results.
    /// It handles starting compilation, monitoring its progress, and retrieving the results.
    /// </summary>
    public class CompileController : IDisposable
    {
        private readonly ICompileResultSessionRepository _compileResultSessionRepository;
        private readonly IPendingCompileSessionRepository _pendingCompileSessionRepository;
        private bool _isCompiling = false;
        private List<CompilerMessage> _compileMessages = new();
        private TaskCompletionSource<CompileResult> _currentCompileTask;
        private bool _isForceCompile = false;
        private bool _repeatsFailedCompile;
        private string _pendingPlayModeStopWarning;
        private bool _reloadExternalSceneChanges = true;
        private Func<bool, (bool CanProceed, string Message, string[] ScenePaths)> _resolveExternalSceneChangesForTesting;
        private CompileResultRecordingContext _resultRecordingContext = CompileResultRecordingContext.Disabled();
        private DateTime _compileStartedAtUtc = DateTime.MinValue;
        private int _assemblyFinishedCount;
        private int _consoleErrorCountAtCompileStart;
        private readonly CompileStartPendingTracker _startPendingTracker = new();
        private readonly CompileLifecycleRecoveryCoordinator _recoveryCoordinator;
        private ICompilePipelinePort _pipeline = new UnityCompilePipelinePort();

        public CompileController(
            ICompileResultSessionRepository compileResultSessionRepository,
            IPendingCompileSessionRepository pendingCompileSessionRepository)
        {
            UnityEngine.Debug.Assert(compileResultSessionRepository != null, "compileResultSessionRepository must not be null");
            UnityEngine.Debug.Assert(pendingCompileSessionRepository != null, "pendingCompileSessionRepository must not be null");

            _compileResultSessionRepository = compileResultSessionRepository ??
                throw new ArgumentNullException(nameof(compileResultSessionRepository));
            _pendingCompileSessionRepository = pendingCompileSessionRepository ??
                throw new ArgumentNullException(nameof(pendingCompileSessionRepository));
            _recoveryCoordinator = new CompileLifecycleRecoveryCoordinator(
                () => EditorApplication.isCompiling,
                IsCompileRequestCompleted,
                () => _startPendingTracker.HasCompilationStarted,
                () => _currentCompileTask,
                entries => new AssemblyDefinitionConsoleErrorValidationService().FindErrors(entries),
                // Why a lambda instead of the method group: the coordinator must read through the
                // port that is current at recovery time, not the one captured at construction.
                () => _pipeline.ReadConsoleErrorEntries(),
                () => _consoleErrorCountAtCompileStart,
                () => new AssemblyDefinitionDuplicationValidationService().ValidateNoDuplicateAsmdefNames(),
                () => _isForceCompile,
                () => _compileMessages.ToArray(),
                () => _assemblyFinishedCount,
                // Why not Time.realtimeSinceStartupAsDouble: it freezes while the Editor is paused,
                // and pause-point compiles run in that state.
                () => EditorApplication.timeSinceStartup,
                _startPendingTracker.ReportPending,
                BuildCompileControllerStateContext,
                AbortCompileWithResult,
                AbortCompile);
        }

        /// <summary>
        /// Event that occurs when compilation is complete.
        /// </summary>
        public event Action<CompileResult> OnCompileCompleted;
        
        /// <summary>
        /// Event that occurs when compilation starts.
        /// </summary>
        public event Action<string> OnCompileStarted;
        
        /// <summary>
        /// Event that occurs when assembly compilation is complete.
        /// </summary>
        public event Action<string, CompilerMessage[]> OnAssemblyCompiled;

        /// <summary>
        /// Gets whether a compilation is currently in progress.
        /// </summary>
        public bool IsCompiling => _isCompiling;
        
        /// <summary>
        /// Gets the current list of compiler messages.
        /// </summary>
        public IReadOnlyList<CompilerMessage> CompileMessages => _compileMessages.AsReadOnly();

        /// <summary>
        /// Reads, from the current Editor, whether a domain reload would discard state: Play Mode, an
        /// enabled pause point, or an active hot-reload change. Pass it as the reloadDiscardsState of
        /// <see cref="TryCompileAsync"/> when there is no state captured at request start.
        /// </summary>
        public static bool ReadLiveReloadDiscardsState()
        {
            return CompileReloadDiscardState.ReadLive();
        }

        /// <summary>
        /// Sets delayed compile result storage for the active CLI request.
        /// </summary>
        internal void SetResultRecordingContext(CompileResultRecordingContext resultRecordingContext)
        {
            _resultRecordingContext = resultRecordingContext;
        }

        /// <summary>
        /// Sets how compile handles open Scene files changed outside Unity before asset refresh.
        /// </summary>
        internal void SetExternalSceneChangePolicy(bool reloadExternalSceneChanges)
        {
            _reloadExternalSceneChanges = reloadExternalSceneChanges;
        }

        /// <summary>
        /// Replaces external Scene-change resolution so tests can exercise the early-return
        /// recording path without mutating open Scenes.
        /// </summary>
        internal void SetExternalSceneChangeResolutionForTesting(
            Func<bool, (bool CanProceed, string Message, string[] ScenePaths)> resolveExternalSceneChanges)
        {
            UnityEngine.Debug.Assert(resolveExternalSceneChanges != null, "resolveExternalSceneChanges must not be null");
            _resolveExternalSceneChangesForTesting = resolveExternalSceneChanges ??
                throw new ArgumentNullException(nameof(resolveExternalSceneChanges));
        }

        /// <summary>
        /// Replaces the Unity compile pipeline so tests can drive a compile request without
        /// refreshing assets or starting a real compilation.
        /// </summary>
        internal void SetCompilePipelineForTesting(ICompilePipelinePort pipeline)
        {
            UnityEngine.Debug.Assert(pipeline != null, "pipeline must not be null");
            ICompilePipelinePort validatedPipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
            // Why: subscribe and unsubscribe both go through the current port, so swapping it mid-compile
            // would send the unsubscribe to the new port and leave the old subscription holding this controller.
            if (_isCompiling)
            {
                throw new InvalidOperationException("The compile pipeline cannot be replaced while a compile is in flight.");
            }

            _pipeline = validatedPipeline;
        }

        private (bool CanProceed, string Message, string[] ScenePaths) ResolveExternalSceneChanges()
        {
            if (_resolveExternalSceneChangesForTesting != null)
            {
                return _resolveExternalSceneChangesForTesting(_reloadExternalSceneChanges);
            }

            return ExternalSceneChangeTracker.ResolveForCompile(_reloadExternalSceneChanges);
        }

        /// <summary>
        /// Executes compilation asynchronously.
        /// </summary>
        /// <param name="forceRecompile">Whether to force a recompile.</param>
        /// <param name="playModeStopWarning">Optional Warning to carry onto the shaped response when compile was requested during Play Mode.</param>
        /// <param name="reloadDiscardsState">True when the caller holds state that only a domain reload
        /// discards (a Play session, pause point patches, hot-reload changes), so the compile must reload
        /// even when no script changed.</param>
        /// <param name="ct">Cancellation token for the compile execution.</param>
        /// <returns>The compilation result. When no script changed since a successful compile, nothing is
        /// forced, and <paramref name="reloadDiscardsState"/> is false, a successful result returned
        /// without compiling, so the domain is not reloaded.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the task is not found during compilation.</exception>
        /// <remarks>
        /// Callers must validate editor compilation state before invoking compile execution;
        /// the production pipeline does this in CompileUseCase.
        /// </remarks>
        public async Task<CompileResult> TryCompileAsync(
            bool forceRecompile,
            string playModeStopWarning,
            bool reloadDiscardsState,
            CancellationToken ct)
        {
            if (_isCompiling)
            {
                // If compilation is already in progress, wait for the current task.
                if (_currentCompileTask != null)
                {
                    VibeLogger.LogInfo(
                        "compile_controller_wait_existing_task",
                        "Compilation is already in progress; waiting for the existing task.",
                        BuildCompileControllerStateContext(new Dictionary<string, object>
                        {
                            ["requested_force_recompile"] = forceRecompile
                        }));
                    return await _currentCompileTask.Task.ConfigureAwait(false);
                }
                throw new InvalidOperationException("Compilation is in progress, but the task could not be found.");
            }

            (bool CanProceed, string Message, string[] ScenePaths) sceneChangeResult =
                ResolveExternalSceneChanges();
            if (!sceneChangeResult.CanProceed)
            {
                VibeLogger.LogWarning(
                    "compile_external_scene_change_resolution_failed",
                    sceneChangeResult.Message,
                    new
                    {
                        reload_external_scene_changes = _reloadExternalSceneChanges,
                        scene_paths = sceneChangeResult.ScenePaths
                    });
                CompileResult result =
                    CompileResultFactory.CreateExternalSceneChangeFailureResult(sceneChangeResult);
                RecordCompileResultIfNeeded(result, playModeStopWarning, isFollowedByReload: false);
                return result;
            }

            _pendingPlayModeStopWarning = playModeStopWarning;
            _isCompiling = true;
            _compileMessages.Clear();
            _assemblyFinishedCount = 0;
            _compileStartedAtUtc = DateTime.UtcNow;
            TaskCompletionSource<CompileResult> compileTask = new();
            _currentCompileTask = compileTask;
            _isForceCompile = forceRecompile;
            // Why before Refresh: the asmdef import errors that abort a compile are logged during
            // AssetDatabase.Refresh, so the boundary must precede it to keep them in the summary.
            _consoleErrorCountAtCompileStart = _pipeline.ReadConsoleErrorEntries().Length;
            _startPendingTracker.Begin();
            bool eventsRegistered = false;
            bool compileTaskTransferred = false;

            try
            {
                // Why before Refresh: AssetDatabase.Refresh() can start a script compile itself,
                // and that compile can raise Script Updating Consent. The decline must be installed
                // and Begin set first or the modal gets through on the typical "edit then uloop compile"
                // path. Why install here and not at Editor startup: the Harmony patch costs a domain
                // reload about 150 ms, which every reload paid even when no CLI compile followed.
                _pipeline.InstallApiUpdaterConsentDecline();
                CompileApiUpdaterConsentState.BeginCliCompile();
                _pipeline.RefreshAssets();

                AssemblyDefinitionConsoleErrorResult assemblyDefinitionErrors =
                    _pipeline.FindCurrentAssemblyDefinitionErrors();
                if (assemblyDefinitionErrors.HasErrors)
                {
                    CompileResult result =
                        CompileResultFactory.CreateAssemblyDefinitionFailureResult(assemblyDefinitionErrors);
                    VibeLogger.LogWarning(
                        "compile_asset_refresh_assembly_definition_error",
                        assemblyDefinitionErrors.Message,
                        new
                        {
                            force_recompile = forceRecompile,
                            error_count = assemblyDefinitionErrors.Errors.Length
                        });
                    CompleteCompileWithoutRequest(result);
                    return result;
                }

                if (IsUpToDate(forceRecompile, reloadDiscardsState))
                {
                    // Why skip: requesting a compilation with nothing to compile still makes Unity
                    // reload the domain, and each reload makes the next one slower over an Editor session.
                    CompileResult upToDateResult = CompileResultFactory.CreateUpToDateResult(
                        LoadedPackageChangeDescriber.ReportsLoad(_resultRecordingContext.PackagesNote));
                    VibeLogger.LogInfo(
                        "compile_skipped_up_to_date",
                        upToDateResult.Message,
                        new
                        {
                            elapsed_ms = CompileElapsedMilliseconds()
                        });
                    CompleteCompileWithoutRequest(upToDateResult);
                    return upToDateResult;
                }

                _repeatsFailedCompile = RepeatsFailedCompile(forceRecompile);

                // Register events.
                _pipeline.SubscribeCompilationEvents(HandleCompileStarted, HandleCompileFinished, HandleAssemblyFinished);
                eventsRegistered = true;

                string startMessage = forceRecompile ? "Forced recompile started after asset refresh..." : "Compilation started after asset refresh...";
                OnCompileStarted?.Invoke(startMessage);

                _pipeline.RequestScriptCompilation(forceRecompile);

                _pipeline.StartWatchdog(_recoveryCoordinator, compileTask, ct);
                compileTaskTransferred = true;
                return await compileTask.Task.ConfigureAwait(false);
            }
            finally
            {
                if (!compileTaskTransferred &&
                    ReferenceEquals(_currentCompileTask, compileTask) &&
                    !compileTask.Task.IsCompleted)
                {
                    ClearUntransferredCompileState(compileTask, eventsRegistered);
                }
            }
        }

        /// <summary>
        /// Whether the compile can end without asking Unity to compile. Must be read after the asset
        /// refresh, because the refresh is what queues a compilation for changed scripts.
        /// </summary>
        private bool IsUpToDate(bool forceRecompile, bool reloadDiscardsState)
        {
            if (forceRecompile || reloadDiscardsState)
            {
                return false;
            }

            return !_pipeline.IsScriptCompilationPending() && !_pipeline.DidLastScriptCompilationFail();
        }

        /// <summary>
        /// Whether the compile can only report the errors of the one before it again. Must be read after the asset
        /// refresh, for the same reason as <see cref="IsUpToDate"/>.
        /// </summary>
        private bool RepeatsFailedCompile(bool forceRecompile)
        {
            if (forceRecompile || _pipeline.IsScriptCompilationPending() || !_pipeline.DidLastScriptCompilationFail())
            {
                return false;
            }

            // Why not after a package load: it compiled the changed scripts itself, so scripts did change for the caller.
            return !LoadedPackageChangeDescriber.ReportsLoad(_resultRecordingContext.PackagesNote);
        }

        private bool IsCompileRequestCompleted()
        {
            return _currentCompileTask == null || _currentCompileTask.Task.IsCompleted;
        }

        private Dictionary<string, object> BuildCompileControllerStateContext(
            Dictionary<string, object> extraContext)
        {
            Dictionary<string, object> context = new()
            {
                ["force_recompile"] = _isForceCompile,
                ["controller_compiling"] = _isCompiling,
                ["current_task_present"] = _currentCompileTask != null,
                ["current_task_completed"] = _currentCompileTask != null && _currentCompileTask.Task.IsCompleted,
                ["message_count"] = _compileMessages != null ? _compileMessages.Count : 0,
                ["editor_compiling"] = EditorApplication.isCompiling,
                ["editor_updating"] = EditorApplication.isUpdating,
                ["editor_playing"] = EditorApplication.isPlaying,
                ["editor_paused"] = EditorApplication.isPaused,
                ["reload_external_scene_changes"] = _reloadExternalSceneChanges
            };
            if (extraContext == null)
            {
                return context;
            }

            foreach (KeyValuePair<string, object> entry in extraContext)
            {
                context[entry.Key] = entry.Value;
            }

            return context;
        }

        /// <summary>
        /// Completes an active compile request with a prepared failure result before Unity reports compilationFinished.
        /// </summary>
        private void AbortCompileWithResult(CompileResult result)
        {
            if (_currentCompileTask == null || _currentCompileTask.Task.IsCompleted)
            {
                return;
            }

            VibeLogger.LogWarning(
                "compile_aborted",
                result.Message,
                BuildCompileControllerStateContext(new Dictionary<string, object>
                {
                    ["success"] = result.Success,
                    ["error_count"] = result.ErrorCount,
                    ["warning_count"] = result.WarningCount,
                    ["is_indeterminate"] = result.IsIndeterminate
                }));

            CompleteCompileRequest(result, unregisterEvents: true, isFollowedByReload: false);
        }

        /// <summary>
        /// Completes a compile request that stopped before RequestScriptCompilation was called.
        /// </summary>
        private void CompleteCompileWithoutRequest(CompileResult result)
        {
            CompleteCompileRequest(result, unregisterEvents: false, isFollowedByReload: false);
        }

        private void AbortCompile(string reason)
        {
            if (_currentCompileTask == null || _currentCompileTask.Task.IsCompleted)
            {
                return;
            }

            VibeLogger.LogWarning(
                "compile_aborted",
                reason,
                BuildCompileControllerStateContext(new Dictionary<string, object>
                {
                    ["reason"] = reason
                }));

            CompileResult result = new(
                success: false,
                errorCount: 0,
                warningCount: 0,
                completedAt: DateTime.Now,
                messages: new CompilerMessage[0],
                errors: new CompilerMessage[0],
                warnings: new CompilerMessage[0],
                isIndeterminate: true,
                message: reason
            );

            CompleteCompileRequest(result, unregisterEvents: true, isFollowedByReload: false);
        }

        /// <summary>
        /// Completes the active compile task while guaranteeing controller state cleanup.
        /// </summary>
        private void CompleteCompileRequest(CompileResult result, bool unregisterEvents, bool isFollowedByReload)
        {
            UnityEngine.Debug.Assert(result != null, "result must not be null");

            CompileResult resultToComplete = CompileApiUpdaterConsentState.AttachDeclined(result);
            TaskCompletionSource<CompileResult> task = _currentCompileTask;
            // Completion subscribers are outside this controller, so state cleanup cannot depend on them returning.
            try
            {
                RecordCompileResultIfNeeded(resultToComplete, _pendingPlayModeStopWarning, isFollowedByReload);

                if (unregisterEvents)
                {
                    UnregisterCompilationEvents();
                }

                _isCompiling = false;
                _isForceCompile = false;
                OnCompileCompleted?.Invoke(resultToComplete);
            }
            finally
            {
                if (ReferenceEquals(_currentCompileTask, task))
                {
                    _currentCompileTask = null;
                    _isCompiling = false;
                    _isForceCompile = false;
                    _resultRecordingContext = CompileResultRecordingContext.Disabled();
                    _compileStartedAtUtc = DateTime.MinValue;
                    _pendingPlayModeStopWarning = null;
                    _startPendingTracker.End();
                    CompileApiUpdaterConsentState.EndCliCompile();
                }

                task?.TrySetResult(resultToComplete);
            }
        }

        private void ClearUntransferredCompileState(
            TaskCompletionSource<CompileResult> compileTask,
            bool eventsRegistered)
        {
            if (eventsRegistered)
            {
                UnregisterCompilationEvents();
            }

            _currentCompileTask = null;
            _isCompiling = false;
            _isForceCompile = false;
            _resultRecordingContext = CompileResultRecordingContext.Disabled();
            _compileStartedAtUtc = DateTime.MinValue;
            _pendingPlayModeStopWarning = null;
            _startPendingTracker.End();
            CompileApiUpdaterConsentState.EndCliCompile();
            compileTask.TrySetCanceled();
        }

        /// <summary>
        /// Completes an in-flight compile for tests without invoking Unity's compilation pipeline.
        /// </summary>
        internal void CompleteCompileRequestForTesting(CompileResult result)
        {
            UnityEngine.Debug.Assert(result != null, "result must not be null");
            _currentCompileTask = new TaskCompletionSource<CompileResult>();
            CompleteCompileRequest(result, unregisterEvents: false, isFollowedByReload: false);
        }

        /// <summary>
        /// Runs the request-before-transfer cleanup path for tests.
        /// </summary>
        internal void ClearUntransferredCompileStateForTesting()
        {
            TaskCompletionSource<CompileResult> compileTask = new();
            _currentCompileTask = compileTask;
            ClearUntransferredCompileState(compileTask, eventsRegistered: false);
        }

        private void RecordCompileResultIfNeeded(
            CompileResult result,
            string playModeStopWarning,
            bool isFollowedByReload)
        {
            UnityEngine.Debug.Assert(result != null, "result must not be null");

            if (!_resultRecordingContext.Enabled)
            {
                return;
            }

            CompileResultSessionRecorder.RecordCompileResult(
                _compileResultSessionRepository,
                _pendingCompileSessionRepository,
                _resultRecordingContext.RequestId,
                _resultRecordingContext.ForceRecompile,
                result,
                isFollowedByReload,
                _resultRecordingContext.RequestId,
                playModeStopWarning,
                _resultRecordingContext.PackagesNote);
        }

        /// <summary>
        /// Removes Unity compilation callbacks for the current compile request.
        /// </summary>
        private void UnregisterCompilationEvents()
        {
            _pipeline.UnsubscribeCompilationEvents(HandleCompileStarted, HandleCompileFinished, HandleAssemblyFinished);
        }

        /// <summary>
        /// Handler for when Unity actually begins compiling. Until this fires, isCompiling alone only
        /// means the request was accepted, and the watchdog counts the request as pending.
        /// </summary>
        private void HandleCompileStarted(object context)
        {
            _startPendingTracker.MarkStarted();
            VibeLogger.LogInfo(
                "compile_start_callback_received",
                "Unity compilationStarted callback was received.",
                new
                {
                    elapsed_ms = CompileElapsedMilliseconds()
                });
        }

        /// <summary>
        /// Clears the compiler messages.
        /// </summary>
        public void ClearMessages()
        {
            _compileMessages.Clear();
        }

        /// <summary>
        /// Handler for when compilation is complete.
        /// </summary>
        /// <param name="context">The compilation context.</param>
        private void HandleCompileFinished(object context)
        {
            bool canMissWarnings = _isForceCompile && !TryCollectEveryMessage(context);
            CompileResult result =
                CompileResultFactory.CreateCompileResult(_compileMessages.ToArray(), canMissWarnings, _repeatsFailedCompile);
            LogCompileFinishCallbackReceived(result);
            // Why only without errors: Unity reloads the domain after a compile it ran, even one with nothing
            // to compile, unless the compile has errors.
            CompleteCompileRequest(result, unregisterEvents: true, isFollowedByReload: result.ErrorCount == 0);
        }

        /// <summary>
        /// Replaces the messages collected from the assembly callbacks with every message of the finished
        /// compilation. Returns false and keeps the collected ones when Unity does not expose them.
        /// Why a forced recompile needs this: it compiles every assembly, but Unity raises no callback for one
        /// whose output did not change, so the warnings of nearly the whole project would be missing.
        /// </summary>
        private bool TryCollectEveryMessage(object compilationContext)
        {
            CompilerMessage[] messages = _pipeline.ReadFinishedCompilationMessages(compilationContext);
            if (messages == null)
            {
                VibeLogger.LogWarning(
                    "compile_messages_not_exposed",
                    "Unity did not expose the messages of assemblies without an assembly-finished callback.",
                    BuildCompileControllerStateContext(null));
                return false;
            }

            _compileMessages.Clear();
            _compileMessages.AddRange(messages);
            return true;
        }

        private void LogCompileFinishCallbackReceived(CompileResult result)
        {
            UnityEngine.Debug.Assert(result != null, "result must not be null");

            string requestId = _resultRecordingContext.Enabled
                ? _resultRecordingContext.RequestId
                : "";
            VibeLogger.LogInfo(
                "compile_finish_callback_received",
                "Unity compilationFinished callback was received.",
                new
                {
                    request_id = requestId,
                    success = result.Success,
                    error_count = result.ErrorCount,
                    warning_count = result.WarningCount,
                    is_indeterminate = result.IsIndeterminate,
                    elapsed_ms = CompileElapsedMilliseconds()
                },
                requestId);
        }

        private long CompileElapsedMilliseconds()
        {
            if (_compileStartedAtUtc == DateTime.MinValue)
            {
                return 0;
            }

            return (long)(DateTime.UtcNow - _compileStartedAtUtc).TotalMilliseconds;
        }

        /// <summary>
        /// Handler for when assembly compilation is complete.
        /// </summary>
        /// <param name="asmPath">The assembly path.</param>
        /// <param name="messages">The compiler messages.</param>
        private void HandleAssemblyFinished(string asmPath, CompilerMessage[] messages)
        {
            _assemblyFinishedCount++;
            string assemblyName = System.IO.Path.GetFileName(asmPath);

            foreach (CompilerMessage message in messages)
            {
                _compileMessages.Add(message);
            }

            VibeLogger.LogInfo(
                "compile_assembly_finished_callback_received",
                "Unity assemblyCompilationFinished callback was received.",
                new
                {
                    assembly_name = assemblyName,
                    message_count = messages.Length,
                    elapsed_ms = CompileElapsedMilliseconds()
                });

            OnAssemblyCompiled?.Invoke(assemblyName, messages);
        }

        /// <summary>
        /// Cleans up resources.
        /// </summary>
        public void Cleanup()
        {
            // Unregister events just in case.
            UnregisterCompilationEvents();

            // If there is an incomplete task, cancel it.
            if (_currentCompileTask != null && !_currentCompileTask.Task.IsCompleted)
            {
                _currentCompileTask.SetCanceled();
                _currentCompileTask = null;
            }
            _isCompiling = false;
            _isForceCompile = false;
            _reloadExternalSceneChanges = true;
            _resultRecordingContext = CompileResultRecordingContext.Disabled();
            _compileStartedAtUtc = DateTime.MinValue;
            _pendingPlayModeStopWarning = null;
            _startPendingTracker.End();
            CompileApiUpdaterConsentState.EndCliCompile();
        }

        /// <summary>
        /// Releases resources.
        /// </summary>
        public void Dispose()
        {
            Cleanup();
            _compileMessages?.Clear();
            _compileMessages = null;

            // Clear all events.
            OnCompileCompleted = null;
            OnCompileStarted = null;
            OnAssemblyCompiled = null;
        }
    }
}
