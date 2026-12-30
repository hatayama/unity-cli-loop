using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Answers which tests exist without running them.
    /// </summary>
    internal sealed class RunTestsListUseCase
    {
        // Format: the options, as the caller types them.
        private const string RunOptionsConflictMessageFormat =
            "--list-only runs no tests, so it cannot be combined with options that only affect a run: {0}. Drop them to list the tests, or drop --list-only to run the tests.";

        // Format: directory, the reason.
        private const string WriteListFailedMessageFormat =
            "Could not write the test list to {0} ({1}). Make that directory writable and run the command again.";

        private readonly TestFilterCreationService _filterService;
        private readonly TestExecutionService _executionService;
        private readonly RunTestsListFileStore _listFileStore;

        internal RunTestsListUseCase(
            TestFilterCreationService filterService,
            TestExecutionService executionService,
            RunTestsListFileStore listFileStore)
        {
            _filterService = filterService ?? throw new ArgumentNullException(nameof(filterService));
            _executionService = executionService ?? throw new ArgumentNullException(nameof(executionService));
            _listFileStore = listFileStore ?? throw new ArgumentNullException(nameof(listFileStore));
        }

        /// <summary>
        /// Creates the use case for the open project. Call on the main thread.
        /// </summary>
        internal static RunTestsListUseCase CreateForProject()
        {
            return new RunTestsListUseCase(
                new TestFilterCreationService(),
                new TestExecutionService(),
                RunTestsListFileStore.CreateForProject());
        }

        internal async Task<RunTestsListResponse> ExecuteAsync(RunTestsSchema parameters, CancellationToken ct)
        {
            if (parameters == null)
            {
                throw new ArgumentNullException(nameof(parameters));
            }

            ct.ThrowIfCancellationRequested();
            string requestError = FindRequestError(parameters);
            if (requestError != null)
            {
                return RunTestsListResponse.CreateFailure(requestError);
            }

            (TestExecutionFilter filter, string filterError) =
                _filterService.TryCreateFilter(parameters.FilterType, parameters.FilterValue);
            if (filterError != null)
            {
                return RunTestsListResponse.CreateFailure(filterError);
            }

            // Why before reading the tests: the check precedes the compile, which can add the tests asked for.
            if (parameters.CheckOnly)
            {
                return RunTestsListResponse.CreateReadyToRun();
            }

            if (parameters.AffectedClasses != null)
            {
                return await ListAffectedAsync(parameters, ct).ConfigureAwait(false);
            }

            RunTestsUnfilteredTestListResult unfiltered = await _executionService.RetrieveUnfilteredTestListAsync(
                parameters.TestMode,
                TimeSpan.FromSeconds(parameters.TimeoutSeconds),
                ct).ConfigureAwait(false);
            if (!unfiltered.Retrieved)
            {
                return RunTestsListResponse.CreateFailure(string.Format(
                    CultureInfo.InvariantCulture,
                    RunTestsConstants.TestListNotRetrievedMessageFormat,
                    parameters.TestMode,
                    parameters.TimeoutSeconds));
            }

            IReadOnlyList<RunTestsListedTest> tests = RunTestsListSelector.Select(unfiltered.Tests, filter);
            if (tests.Count > 0)
            {
                return WriteList(parameters.TestMode, tests);
            }

            string otherModeHint = await RunTestsOtherModeHint
                .TryCreateAsync(parameters, filter, _executionService, ct)
                .ConfigureAwait(false);
            return otherModeHint != null
                ? RunTestsListResponse.CreateTestsInOtherMode(otherModeHint)
                : CreateEmptyListResponse(parameters, unfiltered.Tests);
        }

        private async Task<RunTestsListResponse> ListAffectedAsync(RunTestsSchema parameters, CancellationToken ct)
        {
            (RunTestsAffectedSelection selection, string errorMessage) = await RunTestsAffectedSelection
                .TryCreateAsync(parameters, _executionService, ct)
                .ConfigureAwait(false);
            if (errorMessage != null)
            {
                return RunTestsListResponse.CreateFailure(errorMessage);
            }

            RunTestsListResponse response = CreateAffectedListResponse(parameters.TestMode, selection);
            response.AffectedTests = selection.Report;
            return response;
        }

        private RunTestsListResponse CreateAffectedListResponse(
            UnityCliLoopTestMode testMode,
            RunTestsAffectedSelection selection)
        {
            if (!selection.ModeHasTests)
            {
                return RunTestsListResponse.CreateNoTests(testMode);
            }

            return selection.Tests.Count == 0
                ? RunTestsListResponse.CreateNothingAffected(testMode)
                : WriteList(testMode, selection.Tests);
        }

        private string FindRequestError(RunTestsSchema parameters)
        {
            string testModeError = RunTestsTestModes.FindRequestError(parameters.TestMode);
            if (testModeError != null)
            {
                return testModeError;
            }

            if (!_executionService.IsTestFrameworkAvailable)
            {
                return RunTestsResponse.TestFrameworkUnavailableMessage;
            }

            string[] runOptions = CollectRunOptions(parameters);
            if (runOptions.Length > 0)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    RunOptionsConflictMessageFormat,
                    string.Join(", ", runOptions));
            }

            (bool _, string timeoutError) = RunTestsExecutionTimeout.Validate(parameters.TimeoutSeconds);
            return timeoutError;
        }

        // Why refuse instead of ignoring them: a caller that passes one expects a run, and a list would
        // look like an answer to it.
        private static string[] CollectRunOptions(RunTestsSchema parameters)
        {
            List<string> options = new List<string>();
            if (parameters.UnsavedChanges != RunTestsUnsavedChangesMode.save)
            {
                options.Add("--unsaved-changes");
            }

            if (parameters.RespectEnterPlayModeSettings)
            {
                options.Add("--respect-enter-play-mode-settings");
            }

            if (parameters.RerunFailed)
            {
                options.Add("--rerun-failed");
            }

            if (parameters.LogStackTraces)
            {
                options.Add("--log-stack-traces");
            }

            return options.ToArray();
        }

        private static RunTestsListResponse CreateEmptyListResponse(
            RunTestsSchema parameters,
            IReadOnlyList<RunTestsListedTest> unfilteredTests)
        {
            if (unfilteredTests.Count == 0)
            {
                return RunTestsListResponse.CreateNoTests(parameters.TestMode);
            }

            return RunTestsListResponse.CreateFilterMiss(
                RunTestsUnfilteredFilterEcho.Create(parameters.FilterType, parameters.FilterValue, unfilteredTests));
        }

        private RunTestsListResponse WriteList(
            UnityCliLoopTestMode testMode,
            IReadOnlyList<RunTestsListedTest> tests)
        {
            IReadOnlyList<RunTestsCategorySummary> categories = RunTestsCategorySummary.Summarize(tests);
            string listPath;
            try
            {
                listPath = _listFileStore.Write(testMode, categories, tests);
            }
            catch (Exception exception) when (RunTestsLastRunRecordStore.IsFileAccessFailure(exception))
            {
                return RunTestsListResponse.CreateFailure(string.Format(
                    CultureInfo.InvariantCulture,
                    WriteListFailedMessageFormat,
                    _listFileStore.DirectoryPath,
                    exception.Message));
            }

            return RunTestsListResponse.CreateListed(testMode, tests, categories, listPath);
        }
    }
}
