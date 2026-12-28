using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Selects from the listed tests those that a run with the same filter would select.
    /// </summary>
    // Why it repeats the Test Framework's matching: the public API lists the tests of a mode without a
    // filter, and applies a filter only when it runs them.
    internal static class RunTestsListSelector
    {
        internal static IReadOnlyList<RunTestsListedTest> Select(
            IReadOnlyList<RunTestsListedTest> tests,
            TestExecutionFilter filter)
        {
            if (filter.FilterType == TestExecutionFilterType.All)
            {
                return tests;
            }

            if (filter.FilterType == TestExecutionFilterType.Category)
            {
                return RunTestsCategorySelection.Create(tests, filter.FilterValue).Tests;
            }

            // The Test Framework reads a leading "!" as "every test but these".
            bool excludesMatches = filter.FilterValue.StartsWith("!", StringComparison.Ordinal);
            string value = excludesMatches ? filter.FilterValue.Substring(1) : filter.FilterValue;
            Func<RunTestsListedTest, bool> matches = CreateMatcher(filter.FilterType, value);
            return tests.Where(test => matches(test) != excludesMatches).ToArray();
        }

        private static Func<RunTestsListedTest, bool> CreateMatcher(TestExecutionFilterType filterType, string value)
        {
            switch (filterType)
            {
                case TestExecutionFilterType.Exact:
                    return test => test.AnyNameMatches(name => string.Equals(name, value, StringComparison.Ordinal));
                case TestExecutionFilterType.Regex:
                    Regex namePattern = new Regex(value);
                    return test => test.AnyNameMatches(namePattern.IsMatch);
                case TestExecutionFilterType.AssemblyName:
                    return test => string.Equals(test.Assembly, value, StringComparison.OrdinalIgnoreCase);
                default:
                    throw new ArgumentOutOfRangeException(nameof(filterType), filterType, "Cannot select listed tests.");
            }
        }
    }
}
