using System;
using System.Collections.Generic;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A test category and how many tests have it, as reported in run-tests responses.
    /// </summary>
    public sealed class RunTestsCategorySummary
    {
        public string Name { get; }

        public int TestCount { get; }

        public RunTestsCategorySummary(string name, int testCount)
        {
            Name = name;
            TestCount = testCount;
        }

        /// <summary>
        /// The categories of the tests, those with the most tests first. A test counts once for each of its categories.
        /// </summary>
        internal static IReadOnlyList<RunTestsCategorySummary> Summarize(IReadOnlyList<RunTestsListedTest> tests)
        {
            return tests
                .SelectMany(test => test.Categories.Distinct(StringComparer.Ordinal))
                .GroupBy(category => category, StringComparer.Ordinal)
                .Select(group => new RunTestsCategorySummary(group.Key, group.Count()))
                .OrderByDescending(category => category.TestCount)
                .ThenBy(category => category.Name, StringComparer.Ordinal)
                .ToArray();
        }
    }
}
