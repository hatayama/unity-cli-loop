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
                    return test => AnyNameMatches(test, name => string.Equals(name, value, StringComparison.Ordinal));
                case TestExecutionFilterType.Regex:
                    Regex namePattern = new Regex(value);
                    return test => AnyNameMatches(test, namePattern.IsMatch);
                case TestExecutionFilterType.AssemblyName:
                    return test => string.Equals(test.Assembly, value, StringComparison.OrdinalIgnoreCase);
                case TestExecutionFilterType.Category:
                    Regex categoryPattern = new Regex(value);
                    return test => test.Categories.Any(categoryPattern.IsMatch);
                default:
                    throw new ArgumentOutOfRangeException(nameof(filterType), filterType, "Cannot select listed tests.");
            }
        }

        // Why the suites too: a run whose filter matches a fixture or a namespace runs every test inside it.
        private static bool AnyNameMatches(RunTestsListedTest test, Func<string, bool> matches)
        {
            return matches(test.FullName) || test.SuiteNames.Any(matches);
        }
    }
}
