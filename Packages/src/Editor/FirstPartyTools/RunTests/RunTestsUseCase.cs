using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Threading;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.Runtime;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Handles temporal cohesion for test execution processing
    /// Processing sequence: 1. Test filter creation, 2. Test execution, 3. Result processing
    /// Related classes: RunTestsTool, TestFilterCreationService, TestExecutionService
    /// </summary>
    public class RunTestsUseCase
    {
        // Marks a failure raised before the test run started, where no domain reload could have
        // discarded a hot-reload patch.
        internal const int NoHotReloadChangesObserved = 0;

        // Format: path of the record that could not be removed, the reason.
        private const string ClearRecordFailedMessageFormat =
            "Could not clear the last-run record at {0} ({1}), so no tests were run. Remove that path and run uloop run-tests again.";

        private readonly TestFilterCreationService _filterService;
        private readonly TestExecutionService _executionService;
        private readonly TestExecutionStateValidationService _validationService;
        private readonly RunTestsLastRunRecordStore _lastRunRecordStore;
        private readonly Func<string, bool, UnityCliLoopTestMode, TestFilterType, string> _appendNoTestsDiagnostics;
        private readonly Func<string[]> _clearActivePausePoints;
        private readonly Func<string, CancellationToken, Task> _waitForTestRunnerCleanupAsync;
        private readonly Func<int> _getActiveHotReloadChangeCount;
        private readonly Func<UnityCliLoopTestMode, RunTestsTestAsmdefProposal> _proposeTestAsmdef;
        private readonly RunTestsLogStackTraceSuppressor _logStackTraceSuppressor;
        private readonly Action _releaseFinishedTestRuns;

        public RunTestsUseCase()
            : this(
                new TestFilterCreationService(),
                new TestExecutionService(),
                new TestExecutionStateValidationService(),
                RunTestsLastRunRecordStore.CreateForProject(),
                RunTestsLogStackTraceSuppressor.CreateDefault())
        {
        }

        // Why internal: the record store is internal, and a public constructor cannot take it (CS0051).
        // Why the store is required: a test that forgot it would rewrite the project's own record.
        // Why the suppressor is required: a test that forgot it would change the settings of the real
        // run executing that test.
        // Why the releaser is optional: it only touches destroyed runners, so a test that forgot it cannot
        // change anything a running test depends on.
        internal RunTestsUseCase(
            TestFilterCreationService filterService,
            TestExecutionService executionService,
            TestExecutionStateValidationService validationService,
            RunTestsLastRunRecordStore lastRunRecordStore,
            RunTestsLogStackTraceSuppressor logStackTraceSuppressor,
            Func<string[]> clearActivePausePoints = null,
            Func<string, CancellationToken, Task> waitForTestRunnerCleanupAsync = null,
            Func<string, bool, UnityCliLoopTestMode, TestFilterType, string> appendNoTestsDiagnostics = null,
            Func<int> getActiveHotReloadChangeCount = null,
            Func<UnityCliLoopTestMode, RunTestsTestAsmdefProposal> proposeTestAsmdef = null,
            Action releaseFinishedTestRuns = null)
        {
            Debug.Assert(filterService != null, "filterService must not be null");
            Debug.Assert(executionService != null, "executionService must not be null");
            Debug.Assert(validationService != null, "validationService must not be null");
            if (lastRunRecordStore == null)
            {
                throw new ArgumentNullException(nameof(lastRunRecordStore));
            }

            if (logStackTraceSuppressor == null)
            {
                throw new ArgumentNullException(nameof(logStackTraceSuppressor));
            }

            _filterService = filterService;
            _executionService = executionService;
            _validationService = validationService;
            _lastRunRecordStore = lastRunRecordStore;
            RunTestsNoTestsDiagnosticService noTestsDiagnosticService = new RunTestsNoTestsDiagnosticService();
            _appendNoTestsDiagnostics = appendNoTestsDiagnostics
                ?? ((string message, bool noTestsFound, UnityCliLoopTestMode testMode, TestFilterType filterType) =>
                    noTestsDiagnosticService.AppendDiagnosticsIfNeeded(message, noTestsFound, testMode, filterType));
            _clearActivePausePoints = clearActivePausePoints ?? ClearActivePausePointsDefault;
            _waitForTestRunnerCleanupAsync = waitForTestRunnerCleanupAsync ?? WaitForTestRunnerCleanupAsync;
            _getActiveHotReloadChangeCount = getActiveHotReloadChangeCount ?? ReadActiveHotReloadChangeCount;
            _proposeTestAsmdef = proposeTestAsmdef ?? RunTestsTestAsmdefProposalBuilder.Propose;
            _logStackTraceSuppressor = logStackTraceSuppressor;
            _releaseFinishedTestRuns = releaseFinishedTestRuns ?? RunTestsFinishedRunReleaser.CreateDefault().Release;
        }

        /// <summary>
        /// Executes test execution processing
        /// </summary>
        /// <param name="parameters">Test execution parameters</param>
        /// <param name="ct">Cancellation control token</param>
        /// <returns>Test execution result</returns>
        public async Task<RunTestsResponse> ExecuteAsync(RunTestsSchema parameters, CancellationToken ct)
        {
            if (parameters == null)
            {
                throw new System.ArgumentNullException(nameof(parameters));
            }

            // Why fail: running every test, after saving the scenes, is the opposite of what a list request asks for.
            if (parameters.ListOnly)
            {
                throw new ArgumentException("A --list-only request must not reach the run.", nameof(parameters));
            }

            string testModeError = RunTestsTestModes.FindRequestError(parameters.TestMode);
            if (testModeError != null)
            {
                return CreateFailureResponse(testModeError, NoHotReloadChangesObserved);
            }

            ct.ThrowIfCancellationRequested();
            if (!_executionService.IsTestFrameworkAvailable)
            {
                return RunTestsResponse.CreateTestFrameworkUnavailable();
            }

            (bool isTimeoutValid, string timeoutError) = RunTestsExecutionTimeout.Validate(parameters.TimeoutSeconds);
            if (!isTimeoutValid)
            {
                return CreateFailureResponse(timeoutError, NoHotReloadChangesObserved);
            }

            // 1. Test filter creation
            // Why before the Editor-state validation: that validation saves or discards unsaved
            // changes, which a request that runs no tests must not do.
            RunTestsExecutionTarget target = await ResolveExecutionTargetAsync(parameters, ct).ConfigureAwait(false);
            if (target.EarlyResponse != null)
            {
                return target.EarlyResponse;
            }

            // Why switch: reading the test list can resume off-thread, and the validation and the run use Unity.
            await MainThreadSwitcher.SwitchToMainThread(ct);
            if (parameters.CheckOnly)
            {
                ValidationResult check =
                    _validationService.ValidateWithoutChanges(parameters.TestMode, parameters.UnsavedChanges);
                return check.IsValid
                    ? RunTestsResponse.CreateReadyToRun()
                    : CreateFailureResponse(check.ErrorMessage, NoHotReloadChangesObserved);
            }

            ValidationResult validation = _validationService.Validate(parameters.TestMode, parameters.UnsavedChanges);
            if (!validation.IsValid)
            {
                return CreateFailureResponse(validation.ErrorMessage, NoHotReloadChangesObserved);
            }

            RunTestsResponse response = await RunAndBuildResponseAsync(parameters, target, ct).ConfigureAwait(false);
            response.AffectedTests = target.AffectedTests;
            return response;
        }

        // Why every rejection is decided here, by reading only: a request that is rejected or has
        // nothing to rerun must change nothing, so it has to stop before unsaved changes are saved or
        // discarded and before the record or the pause points are touched.
        private async Task<RunTestsExecutionTarget> ResolveExecutionTargetAsync(
            RunTestsSchema parameters,
            CancellationToken ct)
        {
            if (parameters.AffectedClasses != null)
            {
                return await RunTestsAffectedResolver.ResolveAsync(parameters, _executionService, ct)
                    .ConfigureAwait(false);
            }

            if (parameters.RerunFailed)
            {
                return RunTestsRerunFailedResolver.Resolve(parameters, _lastRunRecordStore);
            }

            (TestExecutionFilter createdFilter, string filterError) = _filterService.TryCreateFilter(parameters.FilterType, parameters.FilterValue);
            if (filterError != null)
            {
                return RunTestsExecutionTarget.Stop(CreateFailureResponse(filterError, NoHotReloadChangesObserved));
            }

            // Why not for a check: the compile that follows it can add tests with the category.
            if (createdFilter.FilterType == TestExecutionFilterType.Category && !parameters.CheckOnly)
            {
                return await RunTestsCategoryResolver.ResolveAsync(parameters, createdFilter, _executionService, ct)
                    .ConfigureAwait(false);
            }

            return RunTestsExecutionTarget.Run(createdFilter, null);
        }

        private async Task<RunTestsResponse> RunAndBuildResponseAsync(
            RunTestsSchema parameters,
            RunTestsExecutionTarget target,
            CancellationToken ct)
        {
            // Why before the run: the record must only describe a run that finished. A run that times
            // out or is cancelled must leave no record, or the next --rerun-failed reruns stale failures.
            // Why before clearing pause points: deleting can fail, and failing here leaves the pause
            // points in place instead of clearing them for a run that never starts.
            try
            {
                _lastRunRecordStore.Delete(parameters.TestMode);
            }
            catch (Exception exception) when (RunTestsLastRunRecordStore.IsFileAccessFailure(exception))
            {
                return CreateFailureResponse(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        ClearRecordFailedMessageFormat,
                        _lastRunRecordStore.GetRecordPath(parameters.TestMode),
                        exception.Message),
                    NoHotReloadChangesObserved);
            }

            string[] clearedPausePointIds = _clearActivePausePoints();
            int activeHotReloadChangeCountAtStart = _getActiveHotReloadChangeCount();

            // 2. Test execution
            // Why ConfigureAwait(false) is paired with SwitchToMainThread inside execution helpers:
            // the server is single-flight (BUSY rejects concurrent commands), so no CLI-originated
            // pause can fire during test execution. Off-thread resumes must switch back before any
            // Unity API work (stop/restore, cleanup delay, callback dispose).
            ct.ThrowIfCancellationRequested();
            using CancellationTokenSource timeoutCancellationTokenSource =
                RunTestsExecutionTimeout.CreateLinkedTimeoutSource(ct, parameters.TimeoutSeconds);
            CancellationToken executionCt = timeoutCancellationTokenSource.Token;
            SerializableTestResult result;
            try
            {
                RunTestsSettingsFileGuard.IsActive = parameters.TestMode == UnityCliLoopTestMode.PlayMode;
                result = await ExecuteWithLogStackTracePolicyAsync(parameters, target.Filter, executionCt)
                    .ConfigureAwait(false);

                // Why before the cleanup wait: the run has finished here, so a request cancelled while
                // waiting must still leave this run's record for the next --rerun-failed.
                RecordCompletedRun(parameters.TestMode, result);

                // Why parent ct (not executionCt): CancelAfter only guards the RunFinished wait.
                // Using the linked token here would mis-report a successful run as timed out when
                // the cleanup wait straddles the deadline after RunFinished already arrived.
                await MainThreadSwitcher.SwitchToMainThread(ct);

                // Why before the cleanup wait: the Test Framework destroys a finished run's runner before
                // RunFinished, so it can be released now, and a request cancelled while waiting must not keep it.
                _releaseFinishedTestRuns();

                // A PlayMode filter without a match is answered without a run, so there is no cleanup either.
                if (result.runGuid != null)
                {
                    await _waitForTestRunnerCleanupAsync(result.runGuid, ct).ConfigureAwait(false);
                }
            }
            catch (RunTestsExecutionCanceledException canceledException)
                when (RunTestsExecutionTimeout.IsTimeoutCancellation(ct))
            {
                // Why return a tool failure instead of rethrowing: agents need an actionable
                // timeout message (extend --timeout-seconds / launch -r). Parent/disconnect
                // cancellation still propagates so the IPC session can tear down normally.
                return CreateFailureResponse(
                    RunTestsExecutionTimeout.CreateTimeoutMessage(
                        parameters.TimeoutSeconds,
                        canceledException.StopResult.DegradationNote),
                    activeHotReloadChangeCountAtStart);
            }
            catch (OperationCanceledException) when (RunTestsExecutionTimeout.IsTimeoutCancellation(ct))
            {
                return CreateFailureResponse(
                    RunTestsExecutionTimeout.CreateTimeoutMessage(parameters.TimeoutSeconds),
                    activeHotReloadChangeCountAtStart);
            }
            finally
            {
                RunTestsSettingsFileGuard.IsActive = false;
            }

            // 3. Response creation.
            RunTestsResponse response = RunTestsResponseFactory.FromResult(result);
            if (clearedPausePointIds != null && clearedPausePointIds.Length > 0)
            {
                response.ClearedPausePointIds = clearedPausePointIds;
            }

            response.Warning = RunTestsHotReloadDiscardWarningBuilder.Build(activeHotReloadChangeCountAtStart);
            response.Message = RunTestsLogStackTraceNoticeBuilder.AppendIfLocationMayBeMissing(
                response.Message,
                parameters,
                response.FailedCount,
                response.FailedTests,
                response.FailedSuites);
            if (target.RerunSource != null)
            {
                return ApplyRerunFields(response, parameters, target.RerunSource);
            }

            if (response.NoTestsFound)
            {
                await ExplainMissingTestsAsync(response, parameters, target.Filter, ct).ConfigureAwait(false);
            }

            return response;
        }

        private async Task ExplainMissingTestsAsync(
            RunTestsResponse response,
            RunTestsSchema parameters,
            TestExecutionFilter filter,
            CancellationToken ct)
        {
            string otherModeHint = await RunTestsOtherModeHint
                .TryCreateAsync(parameters, filter, _executionService, ct)
                .ConfigureAwait(false);
            if (otherModeHint != null)
            {
                response.Message = otherModeHint;
            }

            // Why no more for a filter: names of tests to compare it with do not help a caller whose filter was right.
            if (otherModeHint != null && parameters.FilterType != TestFilterType.all)
            {
                return;
            }

            // Why switch here: the wait above can resume off-thread. No-tests diagnostics call
            // AssetDatabase.FindAssets, and the predefined-assembly scan calls TypeCache, both Unity Editor APIs.
            await MainThreadSwitcher.SwitchToMainThread(ct);
            response.Message = RunTestsNoTestsDiagnosticService.AppendDiagnosticsOrOriginalMessage(
                response.Message,
                () => _appendNoTestsDiagnostics(
                    response.Message,
                    response.NoTestsFound,
                    parameters.TestMode,
                    parameters.FilterType));
            AppendPredefinedAssemblyTestNoticeIfNeeded(response, parameters);
            AttachTestAsmdefProposalIfNeeded(response, parameters);
            await ApplyUnfilteredFilterEchoIfNeededAsync(response, parameters, ct)
                .ConfigureAwait(false);
        }

        // Why stack traces are off by default: each one grows the Editor's native memory and Editor.log,
        // only an Editor restart frees that memory, and a test loop can log hundreds of thousands of them.
        private async Task<SerializableTestResult> ExecuteWithLogStackTracePolicyAsync(
            RunTestsSchema parameters,
            TestExecutionFilter filter,
            CancellationToken executionCt)
        {
            if (parameters.LogStackTraces)
            {
                // Why restore: if an earlier restore never ran they are still off, and this caller asked
                // for the project's settings.
                _logStackTraceSuppressor.RestoreIfSaved();
                return await ExecuteForTestModeAsync(parameters, filter, executionCt).ConfigureAwait(false);
            }

            try
            {
                // Why inside the try: a failure partway through must not leave the settings partly off.
                _logStackTraceSuppressor.Suppress();
                return await ExecuteForTestModeAsync(parameters, filter, executionCt).ConfigureAwait(false);
            }
            finally
            {
                // Why switch: the await above can resume off-thread, and SessionState needs the main thread.
                await MainThreadSwitcher.SwitchToMainThread(CancellationToken.None);
                _logStackTraceSuppressor.RestoreIfSaved();
            }
        }

        private Task<SerializableTestResult> ExecuteForTestModeAsync(
            RunTestsSchema parameters,
            TestExecutionFilter filter,
            CancellationToken executionCt)
        {
            return parameters.TestMode == UnityCliLoopTestMode.PlayMode
                ? ExecuteInPlayModeAsync(parameters, filter, executionCt)
                : _executionService.ExecuteEditModeTestAsync(filter, executionCt);
        }

        private async Task<SerializableTestResult> ExecuteInPlayModeAsync(
            RunTestsSchema parameters,
            TestExecutionFilter filter,
            CancellationToken executionCt)
        {
            // Why look first: the Test Framework enters Play Mode even when no test matches, which takes seconds and
            // runs the code of the game. A category was looked up when its filter was made.
            if (filter.FilterType != TestExecutionFilterType.Category)
            {
                int? matchCount = await RunTestsMatchCounter
                    .TryCountAsync(UnityCliLoopTestMode.PlayMode, filter, _executionService, executionCt)
                    .ConfigureAwait(false);
                if (matchCount == 0)
                {
                    return SerializableTestResult.CreateNoTestsFound();
                }

                await MainThreadSwitcher.SwitchToMainThread(executionCt);
            }

            return await _executionService
                .ExecutePlayModeTestAsync(filter, executionCt, CreatePlayModeRunOptions(parameters))
                .ConfigureAwait(false);
        }

        // Why not record a run without a result tree: it has no names to rerun, and recording it as
        // empty would make the next --rerun-failed report nothing to rerun after a broken run.
        private void RecordCompletedRun(UnityCliLoopTestMode testMode, SerializableTestResult result)
        {
            if (result.status == RunTestsExecutionStatus.ExecutionFailed)
            {
                return;
            }

            _lastRunRecordStore.TryWrite(testMode, result.completedAt, result.rerunTargetFullNames);
        }

        // Why a rerun skips the no-tests diagnostics: they explain an empty project or filter, while a
        // rerun that finds nothing means the recorded tests were renamed or removed since that run.
        private RunTestsResponse ApplyRerunFields(
            RunTestsResponse response,
            RunTestsSchema parameters,
            RunTestsRerunSource source)
        {
            response.RerunTargetCount = source.TargetCount;
            response.RerunSourceCompletedAt = source.SourceCompletedAt;
            if (response.NoTestsFound)
            {
                // Why the explanation too: its default text advises adding a test assembly, which
                // would send the caller to create an .asmdef for tests that were only renamed or removed.
                string rerunTargetsMissingMessage = RunTestsRerunFailedResolver.FormatRerunTargetsMissingMessage(
                    source.TargetCount,
                    parameters.TestMode,
                    source.SourceCompletedAt);
                response.Message = rerunTargetsMissingMessage;
                response.NoTestsFoundExplanation = rerunTargetsMissingMessage;
            }

            if (!parameters.CoversOtherMode)
            {
                response.Message = RunTestsOtherModeHint.AppendRecordedFailures(
                    response.Message,
                    parameters.TestMode,
                    _lastRunRecordStore);
            }

            return response;
        }

        private void AppendPredefinedAssemblyTestNoticeIfNeeded(
            RunTestsResponse response,
            RunTestsSchema parameters)
        {
            Debug.Assert(response != null, "response must not be null");
            Debug.Assert(parameters != null, "parameters must not be null");

            if (!RunTestsNoTestsDiagnosticService.ShouldAppendDiagnostics(
                    response.NoTestsFound,
                    parameters.FilterType))
            {
                return;
            }

            RunTestsPredefinedAssemblyTestFindings findings = _executionService.ScanPredefinedAssemblyTests();
            response.Message = RunTestsPredefinedAssemblyTestNoticeFormatter.AppendIfNeeded(
                response.Message,
                findings);
        }

        // Why after the predefined-assembly notice: that notice names the stranded test methods,
        // and this one tells the caller where to put them.
        private void AttachTestAsmdefProposalIfNeeded(RunTestsResponse response, RunTestsSchema parameters)
        {
            Debug.Assert(response != null, "response must not be null");
            Debug.Assert(parameters != null, "parameters must not be null");

            if (!RunTestsNoTestsDiagnosticService.ShouldAppendDiagnostics(
                    response.NoTestsFound,
                    parameters.FilterType))
            {
                return;
            }

            RunTestsTestAsmdefProposal proposal = RunTestsNoTestsDiagnosticService.InspectAsmdefsOrFallback<RunTestsTestAsmdefProposal>(
                null,
                () => _proposeTestAsmdef(parameters.TestMode));
            if (proposal == null)
            {
                return;
            }

            response.ProposedTestAsmdef = proposal;
            response.Message = RunTestsTestAsmdefProposal.AppendNotice(response.Message, proposal);
        }

        private async Task ApplyUnfilteredFilterEchoIfNeededAsync(
            RunTestsResponse response,
            RunTestsSchema parameters,
            CancellationToken ct)
        {
            if (!response.NoTestsFound || parameters.FilterType == TestFilterType.all)
            {
                return;
            }

            RunTestsUnfilteredTestListResult unfiltered =
                await _executionService.RetrieveUnfilteredTestListAsync(
                        parameters.TestMode,
                        TimeSpan.FromMilliseconds(RunTestsConstants.UnfilteredTestListRetrieveTimeoutMilliseconds),
                        ct)
                    .ConfigureAwait(false);
            RunTestsUnfilteredFilterEcho.ApplyIfRetrieved(
                response,
                parameters.FilterType,
                parameters.FilterValue,
                unfiltered);
        }

        private static RunTestsPlayModeRunOptions CreatePlayModeRunOptions(RunTestsSchema parameters)
        {
            Debug.Assert(parameters != null, "parameters must not be null");

            if (!parameters.RespectEnterPlayModeSettings)
            {
                return RunTestsPlayModeRunOptions.WithoutRespect();
            }

            return new RunTestsPlayModeRunOptions(
                true,
                parameters.RequestId,
                DateTime.UtcNow.AddSeconds(parameters.TimeoutSeconds + 120));
        }

        // Why the count is a parameter: only failures raised after the run started can have cost
        // an active patch, so paths that fail before it pass NoHotReloadChangesObserved and stay
        // warning-free instead of blaming a reload that never happened.
        internal static RunTestsResponse CreateFailureResponse(
            string message,
            int activeHotReloadChangeCountAtStart)
        {
            RunTestsResponse response = new RunTestsResponse(
                success: false,
                message: message,
                completedAt: DateTime.UtcNow.ToString("o"),
                testCount: 0,
                passedCount: 0,
                failedCount: 0,
                skippedCount: 0,
                inconclusiveCount: 0,
                xmlPath: null,
                status: RunTestsExecutionStatus.ExecutionFailed,
                hasFailures: false,
                noTestsFound: false,
                noTestsFoundExplanation: string.Empty);
            response.Warning = RunTestsHotReloadDiscardWarningBuilder.Build(activeHotReloadChangeCountAtStart);
            return response;
        }

        private static string[] ClearActivePausePointsDefault()
        {
            UloopPausePointClearAllResult result = UloopPausePointRegistry.ClearAll(UloopPausePointClearedReason.RunTestsAutoClear);
            if (result.ClearedCount == 0)
            {
                return null;
            }
            return result.ClearedIds;
        }

        private static int ReadActiveHotReloadChangeCount()
        {
            Func<int> getter = HotReloadRuntimeChangeCoordination.GetActiveRuntimeChangeCount;
            if (getter == null)
            {
                return 0;
            }

            return getter.Invoke();
        }

        // Why the run is asked about: the public RunFinished callback fires before cleanup tasks such as
        // RestoreSceneSetupTask, and nothing public tells when they are done.
        private Task WaitForTestRunnerCleanupAsync(string runGuid, CancellationToken ct)
        {
            return RunTestsCleanupWait.WaitAsync(
                () => _executionService.IsRunActive(runGuid),
                TimerDelay.Wait,
                ct);
        }
    }
}
