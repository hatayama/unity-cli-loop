using System;
using System.Threading.Tasks;
using System.Threading;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.Runtime;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Handles temporal cohesion for compilation processing
    /// Processing sequence: 1. Play Mode preparation, 2. Compilation state validation, 3. Loading edited packages, 4. Compilation execution, 5. Result formatting
    /// Related classes: CompileTool, PlayModeCompilationPreparationService, CompilationStateValidationService, CompilationExecutionService
    /// </summary>
    public class CompileUseCase
    {
        private const int MAX_WAIT_MS = 5000;
        private const int POLL_INTERVAL_MS = 50;
        private readonly UnityCliLoopCompileSessionLifecycleService _compileSessionLifecycleService;
        private readonly ICompileResultSessionRepository _compileResultSessionRepository;
        private readonly IPendingCompileSessionRepository _pendingCompileSessionRepository;
        private Func<CompileSchema, string, bool, string, CancellationToken, Task<CompileResult>> _executeCompilationAsync;
        private Func<ValidationResult> _validateCompilationState;
        private Func<PreparationResult> _determinePreparationAction;
        private Func<(bool WasPlayingAtRequestStart, int ActivePausePointCount, int ActivePersistedPausePointCount, int ActiveHotReloadChangeCount)>
            _capturePlayModeStopWarningInputs;
        private EditedPackagesLoader _editedPackagesLoader;
        private Func<bool, bool> _resolveExternalSceneChanges;

        public CompileUseCase(
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService,
            ICompileResultSessionRepository compileResultSessionRepository,
            IPendingCompileSessionRepository pendingCompileSessionRepository)
        {
            Debug.Assert(compileSessionLifecycleService != null, "compileSessionLifecycleService must not be null");
            Debug.Assert(compileResultSessionRepository != null, "compileResultSessionRepository must not be null");
            Debug.Assert(pendingCompileSessionRepository != null, "pendingCompileSessionRepository must not be null");

            _compileSessionLifecycleService = compileSessionLifecycleService ??
                throw new ArgumentNullException(nameof(compileSessionLifecycleService));
            _compileResultSessionRepository = compileResultSessionRepository ??
                throw new ArgumentNullException(nameof(compileResultSessionRepository));
            _pendingCompileSessionRepository = pendingCompileSessionRepository ??
                throw new ArgumentNullException(nameof(pendingCompileSessionRepository));
            _executeCompilationAsync = ExecuteCompilationWithDefaultServiceAsync;
            _validateCompilationState = () => new CompilationStateValidationService().ValidateCompilationState();
            _determinePreparationAction = () => new PlayModeCompilationPreparationService().DeterminePreparationAction();
            _capturePlayModeStopWarningInputs = CaptureLivePlayModeStopWarningInputs;
            _editedPackagesLoader = new EditedPackagesLoader(
                new UnityPackageManagerPort(),
                new SessionEditedPackagesStateStore());
            _resolveExternalSceneChanges = reloadExternalSceneChanges =>
                ExternalSceneChangeTracker.ResolveForCompile(reloadExternalSceneChanges).CanProceed;
        }

        /// <summary>
        /// Replaces the package loading for tests that must not start the Package Manager.
        /// </summary>
        /// <param name="editedPackagesLoader">The loader to use.</param>
        /// <param name="resolveExternalSceneChanges">Answers, for the request's reloadExternalSceneChanges,
        /// whether the compile can go on after externally changed Scenes were handled.</param>
        internal void SetEditedPackagesLoadingForTesting(
            EditedPackagesLoader editedPackagesLoader,
            Func<bool, bool> resolveExternalSceneChanges)
        {
            _editedPackagesLoader = editedPackagesLoader ??
                throw new ArgumentNullException(nameof(editedPackagesLoader));
            _resolveExternalSceneChanges = resolveExternalSceneChanges ??
                throw new ArgumentNullException(nameof(resolveExternalSceneChanges));
        }

        /// <summary>
        /// Replaces compilation execution for tests that must not start Unity's real compilation pipeline.
        /// </summary>
        internal void SetCompilationExecutionForTesting(
            Func<CompileSchema, string, bool, string, CancellationToken, Task<CompileResult>> executeCompilationAsync)
        {
            Debug.Assert(executeCompilationAsync != null, "executeCompilationAsync must not be null");
            _executeCompilationAsync = executeCompilationAsync ??
                throw new ArgumentNullException(nameof(executeCompilationAsync));
        }

        /// <summary>
        /// Replaces compilation-state validation for tests that must not depend on the live Editor.
        /// </summary>
        internal void SetCompilationStateValidationForTesting(Func<ValidationResult> validateCompilationState)
        {
            _validateCompilationState = validateCompilationState ??
                throw new ArgumentNullException(nameof(validateCompilationState));
        }

        /// <summary>
        /// Replaces the Play Mode preparation decision so tests can exercise what compile answers
        /// when preparation refuses, without putting the Editor into Play Mode.
        /// </summary>
        internal void SetPlayModePreparationForTesting(Func<PreparationResult> determinePreparationAction)
        {
            _determinePreparationAction = determinePreparationAction ??
                throw new ArgumentNullException(nameof(determinePreparationAction));
        }

        /// <summary>
        /// Replaces Play-at-request-start capture so tests can exercise the Play-stop Warning
        /// without entering Play Mode.
        /// </summary>
        internal void SetPlayModeStopWarningInputsForTesting(
            bool wasPlayingAtRequestStart,
            int activePausePointCount,
            int activePersistedPausePointCount,
            int activeHotReloadChangeCount)
        {
            _capturePlayModeStopWarningInputs = () => (
                wasPlayingAtRequestStart,
                activePausePointCount,
                activePersistedPausePointCount,
                activeHotReloadChangeCount);
        }

        /// <summary>
        /// Executes compilation processing
        /// </summary>
        /// <param name="request">Compilation parameters</param>
        /// <param name="ct">Cancellation control token</param>
        /// <returns>Compilation result</returns>
        public async Task<CompileResponse> CompileAsync(CompileSchema request, CancellationToken ct)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            PrepareResultStorage(request);
            string correlationId = ResolveCorrelationId(request);
            LogCompileRequestReceived(request, correlationId);

            // Captured before PlayMode preparation can stop Play Mode, so the warning reflects
            // the state compile was actually requested in, not the state after this method mutates it.
            (bool WasPlayingAtRequestStart, int ActivePausePointCount, int ActivePersistedPausePointCount, int ActiveHotReloadChangeCount)
                playModeStopWarningInputs = _capturePlayModeStopWarningInputs();
            bool wasPlayingAtRequestStart = playModeStopWarningInputs.WasPlayingAtRequestStart;
            int activePausePointCountAtRequestStart = playModeStopWarningInputs.ActivePausePointCount;
            int activePersistedPausePointCountAtRequestStart =
                playModeStopWarningInputs.ActivePersistedPausePointCount;
            int activeHotReloadChangeCountAtRequestStart = playModeStopWarningInputs.ActiveHotReloadChangeCount;

            DateTime utcNow = DateTime.UtcNow;
            _compileSessionLifecycleService.ClearExpiredCompileResult(utcNow);
            _compileSessionLifecycleService.ClearExpiredPendingCompileRequest(utcNow);
            MarkPendingCompileRequestIfNeeded(request, utcNow, correlationId);

            // 1. Play Mode preparation check
            PreparationResult preparation = _determinePreparationAction();

            if (!preparation.CanProceed)
            {
                VibeLogger.LogWarning(
                    "compile_preparation_failed",
                    preparation.ErrorMessage,
                    BuildCompileLogContext(request),
                    correlationId);
                CompileResponse response = new(
                    success: false,
                    errorCount: 1,
                    warningCount: 0,
                    errors: new[] { new CompileIssue(preparation.ErrorMessage, "", 0) },
                    warnings: Array.Empty<CompileIssue>())
                {
                    // Why the code: Unity may already hold a compile until Play Mode ends, and the status
                    // poll releases this stored refusal by its code instead of waiting for that compile.
                    ErrorCode = CompileLifecycleErrorCodes.CompileBlockedByPlayModeErrorCodeText,
                    // The refusal names the Unity setting that caused it, which leaves the reader
                    // to find the command that leaves Play Mode; naming it here saves that step.
                    NextActions = new[] { CompileErrorNextActionsConstants.PlayModeStopNextAction }
                };
                CompileResponse persistedResponse =
                    StorePreControllerResponseIfNeeded(request, response, correlationId);
                return persistedResponse;
            }

            if (preparation.NeedsPlayModeStop)
            {
                VibeLogger.LogInfo(
                    "compile_playmode_stop_requested",
                    "Stopping Play Mode before compile.",
                    BuildCompileLogContext(request),
                    correlationId);
                new PlayModeCompilationPreparationService().StopPlayMode();
                bool exited = await WaitForPlayModeExitAsync(ct).ConfigureAwait(false);
                // Why switch back: the poll loop uses ConfigureAwait(false), but subsequent
                // validation and compile orchestration call Unity Editor APIs.
                await MainThreadSwitcher.SwitchToMainThread(ct);
                VibeLogger.LogInfo(
                    "compile_playmode_exit_observed",
                    exited ? "Play Mode exited before compile." : "Play Mode did not exit before compile.",
                    new
                    {
                        request_id = request.RequestId,
                        exited
                    },
                    correlationId);
                if (!exited)
                {
                    CompileResponse response = new(
                        success: false,
                        errorCount: 1,
                        warningCount: 0,
                        errors: new[] { new CompileIssue("Play Mode did not exit within 5 seconds; compilation aborted.", "", 0) },
                        warnings: Array.Empty<CompileIssue>());
                    CompileResponse persistedResponse =
                        StorePreControllerResponseIfNeeded(request, response, correlationId);
                    return persistedResponse;
                }
            }

            // Built after a successful Play stop (or when stop was unnecessary). The did-not-exit
            // path above must not carry this Warning: Play is still running, so "discarded" would be false.
            string playModeStopWarning = CompilePlayModeStopWarningBuilder.BuildWarning(
                wasPlayingAtRequestStart,
                activePausePointCountAtRequestStart,
                activePersistedPausePointCountAtRequestStart,
                activeHotReloadChangeCountAtRequestStart);
            // Why from the request-start inputs: they are what the Warning above tells the caller the
            // compile discards, so a compile that found no script change must still reload for them.
            bool reloadDiscardsState = CompileReloadDiscardState.Evaluate(
                wasPlayingAtRequestStart,
                activePausePointCountAtRequestStart,
                activeHotReloadChangeCountAtRequestStart);

            // 2. Compilation state validation
            ValidationResult validation = _validateCompilationState();

            if (!validation.IsValid)
            {
                VibeLogger.LogWarning(
                    "compile_state_validation_failed",
                    validation.ErrorMessage,
                    BuildCompileLogContext(request),
                    correlationId);
                CompileResponse response = new(
                    success: false,
                    errorCount: 1,
                    warningCount: 0,
                    errors: new[] { new CompileIssue(validation.ErrorMessage, "", 0) },
                    warnings: Array.Empty<CompileIssue>());
                response.ErrorCode = validation.ErrorCode;
                response.Warning = playModeStopWarning;
                CompileResponse persistedResponse =
                    StorePreControllerResponseIfNeeded(request, response, correlationId);
                return persistedResponse;
            }

            // 3. Loading edited packages
            EditedPackagesLoadResult packages =
                await LoadEditedPackagesAsync(request, playModeStopWarning, ct).ConfigureAwait(false);
            // The compile below calls Unity Editor APIs, which only the main thread may do.
            await MainThreadSwitcher.SwitchToMainThread(ct);
            if (!packages.CanCompile)
            {
                CompileResponse response = CompilePackageResponses.CreateNotLoaded(packages);
                LogPackagesNotLoaded(request, packages, correlationId);
                return StorePreControllerResponseIfNeeded(request, response, correlationId);
            }

            // 4. Compilation execution
            ct.ThrowIfCancellationRequested();
            CompileResult result = await _executeCompilationAsync(
                request,
                packages.Warning,
                reloadDiscardsState,
                packages.PackagesNote,
                ct).ConfigureAwait(false);
            // Why: CreateResponse may query TypeCache for missing-reference NextActions, and
            // TypeCache is a Unity Editor API that must run on the main thread.
            await MainThreadSwitcher.SwitchToMainThread(ct);

            // 5. Result formatting
            CompileResponse successResponse =
                CompileResponseFactory.CreateResponse(result, packages.Warning);
            CompilePackageResponses.AppendNote(successResponse, packages.PackagesNote);
            StampProjectRootForDelayedResponseIfNeeded(request, successResponse);
            return successResponse;
        }

        /// <summary>
        /// Makes Unity load the packages when their files were edited. Does no package work
        /// when nothing was edited, and only notes the edit for a request that does not wait.
        /// </summary>
        private async Task<EditedPackagesLoadResult> LoadEditedPackagesAsync(
            CompileSchema request,
            string playModeStopWarning,
            CancellationToken ct)
        {
            if (!CompileResultRecordingContext.CanRecord(request))
            {
                // Why not loaded: the domain reload that loading causes would drop the connection of a
                // caller that asked to be answered before a reload.
                return EditedPackagesLoadResult.ReadyToCompile(
                    _editedPackagesLoader.HasEditedPackages() ? CompilePackageResponses.NotLoadedWithoutWaitNote : null,
                    playModeStopWarning);
            }

            if (!_editedPackagesLoader.MustLoad())
            {
                return EditedPackagesLoadResult.ReadyToCompile(null, playModeStopWarning);
            }

            // Why before the load: it refreshes assets, and a refresh that finds an open Scene changed on
            // disk opens Unity's reload dialog. When the compile may not go on, the compile step stops for
            // the same reason and answers with it.
            if (!_resolveExternalSceneChanges(request.ReloadExternalSceneChanges))
            {
                return EditedPackagesLoadResult.ReadyToCompile(null, playModeStopWarning);
            }

            _pendingCompileSessionRepository.SetPendingCompileRequestLoadingPackages(request.RequestId, true);
            try
            {
                return await _editedPackagesLoader.LoadAsync(playModeStopWarning, ct).ConfigureAwait(false);
            }
            finally
            {
                // The pending request is kept in SessionState, which only the main thread may write. Why without
                // ct: a cancelled load must end the loading state too, or the CLI would keep waiting for it.
                await MainThreadSwitcher.SwitchToMainThread(CancellationToken.None);
                EndLoadingPackages(request.RequestId);
            }
        }

        private void EndLoadingPackages(string requestId)
        {
            // Why kept once a reload began: the reload is what cancelled the load, and the status report needs
            // the state afterwards to tell the caller that the project was not compiled yet.
            if (_pendingCompileSessionRepository.GetPendingCompileRequestForRequestId(requestId).ReloadObserved)
            {
                return;
            }

            _pendingCompileSessionRepository.SetPendingCompileRequestLoadingPackages(requestId, false);
        }

        private static void LogPackagesNotLoaded(
            CompileSchema request,
            EditedPackagesLoadResult packages,
            string correlationId)
        {
            VibeLogger.LogWarning(
                "compile_packages_not_loaded",
                "Unity could not load the edited packages.",
                new
                {
                    request_id = request.RequestId,
                    error_count = packages.Errors.Length
                },
                correlationId);
        }

        // Why ConfigureAwait(false) is paired with SwitchToMainThread at the call site:
        // StopPlayMode() clears isPaused before setting isPlaying=false, so by the time the
        // poll loop's TimerDelay continuation is posted the pause is already lifted. Measured
        // 2026-07-11: compile during pause self-resolved in ~5s. Off-thread resumes must still
        // switch back before Unity API work after the wait returns.
        private async Task<bool> WaitForPlayModeExitAsync(CancellationToken ct)
        {
            int waitedMs = 0;

            while (EditorApplication.isPlaying && waitedMs < MAX_WAIT_MS)
            {
                ct.ThrowIfCancellationRequested();
                await TimerDelay.Wait(POLL_INTERVAL_MS, ct).ConfigureAwait(false);
                // Why switch each poll: EditorApplication.isPlaying must be read on the main thread.
                await MainThreadSwitcher.SwitchToMainThread(ct);
                waitedMs += POLL_INTERVAL_MS;
            }

            return !EditorApplication.isPlaying;
        }

        private static void PrepareResultStorage(CompileSchema request)
        {
            Debug.Assert(request != null, "request must not be null");

            if (!request.WaitForDomainReload)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(request.RequestId) && CompileRequestIdRules.IsSafe(request.RequestId))
            {
                return;
            }

            request.RequestId = CreateRequestId();
        }

        private CompileResponse StorePreControllerResponseIfNeeded(
            CompileSchema request,
            CompileResponse response,
            string correlationId)
        {
            Debug.Assert(request != null, "request must not be null");
            Debug.Assert(response != null, "response must not be null");

            if (!CompileResultRecordingContext.CanRecord(request))
            {
                LogMissingRecordableRequestIfNeeded(request, correlationId);
                return response;
            }

            CompileResultSessionRecorder.RecordCompileResponse(
                _compileResultSessionRepository,
                _pendingCompileSessionRepository,
                request.RequestId,
                request.ForceRecompile,
                response,
                isFollowedByReload: false,
                correlationId);
            return response;
        }

        private void StampProjectRootForDelayedResponseIfNeeded(
            CompileSchema request,
            CompileResponse response)
        {
            Debug.Assert(request != null, "request must not be null");
            Debug.Assert(response != null, "response must not be null");

            if (!CompileResultRecordingContext.CanRecord(request))
            {
                return;
            }

            CompileSessionResultStore.StampProjectRoot(response);
        }

        private static void LogMissingRecordableRequestIfNeeded(
            CompileSchema request,
            string correlationId)
        {
            Debug.Assert(request != null, "request must not be null");

            if (!request.WaitForDomainReload)
            {
                return;
            }

            VibeLogger.LogWarning(
                "compile_result_not_stored",
                "Compile result was not stored because the request ID is empty.",
                null,
                correlationId);
        }

        private void MarkPendingCompileRequestIfNeeded(
            CompileSchema request,
            DateTime markedAtUtc,
            string correlationId)
        {
            Debug.Assert(request != null, "request must not be null");
            Debug.Assert(markedAtUtc.Kind == DateTimeKind.Utc, "markedAtUtc must be UTC");

            if (!request.WaitForDomainReload)
            {
                return;
            }

            Debug.Assert(!string.IsNullOrWhiteSpace(request.RequestId), "request.RequestId must not be null or whitespace");
            UnityCliLoopPendingCompileRequest[] previousPendingRequests =
                _pendingCompileSessionRepository.GetPendingCompileRequests();
            _compileSessionLifecycleService.MarkPendingCompileRequest(
                request.RequestId,
                request.ForceRecompile,
                markedAtUtc);
            VibeLogger.LogInfo(
                "compile_request_registered_for_status_polling",
                "Registered compile request for CLI status polling.",
                new
                {
                    request_id = request.RequestId,
                    force_recompile = request.ForceRecompile,
                    pending_request_replaced = false,
                    pending_request_count_before = previousPendingRequests.Length,
                    previous_request_id = previousPendingRequests.Length > 0
                        ? previousPendingRequests[0].RequestId
                        : ""
                },
                correlationId);
        }

        private static void LogCompileRequestReceived(
            CompileSchema request,
            string correlationId)
        {
            Debug.Assert(request != null, "request must not be null");

            VibeLogger.LogInfo(
                "compile_request_received",
                "Received compile request from CLI.",
                new
                {
                    request_id = request.RequestId,
                    force_recompile = request.ForceRecompile,
                    wait_for_domain_reload = request.WaitForDomainReload,
                    stop_on_external_scene_changes = !request.ReloadExternalSceneChanges,
                    is_compiling = EditorApplication.isCompiling,
                    is_updating = EditorApplication.isUpdating
                },
                correlationId);
        }

        private static (bool WasPlayingAtRequestStart, int ActivePausePointCount, int ActivePersistedPausePointCount, int ActiveHotReloadChangeCount)
            CaptureLivePlayModeStopWarningInputs()
        {
            Func<int> getter = HotReloadRuntimeChangeCoordination.GetActiveRuntimeChangeCount;
            int count = getter == null ? 0 : getter();
            return (
                EditorApplication.isPlaying,
                UloopPausePointRegistry.GetActiveCount(),
                UloopPausePointRegistry.GetActivePersistedCount(),
                count);
        }

        private static string ResolveCorrelationId(CompileSchema request)
        {
            Debug.Assert(request != null, "request must not be null");

            if (!string.IsNullOrWhiteSpace(request.RequestId))
            {
                return request.RequestId;
            }

            return VibeLogger.GenerateCorrelationId();
        }

        private static object BuildCompileLogContext(CompileSchema request)
        {
            Debug.Assert(request != null, "request must not be null");

            return new
            {
                request_id = request.RequestId,
                force_recompile = request.ForceRecompile,
                wait_for_domain_reload = request.WaitForDomainReload,
                reload_external_scene_changes = request.ReloadExternalSceneChanges
            };
        }

        private static string CreateRequestId()
        {
            long unixTimeMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string correlationId = UnityCliLoopConstants.GenerateCorrelationId();
            return $"compile_{unixTimeMilliseconds}_{correlationId}";
        }

        private Task<CompileResult> ExecuteCompilationWithDefaultServiceAsync(
            CompileSchema request,
            string playModeStopWarning,
            bool reloadDiscardsState,
            string packagesNote,
            CancellationToken ct)
        {
            Debug.Assert(request != null, "request must not be null");

            CompilationExecutionService executionService = new(
                _compileResultSessionRepository,
                _pendingCompileSessionRepository);
            return executionService.ExecuteCompilationAsync(
                request, playModeStopWarning, reloadDiscardsState, packagesNote, ct);
        }
    }
}
