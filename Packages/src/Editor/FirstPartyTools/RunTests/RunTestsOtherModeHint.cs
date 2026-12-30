using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Points a caller whose request missed the tests of the other mode to them.
    /// </summary>
    internal static class RunTestsOtherModeHint
    {
        // Format: mode of the request, what none of its tests does, number of tests in the other mode, that mode.
        private const string MatchingTestsMessageFormat =
            "No {0} test {1}, but {2} {3} test(s) do: pass --test-mode {3}, or --test-mode All for both modes.";

        // Format: the other mode, CompletedAt of its recorded run, number of recorded targets.
        private const string RecordedFailuresMessageFormat =
            "The {0} run completed at {1} had {2} failed or inconclusive test(s): pass --test-mode {0} to rerun them.";

        /// <summary>
        /// Creates the message for a request that selected no test, when the same filter selects tests of the other
        /// mode. Null when it selects none there either, when Unity cannot list them, and when the command covers that
        /// mode anyway.
        /// </summary>
        internal static async Task<string> TryCreateAsync(
            RunTestsSchema parameters,
            TestExecutionFilter filter,
            TestExecutionService executionService,
            CancellationToken ct)
        {
            if (parameters.CoversOtherMode)
            {
                return null;
            }

            UnityCliLoopTestMode otherMode = RunTestsTestModes.GetOther(parameters.TestMode);
            int? matchCount = await RunTestsMatchCounter.TryCountAsync(otherMode, filter, executionService, ct)
                .ConfigureAwait(false);
            if (matchCount == null || matchCount == 0)
            {
                return null;
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                MatchingTestsMessageFormat,
                parameters.TestMode,
                filter.FilterType == TestExecutionFilterType.All ? "exists" : "matches the filter",
                matchCount,
                otherMode);
        }

        /// <summary>
        /// Adds the failures that are recorded for the other mode to the message of a rerun; leaves the message as it is
        /// when there are none.
        /// </summary>
        // Why say it: a caller that ran both modes and reruns without naming one gets only EditMode, and would take the
        // answer for the state of both.
        internal static string AppendRecordedFailures(
            string message,
            UnityCliLoopTestMode testMode,
            RunTestsLastRunRecordStore store)
        {
            UnityCliLoopTestMode otherMode = RunTestsTestModes.GetOther(testMode);
            RunTestsLastRunRecordReadResult read = store.Read(otherMode);
            if (read.Status != RunTestsLastRunRecordReadStatus.Found || read.Record.RerunTargets.Length == 0)
            {
                return message;
            }

            string separator = message.EndsWith(".", StringComparison.Ordinal) ? " " : ". ";
            return message + separator + string.Format(
                CultureInfo.InvariantCulture,
                RecordedFailuresMessageFormat,
                otherMode,
                read.Record.CompletedAt,
                read.Record.RerunTargets.Length);
        }
    }
}
