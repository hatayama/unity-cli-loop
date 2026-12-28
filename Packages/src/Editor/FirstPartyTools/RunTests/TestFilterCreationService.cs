using System;
using System.Text.RegularExpressions;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Turns the --filter-type and --filter-value of a request into the filter of the test run, and refuses
    /// combinations that would run other tests than the caller named or would never finish.
    /// </summary>
    public class TestFilterCreationService
    {
        /// <summary>
        /// Create test execution filter. Returns (filter, errorMessage); exactly one of them is non-null.
        /// </summary>
        /// <param name="filterType">Filter type</param>
        /// <param name="filterValue">Filter value</param>
        /// <returns>Test execution filter, or the message that tells the caller what to change</returns>
        public (TestExecutionFilter filter, string errorMessage) TryCreateFilter(TestFilterType filterType, string filterValue)
        {
            // The type is an unchecked cast from an integer when the request names no enum member.
            if (!Enum.IsDefined(typeof(TestFilterType), filterType))
            {
                return (null, $"Unsupported filter type: {filterType}");
            }

            bool hasValue = !string.IsNullOrWhiteSpace(filterValue);
            if (filterType == TestFilterType.all)
            {
                // Why refuse: running every test would report a result the caller takes for the named tests.
                return hasValue
                    ? (null, CreateValueWithoutTypeMessage(filterValue))
                    : (TestExecutionFilter.All(), null);
            }

            if (!hasValue)
            {
                return (null, CreateMissingValueMessage(filterType));
            }

            if (filterType == TestFilterType.regex)
            {
                return TryCreateRegexFilter(filterValue);
            }

            return (CreateNameFilter(filterType, filterValue), null);
        }

        private static (TestExecutionFilter filter, string errorMessage) TryCreateRegexFilter(string pattern)
        {
            // Why drop the "!": the Test Framework reads it as "exclude" and parses only what follows, so
            // "!*A" is valid as a whole and still breaks the run.
            string parsedPattern = pattern.StartsWith("!", StringComparison.Ordinal) ? pattern.Substring(1) : pattern;
            try
            {
                // Why only construct it: the Test Runner builds the same Regex, and an exception there
                // ends the run without a finished callback.
                _ = new Regex(parsedPattern);
            }
            catch (ArgumentException exception)
            {
                return (null, CreateInvalidPatternMessage(pattern, exception.Message));
            }

            return (TestExecutionFilter.ByClassName(pattern), null);
        }

        private static TestExecutionFilter CreateNameFilter(TestFilterType filterType, string filterValue)
        {
            switch (filterType)
            {
                case TestFilterType.exact:
                    return TestExecutionFilter.ByTestName(filterValue);
                case TestFilterType.assembly:
                    return TestExecutionFilter.ByAssemblyName(filterValue);
                case TestFilterType.@class:
                    return TestExecutionFilter.ByTestClass(filterValue);
                case TestFilterType.category:
                    return TestExecutionFilter.ByCategory(filterValue, Array.Empty<string>());
                default:
                    throw new ArgumentOutOfRangeException(nameof(filterType), filterType, "Not a name filter.");
            }
        }

        private static string CreateValueWithoutTypeMessage(string filterValue)
        {
            return $"--filter-value '{filterValue}' has no effect with --filter-type all, which is the default, so no tests were run. " +
                "Add --filter-type exact, regex, assembly, class, or category to run only the matching tests, or drop --filter-value to run every test.";
        }

        private static string CreateMissingValueMessage(TestFilterType filterType)
        {
            return $"--filter-type {filterType} needs a --filter-value: {DescribeExpectedValue(filterType)}. " +
                "To run every test, use --filter-type all.";
        }

        private static string DescribeExpectedValue(TestFilterType filterType)
        {
            switch (filterType)
            {
                case TestFilterType.exact:
                    return "a full test name (e.g. MyGame.Tests.PlayerTests.Jump_AddsVelocity)";
                case TestFilterType.regex:
                    return @"a .NET regular expression for full test names (e.g. ^MyGame\.Tests\.)";
                case TestFilterType.assembly:
                    return "a test assembly name (e.g. MyGame.Tests)";
                case TestFilterType.@class:
                    return "a test class name (e.g. PlayerTests or MyGame.Tests.PlayerTests)";
                case TestFilterType.category:
                    return "the name of a test category (uloop run-tests --list-only names the categories that exist)";
                default:
                    throw new ArgumentOutOfRangeException(nameof(filterType), filterType, "Takes no filter value.");
            }
        }

        private static string CreateInvalidPatternMessage(string pattern, string reason)
        {
            return $"--filter-value '{pattern}' is not a valid .NET regular expression: {reason} " +
                "Correct the pattern, or use --filter-type class or exact to match a name literally.";
        }
    }
}
