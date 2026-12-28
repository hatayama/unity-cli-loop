using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What a response reports about a filter that matched no test: the filter, how many tests exist
    /// without it, and names to compare its value against.
    /// </summary>
    internal sealed class RunTestsUnfilteredFilterEcho
    {
        public string FilterType { get; }

        public string FilterValue { get; }

        public int UnfilteredTestCount { get; }

        /// <summary>
        /// The first names of the existing tests; null for a category filter.
        /// </summary>
        public List<string> UnfilteredTestNames { get; }

        /// <summary>
        /// The categories of the existing tests; null for every filter but a category filter.
        /// </summary>
        public RunTestsCategorySummary[] UnfilteredCategories { get; }

        /// <summary>
        /// The sentence that tells the caller which field to compare the filter value against.
        /// </summary>
        public string Notice { get; }

        private RunTestsUnfilteredFilterEcho(
            TestFilterType filterType,
            string filterValue,
            int unfilteredTestCount,
            List<string> unfilteredTestNames,
            RunTestsCategorySummary[] unfilteredCategories,
            string comparisonHint)
        {
            FilterType = filterType.ToString();
            FilterValue = filterValue;
            UnfilteredTestCount = unfilteredTestCount;
            UnfilteredTestNames = unfilteredTestNames;
            UnfilteredCategories = unfilteredCategories;
            Notice = string.Format(
                CultureInfo.InvariantCulture,
                RunTestsConstants.NoTestsMatchedFilterMessageFormat,
                FilterType,
                filterValue,
                unfilteredTestCount,
                comparisonHint);
        }

        internal static RunTestsUnfilteredFilterEcho Create(
            TestFilterType filterType,
            string filterValue,
            IReadOnlyList<RunTestsListedTest> unfilteredTests)
        {
            Debug.Assert(filterType != TestFilterType.all, "an unfiltered request has no filter to echo");
            Debug.Assert(unfilteredTests != null, "unfilteredTests must not be null");

            // Why categories instead of names: a test name does not show which categories it has.
            if (filterType == TestFilterType.category)
            {
                IReadOnlyList<RunTestsCategorySummary> categories = RunTestsCategorySummary.Summarize(unfilteredTests);
                return new RunTestsUnfilteredFilterEcho(
                    filterType,
                    filterValue,
                    unfilteredTests.Count,
                    null,
                    categories.Take(RunTestsConstants.CategoriesLimit).ToArray(),
                    DescribeCategories(categories.Count));
            }

            List<string> names = unfilteredTests
                .Take(RunTestsConstants.UnfilteredTestNamesLimit)
                .Select(test => test.FullName)
                .ToList();
            return new RunTestsUnfilteredFilterEcho(
                filterType,
                filterValue,
                unfilteredTests.Count,
                names,
                null,
                RunTestsConstants.CompareTestNamesHint);
        }

        internal static void ApplyIfRetrieved(
            RunTestsResponse response,
            TestFilterType filterType,
            string filterValue,
            RunTestsUnfilteredTestListResult result)
        {
            Debug.Assert(response != null, "response must not be null");
            Debug.Assert(result != null, "result must not be null");
            if (!response.NoTestsFound || filterType == TestFilterType.all || !result.Retrieved)
            {
                return;
            }

            RunTestsUnfilteredFilterEcho echo = Create(filterType, filterValue ?? string.Empty, result.Tests);
            response.FilterType = echo.FilterType;
            response.FilterValue = echo.FilterValue;
            response.UnfilteredTestNames = echo.UnfilteredTestNames;
            response.UnfilteredCategories = echo.UnfilteredCategories;
            response.UnfilteredTestCount = echo.UnfilteredTestCount;
            // Why a period first: the no-tests message has no terminator, so the sentences would fuse.
            response.Message = response.Message + ". " + echo.Notice;
        }

        private static string DescribeCategories(int categoryCount)
        {
            if (categoryCount <= RunTestsConstants.CategoriesLimit)
            {
                return RunTestsConstants.CompareCategoriesHint;
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                RunTestsConstants.CompareLargestCategoriesHintFormat,
                RunTestsConstants.CategoriesLimit,
                categoryCount);
        }
    }
}
