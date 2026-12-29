using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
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
    /// Verifies CompileController drives the compile request through its pipeline port:
    /// event registration, completion, the wait-for-existing-task path, and cleanup.
    /// </summary>
    [TestFixture]
    public sealed class CompileControllerPipelineTests
    {
        private UnityCliLoopEditorSessionStateSnapshot _originalSnapshot;
        private Func<double> _originalPendingReader;

        [SetUp]
        public void SetUp()
        {
            _originalSnapshot = UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            _originalPendingReader = CompileStartPendingCoordination.ReadPendingSeconds;
            CompileStartPendingCoordination.ReadPendingSeconds = null;
        }

        [TearDown]
        public void TearDown()
        {
            CompileApiUpdaterConsentState.EndCliCompile();
            CompileStartPendingCoordination.ReadPendingSeconds = _originalPendingReader;
            _originalSnapshot.Restore();
        }

        /// <summary>
        /// What: while a compile request is in flight the controller publishes the pending-start reader for
        /// get-compile-status, and withdraws it once Unity reports compilationFinished.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhileRequestIsInFlight_PublishesPendingStartReaderUntilCompletion()
        {
            FakeCompilePipelinePort pipeline = new();
            using CompileController controller = CreateController(pipeline);

            Task<CompileResult> pendingCompile = controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None);

            Assert.That(CompileStartPendingCoordination.ReadPendingSeconds, Is.Not.Null);
            Assert.That(CompileStartPendingCoordination.ReadPendingSeconds(), Is.EqualTo(0d));
            pipeline.CompilationStarted(null);
            pipeline.CompilationFinished(null);
            await UncanceledAwaits.AwaitValueAsync(pendingCompile);

            Assert.That(CompileStartPendingCoordination.ReadPendingSeconds, Is.Null);
        }

        /// <summary>
        /// What: Cleanup during a pending compile withdraws the published pending-start reader.
        /// </summary>
        [Test]
        public async Task Cleanup_WhenCompileIsPending_WithdrawsPendingStartReader()
        {
            FakeCompilePipelinePort pipeline = new();
            using CompileController controller = CreateController(pipeline);
            Task<CompileResult> pendingCompile = controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None);

            controller.Cleanup();

            Assert.That(CompileStartPendingCoordination.ReadPendingSeconds, Is.Null);
            try
            {
                await pendingCompile;
                Assert.Fail("The pending compile should be canceled by Cleanup.");
            }
            catch (TaskCanceledException)
            {
            }
        }

        /// <summary>
        /// What: a normal compile refreshes assets, registers both callbacks, requests a non-clean
        /// compile, starts the watchdog, and completes with the messages the assembly callback reported.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenPipelineFinishes_ReturnsReportedMessagesAndClearsState()
        {
            FakeCompilePipelinePort pipeline = new()
            {
                CompleteOnRequest = true,
                ReportedMessages = new[] { CreateMessage(CompilerMessageType.Warning, "sample warning") }
            };
            using CompileController controller = CreateController(pipeline);
            List<string> startedMessages = new();
            List<string> compiledAssemblies = new();
            controller.OnCompileStarted += startedMessages.Add;
            controller.OnAssemblyCompiled += (assemblyName, _) => compiledAssemblies.Add(assemblyName);

            CompileResult result = await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None));

            Assert.That(result.Success, Is.True);
            Assert.That(result.WarningCount, Is.EqualTo(1));
            Assert.That(pipeline.RefreshCount, Is.EqualTo(1));
            Assert.That(pipeline.SubscribeCount, Is.EqualTo(1));
            Assert.That(pipeline.UnsubscribeCount, Is.EqualTo(1));
            Assert.That(pipeline.MismatchedUnsubscribeCount, Is.EqualTo(0));
            Assert.That(pipeline.RequestedCleanBuildCache, Is.EqualTo(new[] { false }));
            Assert.That(pipeline.WatchdogStartCount, Is.EqualTo(1));
            Assert.That(startedMessages, Is.EqualTo(new[] { "Compilation started after asset refresh..." }));
            Assert.That(compiledAssemblies, Is.EqualTo(new[] { "Sample.dll" }));
            Assert.That(controller.IsCompiling, Is.False);
            Assert.That(CompileApiUpdaterConsentState.IsCliCompileInFlight, Is.False);
        }

        /// <summary>
        /// What: a forced recompile requests a clean build cache and succeeds when nothing was reported.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenForced_RequestsCleanBuildCacheAndSucceeds()
        {
            FakeCompilePipelinePort pipeline = new() { CompleteOnRequest = true };
            using CompileController controller = CreateController(pipeline);
            List<string> startedMessages = new();
            controller.OnCompileStarted += startedMessages.Add;

            CompileResult result = await CompileForced(controller);

            Assert.That(result.Success, Is.True);
            Assert.That(result.IsIndeterminate, Is.False);
            Assert.That(result.Message, Is.Null);
            Assert.That(pipeline.RequestedCleanBuildCache, Is.EqualTo(new[] { true }));
            Assert.That(startedMessages, Is.EqualTo(new[] { "Forced recompile started after asset refresh..." }));
        }

        /// <summary>
        /// What: a forced recompile reports the error of the assembly Unity called back for once, together with
        /// the warning of an assembly Unity compiled without a callback because its output did not change.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenForced_ReportsMessagesOfAssembliesWithoutCallback()
        {
            CompilerMessage error = CreateMessage(CompilerMessageType.Error, "sample error");
            CompilerMessage warning = CreateMessage(CompilerMessageType.Warning, "sample warning");
            FakeCompilePipelinePort pipeline = new()
            {
                CompleteOnRequest = true,
                ReportedMessages = new[] { error },
                FinishedCompilationMessages = new[] { warning, error }
            };
            using CompileController controller = CreateController(pipeline);

            CompileResult result = await CompileForced(controller);

            Assert.That(result.Success, Is.False);
            Assert.That(result.Errors, Is.EqualTo(new[] { error }));
            Assert.That(result.Warnings, Is.EqualTo(new[] { warning }));
        }

        /// <summary>
        /// What: when Unity does not expose the messages of assemblies without a callback, a forced recompile
        /// keeps what the callbacks reported and says that warnings can be missing.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenForcedAndMessagesAreNotExposed_SaysWarningsCanBeMissing()
        {
            CompilerMessage warning = CreateMessage(CompilerMessageType.Warning, "sample warning");
            FakeCompilePipelinePort pipeline = new()
            {
                CompleteOnRequest = true,
                ReportedMessages = new[] { warning },
                FinishedCompilationMessages = null
            };
            using CompileController controller = CreateController(pipeline);

            CompileResult result = await CompileForced(controller);

            Assert.That(result.Success, Is.True);
            Assert.That(result.Warnings, Is.EqualTo(new[] { warning }));
            Assert.That(result.Message, Does.Contain("warnings can be missing"));
        }

        private static Task<CompileResult> CompileForced(CompileController controller)
        {
            return UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: true,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None));
        }

        /// <summary>
        /// What: Assembly Definition errors found after the refresh stop the compile before any callback
        /// is registered or compile is requested, and the controller returns to idle.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenAssemblyDefinitionErrorsExist_ReturnsFailureWithoutRequestingCompile()
        {
            // Why CompleteOnRequest: if the early return regresses, the request still finishes
            // and the assertions fail instead of the test hanging on a compile that never ends.
            FakeCompilePipelinePort pipeline = new()
            {
                CompleteOnRequest = true,
                AssemblyDefinitionErrors = new AssemblyDefinitionConsoleErrorResult(new[]
                {
                    new AssemblyDefinitionConsoleError("broken asmdef", "Assets/Broken.asmdef", 1)
                })
            };
            using CompileController controller = CreateController(pipeline);

            CompileResult result = await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None));

            Assert.That(result.Success, Is.False);
            Assert.That(pipeline.RefreshCount, Is.EqualTo(1));
            Assert.That(pipeline.SubscribeCount, Is.EqualTo(0));
            Assert.That(pipeline.RequestedCleanBuildCache, Is.Empty);
            Assert.That(pipeline.WatchdogStartCount, Is.EqualTo(0));
            Assert.That(controller.IsCompiling, Is.False);
            Assert.That(CompileApiUpdaterConsentState.IsCliCompileInFlight, Is.False);
        }

        /// <summary>
        /// What: when the asset refresh leaves no compilation pending, the last compile succeeded, and
        /// the caller has no state for a domain reload to discard, compile returns a successful result
        /// without requesting a compilation, so Unity does not reload the domain, and the controller
        /// returns to idle.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenNothingChangedSinceASuccessfulCompile_ReturnsSuccessWithoutRequestingCompile()
        {
            // Why CompleteOnRequest: if the skip regresses, the request still finishes and the
            // assertions fail instead of the test hanging on a compile that never ends.
            FakeCompilePipelinePort pipeline = new()
            {
                CompleteOnRequest = true,
                ScriptCompilationPending = false,
                LastScriptCompilationFailed = false
            };
            using CompileController controller = CreateController(pipeline);
            List<string> startedMessages = new();
            controller.OnCompileStarted += startedMessages.Add;

            CompileResult result = await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None));

            Assert.That(result.Success, Is.True);
            Assert.That(result.IsIndeterminate, Is.False);
            Assert.That(result.ErrorCount, Is.EqualTo(0));
            Assert.That(result.WarningCount, Is.EqualTo(0));
            Assert.That(result.Message, Does.Contain("domain reload"));
            Assert.That(pipeline.RefreshCount, Is.EqualTo(1));
            Assert.That(pipeline.RequestedCleanBuildCache, Is.Empty);
            Assert.That(pipeline.SubscribeCount, Is.EqualTo(0));
            Assert.That(pipeline.WatchdogStartCount, Is.EqualTo(0));
            Assert.That(startedMessages, Is.Empty);
            Assert.That(controller.IsCompiling, Is.False);
            Assert.That(CompileApiUpdaterConsentState.IsCliCompileInFlight, Is.False);
        }

        /// <summary>
        /// What: each condition that still needs Unity to compile, on its own, makes compile request a
        /// compilation: a compilation the asset refresh left pending, a last compile that failed (its
        /// errors must be reported again), a forced recompile, and caller state that only a domain
        /// reload discards (Play session, pause point patches, hot-reload changes).
        /// </summary>
        [TestCase(true, false, false, false, false, TestName = "{m}_PendingAfterRefresh")]
        [TestCase(false, true, false, false, false, TestName = "{m}_LastCompileFailed")]
        [TestCase(false, false, true, false, true, TestName = "{m}_ForcedRecompile")]
        [TestCase(false, false, false, true, false, TestName = "{m}_ReloadDiscardsState")]
        public async Task TryCompileAsync_WhenAConditionStillNeedsUnityToCompile_RequestsCompilation(
            bool pendingAfterRefresh,
            bool lastCompileFailed,
            bool forceRecompile,
            bool reloadDiscardsState,
            bool expectedCleanBuildCache)
        {
            FakeCompilePipelinePort pipeline = new()
            {
                CompleteOnRequest = true,
                ScriptCompilationPending = pendingAfterRefresh,
                LastScriptCompilationFailed = lastCompileFailed
            };
            using CompileController controller = CreateController(pipeline);

            await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: forceRecompile,
                playModeStopWarning: null,
                reloadDiscardsState: reloadDiscardsState,
                CancellationToken.None));

            Assert.That(pipeline.RequestedCleanBuildCache, Is.EqualTo(new[] { expectedCleanBuildCache }));
            Assert.That(pipeline.SubscribeCount, Is.EqualTo(1));
            Assert.That(pipeline.WatchdogStartCount, Is.EqualTo(1));
        }

        /// <summary>
        /// What: a compile that finds no changed script after a failed one reports the errors again and says that
        /// they are the same ones, also when the caller has state for a domain reload to discard.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public async Task TryCompileAsync_WhenNothingChangedSinceAFailedCompile_SaysThatTheErrorsAreTheSame(
            bool reloadDiscardsState)
        {
            FakeCompilePipelinePort pipeline = CreateFailingPipeline(scriptsChanged: false, lastCompileFailed: true);
            using CompileController controller = CreateController(pipeline);

            CompileResult result = await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: reloadDiscardsState,
                CancellationToken.None));

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorCount, Is.EqualTo(1));
            Assert.That(
                result.Message,
                Is.EqualTo("No scripts changed since Unity last compiled, so these are the same errors as then."));
        }

        /// <summary>
        /// What: a compile does not call its errors the same when a script changed, when the compile before it had
        /// none, and when the caller asked to compile everything again.
        /// </summary>
        [TestCase(true, true, false, TestName = "{m}_ScriptsChanged")]
        [TestCase(false, false, false, TestName = "{m}_LastCompileSucceeded")]
        [TestCase(false, true, true, TestName = "{m}_ForcedRecompile")]
        public async Task TryCompileAsync_WhenTheErrorsCanBeNew_DoesNotCallThemTheSame(
            bool scriptsChanged,
            bool lastCompileFailed,
            bool forceRecompile)
        {
            FakeCompilePipelinePort pipeline = CreateFailingPipeline(scriptsChanged, lastCompileFailed);
            using CompileController controller = CreateController(pipeline);

            CompileResult result = await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: forceRecompile,
                playModeStopWarning: null,
                // Why true: a compile after a successful one runs only for state that a reload discards.
                reloadDiscardsState: true,
                CancellationToken.None));

            Assert.That(result.ErrorCount, Is.EqualTo(1));
            Assert.That(result.Message, Is.Null);
        }

        /// <summary>
        /// What: a compile that succeeds after a failed one, although no script changed, says nothing about errors.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenAFailedCompileSucceedsWithoutAChange_SaysNothingAboutErrors()
        {
            FakeCompilePipelinePort pipeline = CreateFailingPipeline(scriptsChanged: false, lastCompileFailed: true);
            pipeline.ReportedMessages = new[] { CreateMessage(CompilerMessageType.Warning, "sample warning") };
            using CompileController controller = CreateController(pipeline);

            CompileResult result = await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None));

            Assert.That(result.Success, Is.True);
            Assert.That(result.Message, Is.Null);
        }

        /// <summary>
        /// What: Assembly Definition errors take precedence over the up-to-date skip, so compile reports
        /// them as a failure even when no compilation is pending.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenAssemblyDefinitionErrorsExistAndNothingIsPending_ReturnsTheFailure()
        {
            FakeCompilePipelinePort pipeline = new()
            {
                CompleteOnRequest = true,
                ScriptCompilationPending = false,
                AssemblyDefinitionErrors = new AssemblyDefinitionConsoleErrorResult(new[]
                {
                    new AssemblyDefinitionConsoleError("broken asmdef", "Assets/Broken.asmdef", 1)
                })
            };
            using CompileController controller = CreateController(pipeline);

            CompileResult result = await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None));

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorCount, Is.EqualTo(1));
            Assert.That(pipeline.RequestedCleanBuildCache, Is.Empty);
        }

        /// <summary>
        /// What: a second TryCompileAsync during an in-flight compile waits for the existing request
        /// instead of starting another one, and both callers receive the same result.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenAlreadyCompiling_WaitsForExistingRequest()
        {
            FakeCompilePipelinePort pipeline = new();
            using CompileController controller = CreateController(pipeline);

            Task<CompileResult> firstCompile = controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None);
            Task<CompileResult> secondCompile = controller.TryCompileAsync(
                forceRecompile: true,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None);

            // Why before completing: if the second call started its own compile, the first request
            // would never finish, so the check must fail before awaiting it.
            Assert.That(pipeline.RefreshCount, Is.EqualTo(1));
            Assert.That(pipeline.RequestedCleanBuildCache, Is.EqualTo(new[] { false }));
            Assert.That(controller.IsCompiling, Is.True);
            Assert.That(secondCompile.IsCompleted, Is.False);
            pipeline.CompilationFinished(null);
            CompileResult firstResult = await UncanceledAwaits.AwaitValueAsync(firstCompile);
            CompileResult secondResult = await UncanceledAwaits.AwaitValueAsync(secondCompile);

            Assert.That(secondResult, Is.SameAs(firstResult));
        }

        /// <summary>
        /// What: when requesting compile throws after callbacks were registered, the controller
        /// unregisters them, clears the in-flight state, and lets the exception reach the caller.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenRequestThrows_UnregistersCallbacksAndClearsState()
        {
            FakeCompilePipelinePort pipeline = new()
            {
                RequestException = new InvalidOperationException("request failed")
            };
            using CompileController controller = CreateController(pipeline);

            // Why not Assert.ThrowsAsync: it blocks the main thread synchronously in this NUnit version.
            try
            {
                await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                    forceRecompile: false,
                    playModeStopWarning: null,
                    reloadDiscardsState: false,
                    CancellationToken.None));
                Assert.Fail("TryCompileAsync should rethrow the request failure.");
            }
            catch (InvalidOperationException e)
            {
                Assert.That(e.Message, Is.EqualTo("request failed"));
            }

            Assert.That(pipeline.UnsubscribeCount, Is.EqualTo(1));
            Assert.That(pipeline.MismatchedUnsubscribeCount, Is.EqualTo(0));
            Assert.That(pipeline.WatchdogStartCount, Is.EqualTo(0));
            Assert.That(controller.IsCompiling, Is.False);
            Assert.That(CompileApiUpdaterConsentState.IsCliCompileInFlight, Is.False);
        }

        /// <summary>
        /// What: Cleanup unregisters the callbacks through the port and cancels a pending compile request.
        /// </summary>
        [Test]
        public async Task Cleanup_WhenCompileIsPending_UnregistersCallbacksAndCancelsRequest()
        {
            FakeCompilePipelinePort pipeline = new();
            using CompileController controller = CreateController(pipeline);
            Task<CompileResult> pendingCompile = controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None);

            controller.Cleanup();

            Assert.That(pipeline.UnsubscribeCount, Is.EqualTo(1));
            Assert.That(pipeline.MismatchedUnsubscribeCount, Is.EqualTo(0));
            Assert.That(controller.IsCompiling, Is.False);
            Assert.That(CompileApiUpdaterConsentState.IsCliCompileInFlight, Is.False);
            try
            {
                await pendingCompile;
                Assert.Fail("The pending compile should be canceled by Cleanup.");
            }
            catch (TaskCanceledException)
            {
            }
        }

        /// <summary>
        /// What: replacing the pipeline during a pending compile is rejected, so Cleanup still unsubscribes from the original port.
        /// </summary>
        [Test]
        public async Task SetCompilePipelineForTesting_WhenCompileIsPending_RejectsReplacementAndKeepsOriginalPort()
        {
            FakeCompilePipelinePort pipeline = new();
            FakeCompilePipelinePort replacement = new();
            using CompileController controller = CreateController(pipeline);
            Task<CompileResult> pendingCompile = controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None);

            try
            {
                controller.SetCompilePipelineForTesting(replacement);
                Assert.Fail("Replacing the pipeline during a pending compile should be rejected.");
            }
            catch (InvalidOperationException)
            {
            }

            controller.Cleanup();

            Assert.That(pipeline.UnsubscribeCount, Is.EqualTo(1));
            Assert.That(pipeline.MismatchedUnsubscribeCount, Is.EqualTo(0));
            Assert.That(replacement.UnsubscribeCount + replacement.MismatchedUnsubscribeCount, Is.EqualTo(0));
            try
            {
                await pendingCompile;
                Assert.Fail("The pending compile should be canceled by Cleanup.");
            }
            catch (TaskCanceledException)
            {
            }
        }

        /// <summary>
        /// What: TryCompileAsync installs the Script Updating Consent decline once, before it
        /// refreshes assets, because the refresh can itself start the compile that asks for consent.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_InstallsTheConsentDeclineBeforeRefreshingAssets()
        {
            FakeCompilePipelinePort pipeline = new() { CompleteOnRequest = true };
            using CompileController controller = CreateController(pipeline);

            await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None));

            Assert.That(pipeline.RefreshCountsWhenConsentDeclineInstalled, Is.EqualTo(new[] { 0 }));
        }

        /// <summary>
        /// What: a compile that Unity ran without errors stores that a domain reload follows its result.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenPipelineFinishesWithoutErrors_StoresThatAReloadFollows()
        {
            FakeCompilePipelinePort pipeline = new() { CompleteOnRequest = true };

            bool isFollowedByReload = await CompileAndReadIsFollowedByReload(
                pipeline,
                "compile_followed_by_reload_clean",
                forceRecompile: false);

            Assert.That(isFollowedByReload, Is.True);
        }

        /// <summary>
        /// What: a forced recompile that Unity ran without errors stores that a domain reload follows.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenForcedAndPipelineFinishes_StoresThatAReloadFollows()
        {
            FakeCompilePipelinePort pipeline = new() { CompleteOnRequest = true };

            bool isFollowedByReload = await CompileAndReadIsFollowedByReload(
                pipeline,
                "compile_followed_by_reload_forced",
                forceRecompile: true);

            Assert.That(isFollowedByReload, Is.True);
        }

        /// <summary>
        /// What: the response stored for a forced recompile, which is what the CLI returns, carries the errors
        /// and counts instead of an unknown result.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenForcedWithErrors_StoresTheErrorsForTheCli()
        {
            CompilerMessage error = CreateMessage(CompilerMessageType.Error, "sample error");
            FakeCompilePipelinePort pipeline = new()
            {
                CompleteOnRequest = true,
                ReportedMessages = new[] { error },
                FinishedCompilationMessages = new[] { error }
            };

            UnityCliLoopStoredCompileResult storedResult = await CompileAndReadStoredResult(
                pipeline,
                "compile_forced_with_errors",
                forceRecompile: true);

            JObject response = JObject.Parse(storedResult.ResultJson);
            Assert.That(response["ErrorCode"]?.Type, Is.EqualTo(JTokenType.Null));
            Assert.That(response["ErrorCount"]?.Value<int?>(), Is.EqualTo(1));
            Assert.That(response["WarningCount"]?.Value<int?>(), Is.EqualTo(0));
            Assert.That(response["Errors"]?[0]?["Message"]?.ToString(), Is.EqualTo("sample error"));
            Assert.That(storedResult.IsFollowedByReload, Is.False);
        }

        /// <summary>
        /// What: a compile with errors stores that no domain reload follows, because Unity does not reload then.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenPipelineFinishesWithErrors_StoresThatNoReloadFollows()
        {
            FakeCompilePipelinePort pipeline = new()
            {
                CompleteOnRequest = true,
                ReportedMessages = new[] { CreateMessage(CompilerMessageType.Error, "sample error") }
            };

            bool isFollowedByReload = await CompileAndReadIsFollowedByReload(
                pipeline,
                "compile_followed_by_reload_errors",
                forceRecompile: false);

            Assert.That(isFollowedByReload, Is.False);
        }

        /// <summary>
        /// What: a compile skipped because nothing changed stores that no domain reload follows.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenNothingChanged_StoresThatNoReloadFollows()
        {
            FakeCompilePipelinePort pipeline = new()
            {
                CompleteOnRequest = true,
                ScriptCompilationPending = false,
                LastScriptCompilationFailed = false
            };

            bool isFollowedByReload = await CompileAndReadIsFollowedByReload(
                pipeline,
                "compile_followed_by_reload_up_to_date",
                forceRecompile: false);

            Assert.That(isFollowedByReload, Is.False);
        }

        /// <summary>
        /// Verifies a compile that finds nothing to do after Unity loaded edited packages does not claim that no
        /// script changed, because loading the packages compiled the changed ones; the stored answer the CLI
        /// reads says so and names the packages.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenNothingIsLeftAfterAPackageLoad_StoresWhatHappened()
        {
            const string requestId = "compile_up_to_date_after_package_load";
            FakeCompilePipelinePort pipeline = new()
            {
                ScriptCompilationPending = false,
                LastScriptCompilationFailed = false
            };
            using CompileController controller = CreateController(pipeline);
            controller.SetResultRecordingContext(
                CompileResultRecordingContext.Create(
                    new CompileSchema { WaitForDomainReload = true, RequestId = requestId },
                    "Packages loaded before this compile: added com.example.new 1.0.0."));

            await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None));

            string storedJson = UnityCliLoopEditorSessionStateTestFactory
                .CreateCompileResultSessionRepository()
                .GetCompileResult(requestId)
                .ResultJson;
            Assert.That(storedJson, Does.Contain("after Unity loaded the packages"));
            Assert.That(storedJson, Does.Contain("added com.example.new 1.0.0."));
            Assert.That(storedJson, Does.Not.Contain("No scripts changed"));
        }

        /// <summary>
        /// What: a compile that fails after Unity loaded edited packages does not call the errors the same as before,
        /// because loading the packages compiled the changed scripts, and their errors are new to the caller.
        /// </summary>
        [Test]
        public async Task TryCompileAsync_WhenItFailsAfterAPackageLoad_DoesNotCallTheErrorsTheSame()
        {
            FakeCompilePipelinePort pipeline = CreateFailingPipeline(scriptsChanged: false, lastCompileFailed: true);
            using CompileController controller = CreateController(pipeline);
            controller.SetResultRecordingContext(
                CompileResultRecordingContext.Create(
                    new CompileSchema { WaitForDomainReload = true, RequestId = "compile_failed_after_package_load" },
                    "Packages loaded before this compile: added com.example.new 1.0.0."));

            CompileResult result = await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile: false,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None));

            Assert.That(result.ErrorCount, Is.EqualTo(1));
            Assert.That(result.Message, Is.Null);
        }

        private static async Task<bool> CompileAndReadIsFollowedByReload(
            FakeCompilePipelinePort pipeline,
            string requestId,
            bool forceRecompile)
        {
            UnityCliLoopStoredCompileResult storedResult =
                await CompileAndReadStoredResult(pipeline, requestId, forceRecompile);
            return storedResult.IsFollowedByReload;
        }

        private static async Task<UnityCliLoopStoredCompileResult> CompileAndReadStoredResult(
            FakeCompilePipelinePort pipeline,
            string requestId,
            bool forceRecompile)
        {
            using CompileController controller = CreateController(pipeline);
            controller.SetResultRecordingContext(
                CompileResultRecordingContext.Create(
                    new CompileSchema
                    {
                        WaitForDomainReload = true,
                        RequestId = requestId,
                        ForceRecompile = forceRecompile
                    }));

            await UncanceledAwaits.AwaitValueAsync(controller.TryCompileAsync(
                forceRecompile,
                playModeStopWarning: null,
                reloadDiscardsState: false,
                CancellationToken.None));

            UnityCliLoopStoredCompileResult storedResult = UnityCliLoopEditorSessionStateTestFactory
                .CreateCompileResultSessionRepository()
                .GetCompileResult(requestId);
            Assert.That(storedResult.HasResult, Is.True);
            return storedResult;
        }

        private static CompileController CreateController(FakeCompilePipelinePort pipeline)
        {
            CompileController controller = new(
                UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository(),
                UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository());
            // Why: the real resolver subscribes to Scene and Play Mode events and reads the open Scenes.
            controller.SetExternalSceneChangeResolutionForTesting(_ => (true, null, Array.Empty<string>()));
            controller.SetCompilePipelineForTesting(pipeline);
            return controller;
        }

        private static FakeCompilePipelinePort CreateFailingPipeline(bool scriptsChanged, bool lastCompileFailed)
        {
            CompilerMessage[] errors = { CreateMessage(CompilerMessageType.Error, "sample error") };
            return new FakeCompilePipelinePort
            {
                CompleteOnRequest = true,
                ScriptCompilationPending = scriptsChanged,
                LastScriptCompilationFailed = lastCompileFailed,
                ReportedMessages = errors,
                FinishedCompilationMessages = errors
            };
        }

        private static CompilerMessage CreateMessage(CompilerMessageType type, string message)
        {
            return new CompilerMessage
            {
                type = type,
                message = message,
                file = "Assets/Sample.cs",
                line = 1,
                column = 1
            };
        }

        /// <summary>
        /// Records pipeline calls and optionally finishes the compile synchronously on request.
        /// </summary>
        private sealed class FakeCompilePipelinePort : ICompilePipelinePort
        {
            private Action<object> _compilationStarted;
            private Action<object> _compilationFinished;
            private Action<string, CompilerMessage[]> _assemblyFinished;

            public bool CompleteOnRequest { get; set; }
            public CompilerMessage[] ReportedMessages { get; set; } = Array.Empty<CompilerMessage>();
            // Null models a Unity version that does not expose them.
            public CompilerMessage[] FinishedCompilationMessages { get; set; } = Array.Empty<CompilerMessage>();
            public AssemblyDefinitionConsoleErrorResult AssemblyDefinitionErrors { get; set; } =
                new(Array.Empty<AssemblyDefinitionConsoleError>());
            public Exception RequestException { get; set; }
            // Why true by default: most tests model "scripts changed", the case where compile must
            // request a compilation; the up-to-date tests turn it off explicitly.
            public bool ScriptCompilationPending { get; set; } = true;
            public bool LastScriptCompilationFailed { get; set; }
            public int RefreshCount { get; private set; }
            public int SubscribeCount { get; private set; }
            public int UnsubscribeCount { get; private set; }
            public int MismatchedUnsubscribeCount { get; private set; }
            public int WatchdogStartCount { get; private set; }
            public List<bool> RequestedCleanBuildCache { get; } = new();
            public List<int> RefreshCountsWhenConsentDeclineInstalled { get; } = new();

            public void InstallApiUpdaterConsentDecline()
            {
                RefreshCountsWhenConsentDeclineInstalled.Add(RefreshCount);
            }

            public void RefreshAssets()
            {
                RefreshCount++;
            }

            public AssemblyDefinitionConsoleErrorResult FindCurrentAssemblyDefinitionErrors()
            {
                return AssemblyDefinitionErrors;
            }

            public CompilerMessage[] ReadFinishedCompilationMessages(object compilationContext)
            {
                return FinishedCompilationMessages;
            }

            public bool IsScriptCompilationPending()
            {
                return ScriptCompilationPending;
            }

            public bool DidLastScriptCompilationFail()
            {
                return LastScriptCompilationFailed;
            }

            public UnityCliLoopConsoleLogEntry[] ReadConsoleErrorEntries()
            {
                return Array.Empty<UnityCliLoopConsoleLogEntry>();
            }

            public void SubscribeCompilationEvents(
                Action<object> compilationStarted,
                Action<object> compilationFinished,
                Action<string, CompilerMessage[]> assemblyFinished)
            {
                SubscribeCount++;
                _compilationStarted = compilationStarted;
                _compilationFinished = compilationFinished;
                _assemblyFinished = assemblyFinished;
            }

            public void UnsubscribeCompilationEvents(
                Action<object> compilationStarted,
                Action<object> compilationFinished,
                Action<string, CompilerMessage[]> assemblyFinished)
            {
                // Why compare delegates: production unsubscribes with -=, which silently removes nothing
                // when it is handed a different delegate than the one it subscribed.
                if (compilationStarted == _compilationStarted &&
                    compilationFinished == _compilationFinished &&
                    assemblyFinished == _assemblyFinished)
                {
                    UnsubscribeCount++;
                    return;
                }

                MismatchedUnsubscribeCount++;
            }

            public void RequestScriptCompilation(bool cleanBuildCache)
            {
                RequestedCleanBuildCache.Add(cleanBuildCache);
                if (RequestException != null)
                {
                    throw RequestException;
                }

                if (!CompleteOnRequest)
                {
                    return;
                }

                _compilationStarted(null);
                _assemblyFinished("Library/ScriptAssemblies/Sample.dll", ReportedMessages);
                _compilationFinished(null);
            }

            public void CompilationStarted(object context)
            {
                _compilationStarted(context);
            }

            public void StartWatchdog(
                CompileLifecycleRecoveryCoordinator coordinator,
                TaskCompletionSource<CompileResult> compileTask,
                CancellationToken ct)
            {
                WatchdogStartCount++;
            }

            public void CompilationFinished(object context)
            {
                _compilationFinished(context);
            }
        }
    }
}
