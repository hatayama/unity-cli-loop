using System;
using System.Collections.Generic;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The tests that a category selects, and those of them that a run has to name to get them in every
    /// Test Framework version.
    /// </summary>
    // Why not name them all: the Test Framework compares each test with each name, so naming thousands of tests
    // takes minutes to start.
    internal sealed class RunTestsCategorySelection
    {
        public IReadOnlyList<RunTestsListedTest> Tests { get; }

        /// <summary>
        /// Full names of the tests that a category filter alone may leave out.
        /// </summary>
        public string[] NamesToAdd { get; }

        private RunTestsCategorySelection(IReadOnlyList<RunTestsListedTest> tests, string[] namesToAdd)
        {
            Tests = tests;
            NamesToAdd = namesToAdd;
        }

        internal static RunTestsCategorySelection Create(IReadOnlyList<RunTestsListedTest> tests, string category)
        {
            HashSet<string> namesToAdd = new HashSet<string>(
                tests
                    .Where(test => test.Categories.Contains(category) && CategoryFilterMayMiss(test, category))
                    .Select(test => test.FullName),
                StringComparer.Ordinal);
            // Why more than the category: a name also selects other tests with that name, such as a second test
            // case with the same arguments.
            RunTestsListedTest[] selected = tests
                .Where(test => test.Categories.Contains(category) || test.AnyNameMatches(namesToAdd.Contains))
                .ToArray();
            return new RunTestsCategorySelection(selected, namesToAdd.ToArray());
        }

        private static bool CategoryFilterMayMiss(RunTestsListedTest test, string category)
        {
            // An explicit test runs only when the filter matches the test itself. Not every Test Framework version
            // sees the category of its fixture there, and the exclusion that selects tests without one never does.
            if (test.IsExplicit)
            {
                return true;
            }

            // The oldest supported Test Framework ignores a test's own category when its fixture has any.
            return test.SuiteCategories.Count > 0 && !test.SuiteCategories.Contains(category);
        }
    }
}
