using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor.Compilation;

using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests compile use case orchestration around delayed result persistence.
    /// </summary>
    [TestFixture]
    public sealed class CompileUseCaseTests
    {
        [Test]
        public async Task CompileAsync_WhenExecutionLayerStoresDelayedSuccess_DoesNotStoreResultAgain()
        {
            // Verifies the UseCase success path preserves the execution layer's single delayed-result write.
            UnityCliLoopCompileResultSessionRepository innerCompileResultSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository();
            CountingCompileResultSessionRepository compileResultSessionRepository =
                new(innerCompileResultSessionRepository);
            UnityCliLoopPendingCompileSessionRepository pendingCompileSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository();
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService =
                new(
                    UnityCliLoopEditorSessionStateTestFactory.CreateSessionFlagsRepository(),
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
            UnityCliLoopEditorSessionStateSnapshot originalSnapshot =
                UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            UnityCliLoopEditorSessionStateTestFactory.ClearAll();

            try
            {
                CompileSchema request = new()
                {
                    WaitForDomainReload = true,
                    RequestId = "compile_test_request",
                    ForceRecompile = false,
                    ReloadExternalSceneChanges = true
                };
                CompileResult executionResult = CreateSuccessfulCompileResult();
                CompileUseCase useCase = new(
                    compileSessionLifecycleService,
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
                useCase.SetCompilationExecutionForTesting((compileRequest, playModeStopWarning, reloadDiscardsState, packagesNote, ct) =>
                {
                    ct.ThrowIfCancellationRequested();
                    CompileResultSessionRecorder.RecordCompileResult(
                        compileResultSessionRepository,
                        pendingCompileSessionRepository,
                        compileRequest.RequestId,
                        compileRequest.ForceRecompile,
                        executionResult,
                        isFollowedByReload: false,
                        compileRequest.RequestId);
                    return Task.FromResult(executionResult);
                });

                CompileResponse response = await useCase.CompileAsync(request, CancellationToken.None);

                Assert.That(compileResultSessionRepository.StoreCount, Is.EqualTo(1));
                Assert.That(response.Success, Is.True);
                Assert.That(response.ProjectRoot, Is.Not.Empty);
                // Verifies no Play-stop Warning appears outside Play Mode (the only state an EditMode test can exercise).
                Assert.That(response.Warning, Is.Null);
                UnityCliLoopStoredCompileResult storedResult =
                    compileResultSessionRepository.GetCompileResult("compile_test_request");
                Assert.That(storedResult.ResultJson, Does.Contain("\"ProjectRoot\":"));
            }
            finally
            {
                originalSnapshot.Restore();
            }
        }

        /// <summary>
        /// What: the compile is told a domain reload discards state exactly when the request started
        /// with something only a reload discards — Play Mode, an enabled pause point (persisted ones
        /// included, since they are dropped and re-armed), or an active hot-reload change — so a
        /// compile with no script changes still reloads in those cases.
        /// </summary>
        [TestCase(false, 0, 0, 0, false, TestName = "{m}_NothingToDiscard")]
        [TestCase(true, 0, 0, 0, true, TestName = "{m}_PlayModeWasActive")]
        [TestCase(false, 1, 0, 0, true, TestName = "{m}_PausePointEnabled")]
        [TestCase(false, 1, 1, 0, true, TestName = "{m}_PersistedPausePointEnabled")]
        [TestCase(false, 0, 0, 1, true, TestName = "{m}_HotReloadChangeActive")]
        public async Task CompileAsync_PassesWhetherADomainReloadDiscardsStateToTheCompile(
            bool wasPlayingAtRequestStart,
            int activePausePointCount,
            int activePersistedPausePointCount,
            int activeHotReloadChangeCount,
            bool expectedReloadDiscardsState)
        {
            UnityCliLoopCompileResultSessionRepository compileResultSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository();
            UnityCliLoopPendingCompileSessionRepository pendingCompileSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository();
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService =
                new(
                    UnityCliLoopEditorSessionStateTestFactory.CreateSessionFlagsRepository(),
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
            UnityCliLoopEditorSessionStateSnapshot originalSnapshot =
                UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            UnityCliLoopEditorSessionStateTestFactory.ClearAll();

            try
            {
                CompileUseCase useCase = new(
                    compileSessionLifecycleService,
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
                useCase.SetPlayModeStopWarningInputsForTesting(
                    wasPlayingAtRequestStart,
                    activePausePointCount,
                    activePersistedPausePointCount,
                    activeHotReloadChangeCount);
                useCase.SetCompilationStateValidationForTesting(() => ValidationResult.Success());
                bool? receivedReloadDiscardsState = null;
                useCase.SetCompilationExecutionForTesting((compileRequest, playModeStopWarning, reloadDiscardsState, packagesNote, ct) =>
                {
                    receivedReloadDiscardsState = reloadDiscardsState;
                    return Task.FromResult(CreateSuccessfulCompileResult());
                });

                await useCase.CompileAsync(
                    new CompileSchema
                    {
                        WaitForDomainReload = false,
                        RequestId = "compile_reload_discards_state",
                        ForceRecompile = false,
                        ReloadExternalSceneChanges = true
                    },
                    CancellationToken.None);

                Assert.That(receivedReloadDiscardsState, Is.EqualTo(expectedReloadDiscardsState));
            }
            finally
            {
                originalSnapshot.Restore();
            }
        }

        /// <summary>
        /// Verifies a compilation-state validation failure copies ErrorCode onto CompileResponse.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenValidationFailsBecauseCompiling_SetsAlreadyInProgressErrorCode()
        {
            UnityCliLoopCompileResultSessionRepository compileResultSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository();
            UnityCliLoopPendingCompileSessionRepository pendingCompileSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository();
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService =
                new(
                    UnityCliLoopEditorSessionStateTestFactory.CreateSessionFlagsRepository(),
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
            UnityCliLoopEditorSessionStateSnapshot originalSnapshot =
                UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            UnityCliLoopEditorSessionStateTestFactory.ClearAll();

            try
            {
                CompileUseCase useCase = new(
                    compileSessionLifecycleService,
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
                useCase.SetCompilationStateValidationForTesting(() =>
                    ValidationResult.FailureWithErrorCode(
                        "Compilation is already in progress. Please wait for the current compilation to finish.",
                        CompileStateValidationErrorCodes.AlreadyInProgressErrorCodeText));
                useCase.SetCompilationExecutionForTesting((compileRequest, playModeStopWarning, reloadDiscardsState, packagesNote, ct) =>
                {
                    throw new InvalidOperationException("validation failure must not start compilation");
                });

                CompileResponse response = await useCase.CompileAsync(
                    new CompileSchema
                    {
                        WaitForDomainReload = false,
                        RequestId = "compile_validation_error_code",
                        ForceRecompile = false,
                        ReloadExternalSceneChanges = true
                    },
                    CancellationToken.None);

                Assert.That(response.Success, Is.False);
                Assert.That(
                    response.ErrorCode,
                    Is.EqualTo(CompileStateValidationErrorCodes.AlreadyInProgressErrorCodeText));
            }
            finally
            {
                originalSnapshot.Restore();
            }
        }

        /// <summary>
        /// What: a compile refused in Play Mode carries COMPILE_BLOCKED_BY_PLAY_MODE in both the answer and the
        /// stored result, because the status poll releases a stored result by that code while Unity still
        /// holds a compile.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenPlayModePreparationRefuses_ReturnsAndStoresTheBlockedByPlayModeErrorCode()
        {
            const string requestId = "compile_play_mode_refusal_code";
            UnityCliLoopCompileResultSessionRepository compileResultSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository();
            UnityCliLoopPendingCompileSessionRepository pendingCompileSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository();
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService =
                new(
                    UnityCliLoopEditorSessionStateTestFactory.CreateSessionFlagsRepository(),
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
            UnityCliLoopEditorSessionStateSnapshot originalSnapshot =
                UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            UnityCliLoopEditorSessionStateTestFactory.ClearAll();

            try
            {
                CompileUseCase useCase = new(
                    compileSessionLifecycleService,
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
                useCase.SetPlayModePreparationForTesting(() => PreparationResult.CannotProceed("refused"));
                useCase.SetCompilationExecutionForTesting((compileRequest, playModeStopWarning, reloadDiscardsState, packagesNote, ct) =>
                {
                    throw new InvalidOperationException("a refused preparation must not start compilation");
                });

                CompileResponse response = await useCase.CompileAsync(
                    new CompileSchema
                    {
                        WaitForDomainReload = true,
                        RequestId = requestId,
                        ForceRecompile = false,
                        ReloadExternalSceneChanges = true
                    },
                    CancellationToken.None);
                UnityCliLoopStoredCompileResult stored = compileResultSessionRepository.GetCompileResult(requestId);

                Assert.That(
                    response.ErrorCode,
                    Is.EqualTo(CompileLifecycleErrorCodes.CompileBlockedByPlayModeErrorCodeText));
                Assert.That(stored.HasResult, Is.True);
                Assert.That(
                    JObject.Parse(stored.ResultJson)["ErrorCode"]?.ToString(),
                    Is.EqualTo(CompileLifecycleErrorCodes.CompileBlockedByPlayModeErrorCodeText));
            }
            finally
            {
                originalSnapshot.Restore();
            }
        }

        /// <summary>
        /// What: when Play Mode preparation refuses the compile, the answer carries the command
        /// that leaves Play Mode as its next action.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenPlayModePreparationRefuses_ReturnsTheStopPlayModeNextAction()
        {
            const string refusalMessage = "refused";
            UnityCliLoopCompileResultSessionRepository compileResultSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository();
            UnityCliLoopPendingCompileSessionRepository pendingCompileSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository();
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService =
                new(
                    UnityCliLoopEditorSessionStateTestFactory.CreateSessionFlagsRepository(),
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
            UnityCliLoopEditorSessionStateSnapshot originalSnapshot =
                UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            UnityCliLoopEditorSessionStateTestFactory.ClearAll();

            try
            {
                CompileUseCase useCase = new(
                    compileSessionLifecycleService,
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
                useCase.SetPlayModePreparationForTesting(() => PreparationResult.CannotProceed(refusalMessage));
                useCase.SetCompilationExecutionForTesting((compileRequest, playModeStopWarning, reloadDiscardsState, packagesNote, ct) =>
                {
                    throw new InvalidOperationException("a refused preparation must not start compilation");
                });

                CompileResponse response = await useCase.CompileAsync(
                    new CompileSchema
                    {
                        WaitForDomainReload = false,
                        RequestId = "compile_play_mode_refusal",
                        ForceRecompile = false,
                        ReloadExternalSceneChanges = true
                    },
                    CancellationToken.None);

                Assert.That(response.Success, Is.False);
                Assert.That(response.Errors[0].Message, Is.EqualTo(refusalMessage));
                Assert.That(response.NextActions.Length, Is.EqualTo(1));
                Assert.That(
                    response.NextActions[0],
                    Is.EqualTo(CompileErrorNextActionsConstants.PlayModeStopNextAction));
            }
            finally
            {
                originalSnapshot.Restore();
            }
        }

        /// <summary>
        /// What: a validation failure after Play was active still returns and stores the Play-stop Warning.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenValidationFailsAfterPlayWasActive_SetsPlayModeStopWarningOnImmediateAndStoredResponses()
        {
            const string expectedWarning =
                "Play Mode was active when this compile was requested. The compile stops Play Mode and the domain reload discards the Play session state — re-establish your runtime state before continuing verification.";
            UnityCliLoopCompileResultSessionRepository compileResultSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository();
            UnityCliLoopPendingCompileSessionRepository pendingCompileSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository();
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService =
                new(
                    UnityCliLoopEditorSessionStateTestFactory.CreateSessionFlagsRepository(),
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
            UnityCliLoopEditorSessionStateSnapshot originalSnapshot =
                UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            UnityCliLoopEditorSessionStateTestFactory.ClearAll();

            try
            {
                CompileUseCase useCase = new(
                    compileSessionLifecycleService,
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
                useCase.SetPlayModeStopWarningInputsForTesting(
                    wasPlayingAtRequestStart: true,
                    activePausePointCount: 0,
                    activePersistedPausePointCount: 0,
                    activeHotReloadChangeCount: 0);
                useCase.SetCompilationStateValidationForTesting(() =>
                    ValidationResult.FailureWithErrorCode(
                        "Compilation is already in progress. Please wait for the current compilation to finish.",
                        CompileStateValidationErrorCodes.AlreadyInProgressErrorCodeText));
                useCase.SetCompilationExecutionForTesting((compileRequest, playModeStopWarning, reloadDiscardsState, packagesNote, ct) =>
                {
                    throw new InvalidOperationException("validation failure must not start compilation");
                });

                CompileResponse response = await useCase.CompileAsync(
                    new CompileSchema
                    {
                        WaitForDomainReload = true,
                        RequestId = "compile_validation_play_stop_warning",
                        ForceRecompile = false,
                        ReloadExternalSceneChanges = true
                    },
                    CancellationToken.None);

                UnityCliLoopStoredCompileResult storedResult =
                    compileResultSessionRepository.GetCompileResult("compile_validation_play_stop_warning");
                CompileResponse storedResponse = JsonConvert.DeserializeObject<CompileResponse>(
                    storedResult.ResultJson,
                    UnityCliLoopJsonResponseSerializerSettings.Settings);

                Assert.That(response.Warning, Is.EqualTo(expectedWarning));
                Assert.That(storedResult.HasResult, Is.True);
                Assert.That(storedResponse.Warning, Is.EqualTo(expectedWarning));
            }
            finally
            {
                originalSnapshot.Restore();
            }
        }

        /// <summary>
        /// What: a validation failure with active hot-reload changes returns and stores the drop Warning.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenValidationFailsWithActiveHotReloadChanges_SetsHotReloadDropWarningOnImmediateAndStoredResponses()
        {
            UnityCliLoopCompileResultSessionRepository compileResultSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository();
            UnityCliLoopPendingCompileSessionRepository pendingCompileSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository();
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService =
                new(
                    UnityCliLoopEditorSessionStateTestFactory.CreateSessionFlagsRepository(),
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
            UnityCliLoopEditorSessionStateSnapshot originalSnapshot =
                UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            UnityCliLoopEditorSessionStateTestFactory.ClearAll();

            try
            {
                CompileUseCase useCase = new(
                    compileSessionLifecycleService,
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
                useCase.SetPlayModeStopWarningInputsForTesting(
                    wasPlayingAtRequestStart: false,
                    activePausePointCount: 0,
                    activePersistedPausePointCount: 0,
                    activeHotReloadChangeCount: 4);
                useCase.SetCompilationStateValidationForTesting(() =>
                    ValidationResult.FailureWithErrorCode(
                        "Compilation is already in progress. Please wait for the current compilation to finish.",
                        CompileStateValidationErrorCodes.AlreadyInProgressErrorCodeText));
                useCase.SetCompilationExecutionForTesting((compileRequest, playModeStopWarning, reloadDiscardsState, packagesNote, ct) =>
                {
                    throw new InvalidOperationException("validation failure must not start compilation");
                });

                CompileResponse response = await useCase.CompileAsync(
                    new CompileSchema
                    {
                        WaitForDomainReload = true,
                        RequestId = "compile_validation_hot_reload_drop_warning",
                        ForceRecompile = false,
                        ReloadExternalSceneChanges = true
                    },
                    CancellationToken.None);

                UnityCliLoopStoredCompileResult storedResult =
                    compileResultSessionRepository.GetCompileResult("compile_validation_hot_reload_drop_warning");
                CompileResponse storedResponse = JsonConvert.DeserializeObject<CompileResponse>(
                    storedResult.ResultJson,
                    UnityCliLoopJsonResponseSerializerSettings.Settings);

                Assert.That(response.Warning, Does.Contain("4 active hot-reload change(s)"));
                Assert.That(storedResult.HasResult, Is.True);
                Assert.That(storedResponse.Warning, Does.Contain("4 active hot-reload change(s)"));
            }
            finally
            {
                originalSnapshot.Restore();
            }
        }

        /// <summary>
        /// What: a validation failure in Edit Mode with enabled pause points returns and stores the drop Warning.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenValidationFailsInEditModeWithActivePausePoints_SetsPausePointDropWarningOnImmediateAndStoredResponses()
        {
            UnityCliLoopCompileResultSessionRepository compileResultSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository();
            UnityCliLoopPendingCompileSessionRepository pendingCompileSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository();
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService =
                new(
                    UnityCliLoopEditorSessionStateTestFactory.CreateSessionFlagsRepository(),
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
            UnityCliLoopEditorSessionStateSnapshot originalSnapshot =
                UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            UnityCliLoopEditorSessionStateTestFactory.ClearAll();

            try
            {
                CompileUseCase useCase = new(
                    compileSessionLifecycleService,
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
                useCase.SetPlayModeStopWarningInputsForTesting(
                    wasPlayingAtRequestStart: false,
                    activePausePointCount: 1,
                    activePersistedPausePointCount: 0,
                    activeHotReloadChangeCount: 0);
                useCase.SetCompilationStateValidationForTesting(() =>
                    ValidationResult.FailureWithErrorCode(
                        "Compilation is already in progress. Please wait for the current compilation to finish.",
                        CompileStateValidationErrorCodes.AlreadyInProgressErrorCodeText));
                useCase.SetCompilationExecutionForTesting((compileRequest, playModeStopWarning, reloadDiscardsState, packagesNote, ct) =>
                {
                    throw new InvalidOperationException("validation failure must not start compilation");
                });

                CompileResponse response = await useCase.CompileAsync(
                    new CompileSchema
                    {
                        WaitForDomainReload = true,
                        RequestId = "compile_validation_edit_mode_pause_point_warning",
                        ForceRecompile = false,
                        ReloadExternalSceneChanges = true
                    },
                    CancellationToken.None);

                UnityCliLoopStoredCompileResult storedResult =
                    compileResultSessionRepository.GetCompileResult("compile_validation_edit_mode_pause_point_warning");
                CompileResponse storedResponse = JsonConvert.DeserializeObject<CompileResponse>(
                    storedResult.ResultJson,
                    UnityCliLoopJsonResponseSerializerSettings.Settings);

                Assert.That(response.Warning, Does.Contain("1 enabled pause point(s)"));
                Assert.That(response.Warning, Does.Not.Contain("Play Mode was active"));
                Assert.That(storedResult.HasResult, Is.True);
                Assert.That(storedResponse.Warning, Does.Contain("1 enabled pause point(s)"));
            }
            finally
            {
                originalSnapshot.Restore();
            }
        }

        /// <summary>
        /// What: a successful compile with live hot-reload changes passes the drop Warning into compilation execution.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenHotReloadChangesActive_PassesDropWarningToCompilationExecution()
        {
            UnityCliLoopCompileResultSessionRepository innerCompileResultSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository();
            CountingCompileResultSessionRepository compileResultSessionRepository =
                new(innerCompileResultSessionRepository);
            UnityCliLoopPendingCompileSessionRepository pendingCompileSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository();
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService =
                new(
                    UnityCliLoopEditorSessionStateTestFactory.CreateSessionFlagsRepository(),
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
            UnityCliLoopEditorSessionStateSnapshot originalSnapshot =
                UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            UnityCliLoopEditorSessionStateTestFactory.ClearAll();

            try
            {
                CompileSchema request = new()
                {
                    WaitForDomainReload = true,
                    RequestId = "compile_success_hot_reload_drop_warning",
                    ForceRecompile = false,
                    ReloadExternalSceneChanges = true
                };
                CompileResult executionResult = CreateSuccessfulCompileResult();
                CompileUseCase useCase = new(
                    compileSessionLifecycleService,
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
                useCase.SetPlayModeStopWarningInputsForTesting(
                    wasPlayingAtRequestStart: false,
                    activePausePointCount: 0,
                    activePersistedPausePointCount: 0,
                    activeHotReloadChangeCount: 2);
                string capturedPlayModeStopWarning = null;
                useCase.SetCompilationExecutionForTesting((compileRequest, playModeStopWarning, reloadDiscardsState, packagesNote, ct) =>
                {
                    capturedPlayModeStopWarning = playModeStopWarning;
                    ct.ThrowIfCancellationRequested();
                    CompileResultSessionRecorder.RecordCompileResult(
                        compileResultSessionRepository,
                        pendingCompileSessionRepository,
                        compileRequest.RequestId,
                        compileRequest.ForceRecompile,
                        executionResult,
                        isFollowedByReload: false,
                        compileRequest.RequestId);
                    return Task.FromResult(executionResult);
                });

                await useCase.CompileAsync(request, CancellationToken.None);

                Assert.That(capturedPlayModeStopWarning, Does.Contain("2 active hot-reload change(s)"));
            }
            finally
            {
                originalSnapshot.Restore();
            }
        }

        /// <summary>
        /// What: the production capture path reads the runtime-change port, so a compile warns
        /// about the introduced types a domain reload discards and not about patches alone.
        /// </summary>
        [Test]
        public async Task CompileAsync_WithRuntimeChangesLive_WarnsWithTheCountTheRuntimeChangePortReports()
        {
            UnityCliLoopCompileResultSessionRepository compileResultSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository();
            UnityCliLoopPendingCompileSessionRepository pendingCompileSessionRepository =
                UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository();
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService =
                new(
                    UnityCliLoopEditorSessionStateTestFactory.CreateSessionFlagsRepository(),
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
            UnityCliLoopEditorSessionStateSnapshot originalSnapshot =
                UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            UnityCliLoopEditorSessionStateTestFactory.ClearAll();
            Func<int> originalRuntimeChangeCount =
                HotReloadRuntimeChangeCoordination.GetActiveRuntimeChangeCount;
            HotReloadRuntimeChangeCoordination.GetActiveRuntimeChangeCount = () => 1;

            try
            {
                CompileUseCase useCase = new(
                    compileSessionLifecycleService,
                    compileResultSessionRepository,
                    pendingCompileSessionRepository);
                useCase.SetCompilationStateValidationForTesting(() =>
                    ValidationResult.FailureWithErrorCode(
                        "Compilation is already in progress. Please wait for the current compilation to finish.",
                        CompileStateValidationErrorCodes.AlreadyInProgressErrorCodeText));
                useCase.SetCompilationExecutionForTesting((compileRequest, playModeStopWarning, reloadDiscardsState, packagesNote, ct) =>
                {
                    throw new InvalidOperationException("validation failure must not start compilation");
                });

                CompileResponse response = await useCase.CompileAsync(
                    new CompileSchema
                    {
                        WaitForDomainReload = false,
                        RequestId = "compile_runtime_change_warning",
                        ForceRecompile = false,
                        ReloadExternalSceneChanges = true
                    },
                    CancellationToken.None);

                Assert.That(
                    response.Warning,
                    Is.Not.Null,
                    "A compile that would discard a runtime change must warn about it.");
                Assert.That(response.Warning, Does.Contain("1 active hot-reload change(s)"));
            }
            finally
            {
                HotReloadRuntimeChangeCoordination.GetActiveRuntimeChangeCount = originalRuntimeChangeCount;
                originalSnapshot.Restore();
            }
        }

        private static CompileResult CreateSuccessfulCompileResult()
        {
            CompilerMessage warning = new()
            {
                type = CompilerMessageType.Warning,
                message = "warning",
                file = "Assets/Test.cs",
                line = 15
            };
            return new CompileResult(
                success: true,
                errorCount: 0,
                warningCount: 1,
                completedAt: DateTime.Now,
                messages: new[] { warning },
                errors: Array.Empty<CompilerMessage>(),
                warnings: new[] { warning });
        }

        private sealed class CountingCompileResultSessionRepository : ICompileResultSessionRepository
        {
            private readonly ICompileResultSessionRepository _inner;

            internal CountingCompileResultSessionRepository(ICompileResultSessionRepository inner)
            {
                Assert.That(inner, Is.Not.Null);
                _inner = inner;
            }

            internal int StoreCount { get; private set; }

            public void StoreCompileResult(
                string requestId,
                bool forceRecompile,
                string resultJson,
                DateTime completedAtUtc,
                bool isFollowedByReload)
            {
                StoreCount++;
                _inner.StoreCompileResult(requestId, forceRecompile, resultJson, completedAtUtc, isFollowedByReload);
            }

            public UnityCliLoopStoredCompileResult GetCompileResult(string requestId)
            {
                return _inner.GetCompileResult(requestId);
            }

            public UnityCliLoopStoredCompileResult GetStoredCompileResult()
            {
                return _inner.GetStoredCompileResult();
            }

            public UnityCliLoopStoredCompileResult[] GetStoredCompileResults()
            {
                return _inner.GetStoredCompileResults();
            }

            public void ClearCompileResult()
            {
                _inner.ClearCompileResult();
            }

            public bool ClearExpiredCompileResult(DateTime utcNow, TimeSpan lifetime)
            {
                return _inner.ClearExpiredCompileResult(utcNow, lifetime);
            }
        }

        /// <summary>
        /// Verifies a null request faults the returned task with ArgumentNullException naming the request parameter.
        /// </summary>
        [Test]
        public void CompileAsync_WhenRequestIsNull_FaultsWithArgumentNullException()
        {
            UntouchedCompileSessionStore store = new();
            UnityCliLoopCompileSessionLifecycleService lifecycleService = new(store, store, store);
            CompileUseCase useCase = new(lifecycleService, store, store);

            Task<CompileResponse> task = useCase.CompileAsync(null, CancellationToken.None);

            Assert.That(task.IsCompleted, Is.True);
            ArgumentNullException exception =
                Assert.Throws<ArgumentNullException>(() => task.GetAwaiter().GetResult());
            Assert.That(exception.ParamName, Is.EqualTo("request"));
        }

        /// <summary>
        /// Session store that fails the test if the use case touches any session state.
        /// </summary>
        private sealed class UntouchedCompileSessionStore :
            ISessionFlagsRepository,
            ICompileResultSessionRepository,
            IPendingCompileSessionRepository
        {
            private static InvalidOperationException Touched()
            {
                return new InvalidOperationException("session state must not be touched");
            }

            public bool GetIsServerRunning() => throw Touched();
            public bool GetIsServerManuallyStopped() => throw Touched();
            public bool GetIsAfterCompile() => throw Touched();
            public bool GetIsDomainReloadInProgress() => throw Touched();
            public bool GetShowReconnectingUI() => throw Touched();
            public void SetIsAfterCompile(bool isAfterCompile) => throw Touched();
            public void SetIsDomainReloadInProgress(bool isDomainReloadInProgress) => throw Touched();
            public void SetIsReconnecting(bool isReconnecting) => throw Touched();
            public void SetShowReconnectingUI(bool showReconnectingUI) => throw Touched();
            public void SetShowPostCompileReconnectingUI(bool showPostCompileReconnectingUI) => throw Touched();
            public void SetShouldAutoScanThirdPartyToolMigration(bool shouldAutoScanThirdPartyToolMigration) => throw Touched();
            public bool ConsumeShouldAutoScanThirdPartyToolMigration() => throw Touched();
            public void MarkServerStarted() => throw Touched();
            public void MarkServerManuallyStopped() => throw Touched();
            public void ClearServerSession() => throw Touched();
            public void ClearAfterCompileFlag() => throw Touched();
            public void ClearReconnectingFlags() => throw Touched();
            public void ClearPostCompileReconnectingUI() => throw Touched();
            public void ClearDomainReloadFlag() => throw Touched();
            public void ClearDomainReloadRecoveryFlags() => throw Touched();

            public void StoreCompileResult(
                string requestId,
                bool forceRecompile,
                string resultJson,
                DateTime completedAtUtc,
                bool isFollowedByReload) => throw Touched();
            public UnityCliLoopStoredCompileResult GetCompileResult(string requestId) => throw Touched();
            public UnityCliLoopStoredCompileResult GetStoredCompileResult() => throw Touched();
            public UnityCliLoopStoredCompileResult[] GetStoredCompileResults() => throw Touched();
            public void ClearCompileResult() => throw Touched();
            public bool ClearExpiredCompileResult(DateTime utcNow, TimeSpan lifetime) => throw Touched();

            public void SetPendingCompileRequestLoadingPackages(string requestId, bool isLoadingPackages) => throw Touched();
            public void StorePendingCompileRequest(
                string requestId,
                bool forceRecompile,
                DateTime expiresAtUtc,
                bool reloadObserved) => throw Touched();
            public UnityCliLoopPendingCompileRequest[] GetPendingCompileRequests() => throw Touched();
            public bool MarkPendingCompileRequestReloadObserved() => throw Touched();
            public UnityCliLoopPendingCompileRequest GetPendingCompileRequestForRequestId(string requestId) => throw Touched();
            public void ClearPendingCompileRequest() => throw Touched();
            public bool ClearPendingCompileRequestIfMatches(string requestId) => throw Touched();
            public bool ClearExpiredPendingCompileRequest(DateTime utcNow) => throw Touched();
        }
    }
}
