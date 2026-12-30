using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The answer of run-tests --list-only: which tests exist, without the result fields of a run.
    /// </summary>
    public sealed class RunTestsListResponse : UnityCliLoopToolResponse
    {
        // Format: number of tests, TestMode.
        private const string ListedMessageFormat = "Listed {0} {1} test(s); none were run.";

        // Format: TestMode.
        private const string NoTestsMessageFormat =
            "No {0} tests exist in this project. Run uloop run-tests without --list-only to see which test assembly setup is missing.";

        /// <summary>
        /// Listed, NothingAffected, NoTestsFound, or ExecutionFailed; ReadyToRun for a CheckOnly request that nothing refuses.
        /// </summary>
        public string Status { get; }

        public string Message { get; }

        /// <summary>
        /// How many tests exist under the filter.
        /// </summary>
        public int TestCount { get; }

        /// <summary>
        /// Categories of the listed tests, those with the most tests first, capped at CategoriesLimit.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RunTestsCategorySummary[] Categories { get; private set; }

        /// <summary>
        /// The first full names, capped at UnfilteredTestNamesLimit.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string[] TestNames { get; private set; }

        /// <summary>
        /// Path of the JSON file with every listed test.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string ListPath { get; private set; }

        /// <summary>
        /// The filter type that matched nothing.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string FilterType { get; private set; }

        /// <summary>
        /// The filter value that matched nothing.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string FilterValue { get; private set; }

        /// <summary>
        /// How many tests exist without the filter that matched nothing.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? UnfilteredTestCount { get; private set; }

        /// <summary>
        /// The first tests that exist without the filter that matched nothing.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<string> UnfilteredTestNames { get; private set; }

        /// <summary>
        /// The categories that exist without the category filter that matched nothing.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RunTestsCategorySummary[] UnfilteredCategories { get; private set; }

        /// <summary>
        /// How the request's AffectedClasses match the existing tests, for the CLI that sent them.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RunTestsAffectedTests AffectedTests { get; internal set; }

        private RunTestsListResponse(bool success, string status, string message, int testCount)
        {
            Success = success;
            Status = status;
            Message = message;
            TestCount = testCount;
        }

        internal static RunTestsListResponse CreateListed(
            UnityCliLoopTestMode testMode,
            IReadOnlyList<RunTestsListedTest> tests,
            IReadOnlyList<RunTestsCategorySummary> categories,
            string listPath)
        {
            string message = string.Format(CultureInfo.InvariantCulture, ListedMessageFormat, tests.Count, testMode)
                + DescribeCutOffs(tests.Count, categories.Count);
            return new RunTestsListResponse(true, RunTestsExecutionStatus.Listed, message, tests.Count)
            {
                Categories = categories.Take(RunTestsConstants.CategoriesLimit).ToArray(),
                TestNames = tests.Take(RunTestsConstants.UnfilteredTestNamesLimit).Select(test => test.FullName).ToArray(),
                ListPath = listPath
            };
        }

        internal static RunTestsListResponse CreateNoTests(UnityCliLoopTestMode testMode)
        {
            return new RunTestsListResponse(
                false,
                RunTestsExecutionStatus.NoTestsFound,
                string.Format(CultureInfo.InvariantCulture, NoTestsMessageFormat, testMode),
                0);
        }

        internal static RunTestsListResponse CreateTestsInOtherMode(string otherModeHint)
        {
            return new RunTestsListResponse(false, RunTestsExecutionStatus.NoTestsFound, otherModeHint, 0);
        }

        internal static RunTestsListResponse CreateFilterMiss(RunTestsUnfilteredFilterEcho echo)
        {
            return new RunTestsListResponse(false, RunTestsExecutionStatus.NoTestsFound, echo.Notice, 0)
            {
                FilterType = echo.FilterType,
                FilterValue = echo.FilterValue,
                UnfilteredTestCount = echo.UnfilteredTestCount,
                UnfilteredTestNames = echo.UnfilteredTestNames,
                UnfilteredCategories = echo.UnfilteredCategories
            };
        }

        internal static RunTestsListResponse CreateNothingAffected(UnityCliLoopTestMode testMode)
        {
            return new RunTestsListResponse(
                true,
                RunTestsExecutionStatus.NothingAffected,
                string.Format(CultureInfo.InvariantCulture, RunTestsResponse.NothingAffectedMessageFormat, testMode),
                0);
        }

        private static string DescribeCutOffs(int testCount, int categoryCount)
        {
            List<string> cutOffs = new List<string>();
            if (testCount > RunTestsConstants.UnfilteredTestNamesLimit)
            {
                cutOffs.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "TestNames has the first {0}",
                    RunTestsConstants.UnfilteredTestNamesLimit));
            }

            if (categoryCount > RunTestsConstants.CategoriesLimit)
            {
                cutOffs.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Categories has the {0} largest of {1}",
                    RunTestsConstants.CategoriesLimit,
                    categoryCount));
            }

            if (cutOffs.Count == 0)
            {
                return string.Empty;
            }

            return " " + string.Join(" and ", cutOffs) + "; the file at ListPath has all of them.";
        }

        /// <summary>
        /// The answer to a CheckOnly request that nothing refuses.
        /// </summary>
        internal static RunTestsListResponse CreateReadyToRun()
        {
            return new RunTestsListResponse(
                true,
                RunTestsExecutionStatus.ReadyToRun,
                "Nothing keeps the tests from being listed.",
                0);
        }

        internal static RunTestsListResponse CreateFailure(string message)
        {
            return new RunTestsListResponse(false, RunTestsExecutionStatus.ExecutionFailed, message, 0);
        }
    }
}
