#if ULOOP_HAS_TEST_FRAMEWORK
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Lists the leaf tests of a TestMode with no filter via TestRunnerApi.RetrieveTestList.
    /// </summary>
    internal static class RunTestsUnfilteredTestListRetriever
    {
        internal static async Task<RunTestsUnfilteredTestListResult> RetrieveAsync(
            UnityCliLoopTestMode testMode,
            TimeSpan timeout,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Debug.Assert(
                MainThreadSwitcher.IsMainThread,
                "RetrieveTestList must run on the main thread because TestRunnerApi is a Unity API.");

            TestMode unityTestMode = testMode == UnityCliLoopTestMode.PlayMode
                ? TestMode.PlayMode
                : TestMode.EditMode;

            TaskCompletionSource<ITestAdaptor> taskCompletionSource =
                new TaskCompletionSource<ITestAdaptor>(TaskCreationOptions.RunContinuationsAsynchronously);
            TestRunnerApi testRunnerApi = ScriptableObject.CreateInstance<TestRunnerApi>();
            IReadOnlyList<RunTestsListedTest> tests = null;
            try
            {
                testRunnerApi.RetrieveTestList(
                    unityTestMode,
                    adaptor => taskCompletionSource.TrySetResult(adaptor));
                Task timeoutTask = Task.Delay(timeout, ct);
                await Task.WhenAny(taskCompletionSource.Task, timeoutTask).ConfigureAwait(false);
                if (ct.IsCancellationRequested)
                {
                    ct.ThrowIfCancellationRequested();
                }

                if (taskCompletionSource.Task.Status == TaskStatus.RanToCompletion)
                {
                    ITestAdaptor root = await taskCompletionSource.Task.ConfigureAwait(false);
                    if (root != null)
                    {
                        tests = RunTestsTestTreeReader.ReadTests(root);
                    }
                }
            }
            finally
            {
                await MainThreadSwitcher.SwitchToMainThread(CancellationToken.None);
                UnityEngine.Object.DestroyImmediate(testRunnerApi);
            }

            if (tests == null)
            {
                return RunTestsUnfilteredTestListResult.NotRetrieved();
            }

            return RunTestsUnfilteredTestListResult.Success(tests);
        }
    }
}
#endif
