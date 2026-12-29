using System;
using System.Collections.Generic;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One test that exists in a test mode, as Unity describes it without running it.
    /// </summary>
    internal sealed class RunTestsListedTest
    {
        /// <summary>
        /// The name that --filter-type exact takes to run this test.
        /// </summary>
        public string FullName { get; }

        /// <summary>
        /// Name of the assembly the test is compiled into, without the file extension.
        /// </summary>
        public string Assembly { get; }

        /// <summary>
        /// Categories of the test, including those of its fixture and assembly.
        /// </summary>
        public IReadOnlyList<string> Categories { get; }

        /// <summary>
        /// Categories that the test takes over from the suites around it.
        /// </summary>
        public IReadOnlyList<string> SuiteCategories { get; }

        /// <summary>
        /// Whether the test, or a suite that contains it, runs only when a filter names it.
        /// </summary>
        public bool IsExplicit { get; }

        /// <summary>
        /// Whether the test, or a suite that contains it, is marked to be skipped.
        /// </summary>
        public bool IsIgnored { get; }

        /// <summary>
        /// Names of the assembly, namespaces, and fixtures that contain the test. A filter that matches
        /// one of them selects the test too.
        /// </summary>
        public IReadOnlyList<string> SuiteNames { get; }

        /// <summary>
        /// The classes whose code runs with the test: its fixture and the set-up fixtures around it, each as
        /// "Namespace.Class, Assembly".
        /// </summary>
        public IReadOnlyList<string> Classes { get; }

        /// <summary>
        /// The name that --filter-type exact takes to run the fixture of the test.
        /// </summary>
        public string FixtureName { get; }

        public RunTestsListedTest(
            string fullName,
            string assembly,
            IReadOnlyList<string> categories,
            IReadOnlyList<string> suiteCategories,
            bool isExplicit,
            bool isIgnored,
            IReadOnlyList<string> suiteNames,
            IReadOnlyList<string> classes,
            string fixtureName)
        {
            if (string.IsNullOrEmpty(fullName))
            {
                throw new ArgumentException("A listed test needs a name.", nameof(fullName));
            }

            FullName = fullName;
            Assembly = assembly ?? throw new ArgumentNullException(nameof(assembly));
            Categories = categories ?? throw new ArgumentNullException(nameof(categories));
            SuiteCategories = suiteCategories ?? throw new ArgumentNullException(nameof(suiteCategories));
            IsExplicit = isExplicit;
            IsIgnored = isIgnored;
            SuiteNames = suiteNames ?? throw new ArgumentNullException(nameof(suiteNames));
            Classes = classes ?? throw new ArgumentNullException(nameof(classes));
            FixtureName = fixtureName ?? throw new ArgumentNullException(nameof(fixtureName));
        }

        /// <summary>
        /// Whether a filter on names selects the test.
        /// </summary>
        // Why the suites too: a run whose filter matches a fixture or a namespace runs every test inside it.
        public bool AnyNameMatches(Func<string, bool> matches)
        {
            return matches(FullName) || SuiteNames.Any(matches);
        }
    }
}
