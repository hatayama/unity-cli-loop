#if ULOOP_HAS_TEST_FRAMEWORK
using System;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

[assembly: InternalsVisibleTo("UnityCLILoop.FirstPartyTools.Editor")]

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Registers and executes Unity Test Runner work when the Test Framework package is installed.
    /// </summary>
    internal static class RunTestsTestFrameworkStartup
    {
        internal static void Initialize()
        {
            UnityTestFrameworkExecutionServiceRegistry.Register(new UnityTestFrameworkExecutionService());
            RunTestsPendingRunCallbackRegistrar.RegisterIfPending();
        }
    }

    internal sealed class UnityTestFrameworkExecutionService : IUnityTestFrameworkExecutionService
    {
        // Why lazy: every domain creates this service, but few of them need the lookup.
        private readonly Lazy<Func<string[]>> _readActiveRunGuids =
            new Lazy<Func<string[]>>(ResolveActiveRunReader);

        public Task<SerializableTestResult> ExecutePlayModeTestAsync(
            TestExecutionFilter filter,
            CancellationToken ct,
            RunTestsPlayModeRunOptions options)
        {
            return PlayModeTestExecuter.ExecutePlayModeTest(filter, ct, options);
        }

        public Task<SerializableTestResult> ExecuteEditModeTestAsync(TestExecutionFilter filter, CancellationToken ct)
        {
            return PlayModeTestExecuter.ExecuteEditModeTest(filter, ct);
        }

        public Task<RunTestsUnfilteredTestListResult> RetrieveUnfilteredTestListAsync(
            UnityCliLoopTestMode testMode,
            TimeSpan timeout,
            CancellationToken ct)
        {
            return RunTestsUnfilteredTestListRetriever.RetrieveAsync(testMode, timeout, ct);
        }

        public bool? IsRunActive(string runGuid)
        {
            Func<string[]> readActiveRunGuids = _readActiveRunGuids.Value;
            if (readActiveRunGuids == null || string.IsNullOrEmpty(runGuid))
            {
                return null;
            }

            return Array.IndexOf(readActiveRunGuids(), runGuid) >= 0;
        }

        public bool IsAnyRunActive()
        {
            Func<string[]> readActiveRunGuids = _readActiveRunGuids.Value;
            return readActiveRunGuids != null && readActiveRunGuids().Length > 0;
        }

        public RunTestsPredefinedAssemblyTestFindings ScanPredefinedAssemblyTests()
        {
            return RunTestsPredefinedAssemblyTestScanner.Scan();
        }

        private static Func<string[]> ResolveActiveRunReader()
        {
            Func<string[]> readActiveRunGuids = TestRunnerActiveRunLookup.Resolve(
                typeof(TestRunnerApi).Assembly.GetType(TestRunnerActiveRunLookup.RunHolderTypeName));
            if (readActiveRunGuids == null)
            {
                VibeLogger.LogWarning(
                    "run_tests_active_run_list_missing",
                    "This Test Framework version has no usable list of its runs; run-tests waits a fixed time after each run.");
            }

            return readActiveRunGuids;
        }
    }

    public static class PlayModeTestExecuter
    {
        public static async Task<SerializableTestResult> ExecutePlayModeTest(
            TestExecutionFilter filter,
            CancellationToken ct,
            RunTestsPlayModeRunOptions options)
        {
            Debug.Assert(options != null, "options must not be null");
            ct.ThrowIfCancellationRequested();
            DomainReloadDisableScope.RecoverAbandonedScopeBeforeNewRun();
            PlayModeTestAssemblyList.Forget(
                typeof(UnityEngine.TestTools.UnityTestAttribute).Assembly.GetType(PlayModeTestAssemblyList.ProviderTypeName));
            bool respectEnterPlayModeSettings = options.RespectEnterPlayModeSettings;
            if (respectEnterPlayModeSettings)
            {
                Debug.Assert(
                    !string.IsNullOrEmpty(options.RequestId),
                    "requestId must not be empty on the respect path; the CLI always supplies it");
            }

            // Why not `using`: Dispose must run only after cancel-time stop/restore finishes.
            // Disposing earlier re-enables domain reload while Test Runner / Play Mode may still be active.
            DomainReloadDisableScope scope = RunTestsPlayModeRunOptions.ShouldDisableDomainReload(
                respectEnterPlayModeSettings)
                ? new DomainReloadDisableScope()
                : null;
            RunTestsPendingRunScope pendingScope = respectEnterPlayModeSettings
                ? new RunTestsPendingRunScope(options.RequestId, options.PendingRunExpiresAtUtc)
                : null;
            pendingScope?.Begin();
            string runGuid = null;
            try
            {
                return await ExecuteTestWithEventNotification(
                    TestMode.PlayMode,
                    filter,
                    ct,
                    startedRunGuid => runGuid = startedRunGuid).ConfigureAwait(false);
            }
            catch (OperationCanceledException originalException)
            {
                if (respectEnterPlayModeSettings && pendingScope != null && pendingScope.ReloadObserved)
                {
                    // Why not stop/restore: RunTestsCancelStopRestore also calls TryCancelTestRun,
                    // which would tear down the Test Runner that must finish in the next domain.
                    // The server's beforeAssemblyReload handler cancels the in-flight request, but
                    // TaskCompletionSource uses RunContinuationsAsynchronously so this catch does
                    // not run synchronously; the same event delivery sets ReloadObserved first.
                    throw;
                }

                // Why switch first: ExecuteTestWithEventNotification may resume off-thread via
                // ConfigureAwait(false), but stop/restore hooks call Unity Play Mode APIs.
                await MainThreadSwitcher.SwitchToMainThread(CancellationToken.None);
                RunTestsCancelStopRestoreResult stopResult = await RunTestsCancelStopRestore.StopAndRestoreAsync(
                    isPlayMode: true,
                    runGuid: runGuid,
                    RunTestsCancelStopRestoreUnityHooks.CreateDefault()).ConfigureAwait(false);
                throw new RunTestsExecutionCanceledException(originalException.CancellationToken, stopResult);
            }
            finally
            {
                await MainThreadSwitcher.SwitchToMainThread(CancellationToken.None);
                // Why not only on success/cancel: any other failure would leave a pending id,
                // and a later unrelated RunFinished would store against it after reload.
                if (pendingScope != null && !pendingScope.ReloadObserved)
                {
                    pendingScope.ClearPending();
                }

                pendingScope?.End();
                scope?.Dispose();
            }
        }

        public static async Task<SerializableTestResult> ExecuteEditModeTest(
            TestExecutionFilter filter,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            string runGuid = null;
            try
            {
                return await ExecuteTestWithEventNotification(
                    TestMode.EditMode,
                    filter,
                    ct,
                    startedRunGuid => runGuid = startedRunGuid).ConfigureAwait(false);
            }
            catch (OperationCanceledException originalException)
            {
                await MainThreadSwitcher.SwitchToMainThread(CancellationToken.None);
                RunTestsCancelStopRestoreResult stopResult = await RunTestsCancelStopRestore.StopAndRestoreAsync(
                    isPlayMode: false,
                    runGuid: runGuid,
                    RunTestsCancelStopRestoreUnityHooks.CreateDefault()).ConfigureAwait(false);
                throw new RunTestsExecutionCanceledException(originalException.CancellationToken, stopResult);
            }
        }

        private static async Task<SerializableTestResult> ExecuteTestWithEventNotification(
            TestMode testMode,
            TestExecutionFilter filter,
            CancellationToken ct,
            Action<string> onRunStarted)
        {
            ct.ThrowIfCancellationRequested();
            TaskCompletionSource<SerializableTestResult> taskCompletionSource =
                new TaskCompletionSource<SerializableTestResult>(TaskCreationOptions.RunContinuationsAsynchronously);

            using UnifiedTestCallback callback = new UnifiedTestCallback();
            callback.OnTestCompleted += (result, rawResult) =>
            {
                if (taskCompletionSource.Task.IsCompleted)
                {
                    return;
                }

                if (SerializableTestResultConverter.ShouldSaveResultXml(result) && rawResult != null)
                {
                    result.xmlPath = TrySaveFailureXml(rawResult);
                }
                taskCompletionSource.TrySetResult(result);
            };

            string runGuid = StartTestExecution(testMode, filter, callback);
            onRunStarted?.Invoke(runGuid);
            // Without this registration the await below never completes on cancellation,
            // keeping the TestRunnerApi callback subscription alive forever.
            using CancellationTokenRegistration cancellationRegistration =
                ct.Register(() => taskCompletionSource.TrySetCanceled(ct));
            SerializableTestResult result = await taskCompletionSource.Task.ConfigureAwait(false);
            result.runGuid = runGuid;
            // Why switch back: UnifiedTestCallback.Dispose unregisters TestRunnerApi callbacks
            // and must run on the Unity main thread.
            await MainThreadSwitcher.SwitchToMainThread(ct);
            ct.ThrowIfCancellationRequested();
            return result;
        }

        internal static string TrySaveFailureXml(ITestResultAdaptor rawResult)
        {
            try
            {
                return NUnitXmlResultExporter.SaveTestResultAsXml(rawResult);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Failed to save failure XML result file: {exception}");
                return null;
            }
        }

        private static string StartTestExecution(TestMode testMode, TestExecutionFilter filter, UnifiedTestCallback callback)
        {
            TestRunnerApi testRunnerApi = ScriptableObject.CreateInstance<TestRunnerApi>();
            callback.SetTestRunnerApi(testRunnerApi);
            testRunnerApi.RegisterCallbacks(callback);

            return testRunnerApi.Execute(new ExecutionSettings(CreateUnityFilters(testMode, filter)));
        }

        /// <summary>
        /// The Unity filters of a run; a test runs when it matches any of them.
        /// </summary>
        internal static Filter[] CreateUnityFilters(TestMode testMode, TestExecutionFilter filter)
        {
            if (filter == null || filter.FilterType != TestExecutionFilterType.Category)
            {
                return new[] { CreateUnityFilter(testMode, filter) };
            }

            Filter categoryFilter = new Filter
            {
                testMode = testMode,
                categoryNames = new[] { CreateCategoryPattern(filter.FilterValue) }
            };
            // Why not an empty names filter: Unity runs every test for a filter without names.
            if (filter.FilterValues.Length == 0)
            {
                return new[] { categoryFilter };
            }

            // Why not one pattern for all names: Unity builds the regex again for every test, which is even slower
            // than comparing each test with each name.
            return new[] { categoryFilter, new Filter { testMode = testMode, testNames = filter.FilterValues } };
        }

        // Why a pattern: Unity's Filter reads a category as an unanchored regex, so the bare name "UI" would also
        // run "UIToolkit", and a leading "!" excludes.
        private static string CreateCategoryPattern(string category)
        {
            string wholeName = Regex.Escape(category) + "$";
            // Why exclude the others: the oldest supported Test Framework gives a test without a category no name
            // that a pattern could match.
            return category == RunTestsConstants.UncategorizedName ? "!^(?!" + wholeName + ")" : "^" + wholeName;
        }

        private static Filter CreateUnityFilter(TestMode testMode, TestExecutionFilter filter)
        {
            Filter unityFilter = new Filter
            {
                testMode = testMode
            };

            if (filter == null || filter.FilterType == TestExecutionFilterType.All)
            {
                return unityFilter;
            }

            switch (filter.FilterType)
            {
                case TestExecutionFilterType.Exact:
                    unityFilter.testNames = new[] { filter.FilterValue };
                    break;
                case TestExecutionFilterType.Regex:
                    unityFilter.groupNames = new[] { filter.FilterValue };
                    break;
                case TestExecutionFilterType.AssemblyName:
                    unityFilter.assemblyNames = new[] { filter.FilterValue };
                    break;
                case TestExecutionFilterType.TestNames:
                    unityFilter.testNames = filter.FilterValues;
                    break;
                default:
                    // Why throw: Unity runs every test for a filter without names.
                    throw new ArgumentOutOfRangeException(
                        nameof(filter),
                        filter.FilterType,
                        "Unity's filter cannot express this type.");
            }

            return unityFilter;
        }
    }

    internal sealed class UnifiedTestCallback : ICallbacks, IDisposable
    {
        public event Action<SerializableTestResult, ITestResultAdaptor> OnTestCompleted;

        private TestRunnerApi _testRunnerApi;

        public void SetTestRunnerApi(TestRunnerApi testRunnerApi)
        {
            _testRunnerApi = testRunnerApi;
        }

        public void RunStarted(ITestAdaptor tests)
        {
        }

        public void RunFinished(ITestResultAdaptor result)
        {
            SerializableTestResult serializableResult = SerializableTestResultConverter.FromTestResult(result);
            OnTestCompleted?.Invoke(serializableResult, result);
        }

        public void TestStarted(ITestAdaptor test)
        {
        }

        public void TestFinished(ITestResultAdaptor result)
        {
        }

        public void Dispose()
        {
            OnTestCompleted = null;
            _testRunnerApi?.UnregisterCallbacks(this);
        }
    }
}
#endif
