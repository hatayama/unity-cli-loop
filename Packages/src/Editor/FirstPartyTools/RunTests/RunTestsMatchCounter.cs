using System;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Finds out from the list of tests, without running any, how many a filter selects.
    /// </summary>
    internal static class RunTestsMatchCounter
    {
        /// <summary>
        /// Counts the tests of a mode that the filter selects. Returns null when Unity gives no list in time, and for a
        /// filter that names its tests, which only the Test Framework matches.
        /// </summary>
        internal static async Task<int?> TryCountAsync(
            UnityCliLoopTestMode testMode,
            TestExecutionFilter filter,
            TestExecutionService executionService,
            CancellationToken ct)
        {
            if (filter.FilterType == TestExecutionFilterType.TestNames)
            {
                return null;
            }

            // Unity gives the list on the main thread only, and callers can come from another one.
            await MainThreadSwitcher.SwitchToMainThread(ct);
            RunTestsUnfilteredTestListResult existing = await executionService.RetrieveUnfilteredTestListAsync(
                testMode,
                TimeSpan.FromMilliseconds(RunTestsConstants.UnfilteredTestListRetrieveTimeoutMilliseconds),
                ct).ConfigureAwait(false);
            return existing.Retrieved ? RunTestsListSelector.Select(existing.Tests, filter).Count : (int?)null;
        }
    }
}
