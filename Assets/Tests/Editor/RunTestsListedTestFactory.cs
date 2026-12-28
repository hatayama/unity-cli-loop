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
            return new RunTestsListedTest(fullName, "Example.Tests", categories, Array.Empty<string>(), false, false, Array.Empty<string>());
        }
    }
}
