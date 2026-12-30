using System;
using System.Threading.Tasks;
using System.Threading;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Test execution service
    /// Single function: Execute tests using Unity Test Runner
    /// Related classes: PlayModeTestExecuter, RunTestsUseCase, RunTestsTool
    /// </summary>
    public class TestExecutionService
    {
        public virtual bool IsTestFrameworkAvailable => UnityTestFrameworkExecutionServiceRegistry.IsAvailable;

        /// <summary>
        /// Execute tests in PlayMode
        /// </summary>
        /// <param name="filter">Test execution filter</param>
        /// <returns>Test execution result</returns>
        public virtual Task<SerializableTestResult> ExecutePlayModeTestAsync(
            TestExecutionFilter filter,
            CancellationToken ct,
            RunTestsPlayModeRunOptions options)
        {
            ct.ThrowIfCancellationRequested();
            return UnityTestFrameworkExecutionServiceRegistry.Current.ExecutePlayModeTestAsync(filter, ct, options);
        }

        /// <summary>
        /// Execute tests in EditMode
        /// </summary>
        /// <param name="filter">Test execution filter</param>
        /// <returns>Test execution result</returns>
        public virtual Task<SerializableTestResult> ExecuteEditModeTestAsync(TestExecutionFilter filter, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return UnityTestFrameworkExecutionServiceRegistry.Current.ExecuteEditModeTestAsync(filter, ct);
        }

        /// <summary>
        /// Lists the leaf tests of a TestMode with no filter applied; the result says so when Unity gave no list in time.
        /// </summary>
        internal virtual Task<RunTestsUnfilteredTestListResult> RetrieveUnfilteredTestListAsync(
            UnityCliLoopTestMode testMode,
            TimeSpan timeout,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return UnityTestFrameworkExecutionServiceRegistry.Current.RetrieveUnfilteredTestListAsync(testMode, timeout, ct);
        }

        /// <summary>
        /// Whether the run has not ended yet, its cleanup included. Null when the installed Test Framework does not
        /// tell. Must be called on the Unity main thread.
        /// </summary>
        internal virtual bool? IsRunActive(string runGuid)
        {
            return UnityTestFrameworkExecutionServiceRegistry.Current.IsRunActive(runGuid);
        }

        /// <summary>
        /// Names NUnit test methods compiled into Unity predefined assemblies.
        /// </summary>
        internal virtual RunTestsPredefinedAssemblyTestFindings ScanPredefinedAssemblyTests()
        {
            return UnityTestFrameworkExecutionServiceRegistry.Current.ScanPredefinedAssemblyTests();
        }
    }

    internal interface IUnityTestFrameworkExecutionService
    {
        Task<SerializableTestResult> ExecutePlayModeTestAsync(
            TestExecutionFilter filter,
            CancellationToken ct,
            RunTestsPlayModeRunOptions options);
        Task<SerializableTestResult> ExecuteEditModeTestAsync(TestExecutionFilter filter, CancellationToken ct);
        Task<RunTestsUnfilteredTestListResult> RetrieveUnfilteredTestListAsync(
            UnityCliLoopTestMode testMode,
            TimeSpan timeout,
            CancellationToken ct);
        bool? IsRunActive(string runGuid);

        /// <summary>
        /// Whether any run has not ended yet, whoever started it. False too when the installed Test Framework does
        /// not tell. Must be called on the Unity main thread.
        /// </summary>
        bool IsAnyRunActive();

        RunTestsPredefinedAssemblyTestFindings ScanPredefinedAssemblyTests();
    }

    internal static class UnityTestFrameworkExecutionServiceRegistry
    {
        private static readonly IUnityTestFrameworkExecutionService UnavailableService =
            new TestFrameworkUnavailableExecutionService();

        private static IUnityTestFrameworkExecutionService _current = UnavailableService;

        public static IUnityTestFrameworkExecutionService Current => _current;
        public static bool IsAvailable => !ReferenceEquals(_current, UnavailableService);

        public static void Register(IUnityTestFrameworkExecutionService executionService)
        {
            Debug.Assert(executionService != null, "executionService must not be null");
            _current = executionService;
        }
    }

    internal sealed class TestFrameworkUnavailableExecutionService : IUnityTestFrameworkExecutionService
    {
        public Task<SerializableTestResult> ExecutePlayModeTestAsync(
            TestExecutionFilter filter,
            CancellationToken ct,
            RunTestsPlayModeRunOptions options)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(SerializableTestResult.CreateTestFrameworkUnavailable());
        }

        public Task<SerializableTestResult> ExecuteEditModeTestAsync(TestExecutionFilter filter, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(SerializableTestResult.CreateTestFrameworkUnavailable());
        }

        public Task<RunTestsUnfilteredTestListResult> RetrieveUnfilteredTestListAsync(
            UnityCliLoopTestMode testMode,
            TimeSpan timeout,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(RunTestsUnfilteredTestListResult.NotRetrieved());
        }

        public bool? IsRunActive(string runGuid)
        {
            return false;
        }

        public bool IsAnyRunActive()
        {
            return false;
        }

        public RunTestsPredefinedAssemblyTestFindings ScanPredefinedAssemblyTests()
        {
            return RunTestsPredefinedAssemblyTestFindings.None();
        }
    }
}
