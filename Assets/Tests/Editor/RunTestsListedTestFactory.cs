using System;
using System.Linq;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Builds listed tests for fixtures that care about only some of their properties.
    /// </summary>
    internal static class RunTestsListedTestFactory
    {
        internal static RunTestsUnfilteredTestListResult ListOf(params string[] fullNames)
        {
            return RunTestsUnfilteredTestListResult.Success(
                fullNames.Select(fullName => InCategories(fullName)).ToArray());
        }

        internal static RunTestsListedTest InCategories(string fullName, params string[] categories)
        {
            return new RunTestsListedTest(
                fullName,
                "Example.Tests",
                categories,
                Array.Empty<string>(),
                false,
                false,
                Array.Empty<string>(),
                Array.Empty<string>(),
                string.Empty);
        }

        /// <summary>
        /// A test of the fixture in its name, which can run the code of further classes.
        /// </summary>
        internal static RunTestsListedTest InFixture(string fullName, bool isExplicit = false, params string[] moreClasses)
        {
            string fixture = fullName.Substring(0, fullName.LastIndexOf('.'));
            return new RunTestsListedTest(
                fullName,
                "Example.Tests",
                Array.Empty<string>(),
                Array.Empty<string>(),
                isExplicit,
                false,
                Array.Empty<string>(),
                moreClasses.Append(fixture + ", Example.Tests").ToArray(),
                fixture);
        }
    }
}
