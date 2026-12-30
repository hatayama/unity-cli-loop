using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The tests that a change can affect, found by the classes it can affect.
    /// </summary>
    internal sealed class RunTestsAffectedSelection
    {
        /// <summary>
        /// The tests of the requested mode.
        /// </summary>
        public IReadOnlyList<RunTestsListedTest> Tests { get; }

        public RunTestsAffectedTests Report { get; }

        /// <summary>
        /// Whether the requested mode has a test at all. The explicit ones, which the counts leave out, are tests too.
        /// </summary>
        public bool ModeHasTests { get; }

        public bool OtherModeHasTests { get; }

        private RunTestsAffectedSelection(
            IReadOnlyList<RunTestsListedTest> tests,
            RunTestsAffectedTests report,
            bool modeHasTests,
            bool otherModeHasTests)
        {
            Tests = tests;
            Report = report;
            ModeHasTests = modeHasTests;
            OtherModeHasTests = otherModeHasTests;
        }

        /// <summary>
        /// Selects among the tests that exist. Returns (selection, errorMessage); exactly one of them is non-null.
        /// Call on the main thread.
        /// </summary>
        internal static async Task<(RunTestsAffectedSelection selection, string errorMessage)> TryCreateAsync(
            RunTestsSchema parameters,
            TestExecutionService executionService,
            CancellationToken ct)
        {
            if (parameters.FilterType != TestFilterType.all || parameters.RerunFailed)
            {
                throw new ArgumentException(
                    "AffectedClasses selects the tests and takes no other filter.",
                    nameof(parameters));
            }

            UnityCliLoopTestMode otherMode = RunTestsTestModes.GetOther(parameters.TestMode);
            TimeSpan timeout = TimeSpan.FromSeconds(parameters.TimeoutSeconds);
            RunTestsUnfilteredTestListResult requested = await executionService
                .RetrieveUnfilteredTestListAsync(parameters.TestMode, timeout, ct)
                .ConfigureAwait(false);
            if (!requested.Retrieved)
            {
                return (null, DescribeMissingList(parameters.TestMode, parameters.TimeoutSeconds));
            }

            // The first list can resume this off-thread, and Unity gives the second one on the main thread only.
            await MainThreadSwitcher.SwitchToMainThread(ct);
            RunTestsUnfilteredTestListResult other = await executionService
                .RetrieveUnfilteredTestListAsync(otherMode, timeout, ct)
                .ConfigureAwait(false);
            if (!other.Retrieved)
            {
                return (null, DescribeMissingList(otherMode, parameters.TimeoutSeconds));
            }

            return (Create(requested.Tests, other.Tests, parameters.AffectedClasses), null);
        }

        private static string DescribeMissingList(UnityCliLoopTestMode testMode, int timeoutSeconds)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                RunTestsConstants.TestListNotRetrievedMessageFormat,
                testMode,
                timeoutSeconds);
        }

        internal static RunTestsAffectedSelection Create(
            IReadOnlyList<RunTestsListedTest> tests,
            IReadOnlyList<RunTestsListedTest> otherModeTests,
            IReadOnlyCollection<string> affectedClasses)
        {
            HashSet<string> affected = new HashSet<string>(affectedClasses, StringComparer.Ordinal);
            RunTestsListedTest[] runnable = SelectRunnable(tests);
            RunTestsListedTest[] selected = SelectAffected(runnable, affected);
            RunTestsListedTest[] selectedInOtherMode = SelectAffected(SelectRunnable(otherModeTests), affected);
            string[] classes = selected
                .Concat(selectedInOtherMode)
                .SelectMany(test => test.Classes)
                .Where(affected.Contains)
                .Distinct()
                .ToArray();
            return new RunTestsAffectedSelection(
                selected,
                new RunTestsAffectedTests(selected.Length, runnable.Length, selectedInOtherMode.Length, classes),
                tests.Count > 0,
                otherModeTests.Count > 0);
        }

        /// <summary>
        /// The filter that runs the selected tests, of which there must be one.
        /// </summary>
        internal TestExecutionFilter CreateFilter()
        {
            if (Tests.Count == Report.TotalCount)
            {
                return TestExecutionFilter.All();
            }

            // Why fixtures and not tests: the Test Framework compares each test with each name, so naming
            // thousands of tests takes minutes to start.
            return TestExecutionFilter.ByTestNames(Tests.Select(test => test.FixtureName).Distinct().ToArray());
        }

        // An explicit test runs only when a filter names it.
        private static RunTestsListedTest[] SelectRunnable(IEnumerable<RunTestsListedTest> tests)
        {
            return tests.Where(test => !test.IsExplicit).ToArray();
        }

        private static RunTestsListedTest[] SelectAffected(
            IEnumerable<RunTestsListedTest> tests,
            HashSet<string> affectedClasses)
        {
            return tests.Where(test => test.Classes.Any(affectedClasses.Contains)).ToArray();
        }
    }
}
