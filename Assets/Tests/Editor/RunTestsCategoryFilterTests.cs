using System.Text.RegularExpressions;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Test fixture that verifies which category names the run-tests category filter selects.
    /// </summary>
    public sealed class RunTestsCategoryFilterTests
    {
        /// <summary>
        /// Verifies the filter selects the named category and no other one: the Test Framework reads a
        /// category as an unanchored regex, where a leading "!" means every category but this one.
        /// </summary>
        [TestCase("Smoke", "Smoke", true)]
        [TestCase("Smoke", "SmokeSlow", false)]
        [TestCase("Smoke", "NoSmoke", false)]
        [TestCase("Smoke", "smoke", false)]
        [TestCase("C++ (fast)", "C++ (fast)", true)]
        [TestCase("Net.Http", "NetXHttp", false)]
        [TestCase("!Slow", "!Slow", true)]
        [TestCase("!Slow", "Fast", false)]
        public void TryCreateFilter_WithCategoryType_SelectsOnlyTheNamedCategory(
            string filterValue,
            string category,
            bool expected)
        {
            (TestExecutionFilter filter, string errorMessage) =
                new TestFilterCreationService().TryCreateFilter(TestFilterType.category, filterValue);

            Assert.That(errorMessage, Is.Null);
            Assert.That(filter.FilterType, Is.EqualTo(TestExecutionFilterType.Category));
            Assert.That(filter.FilterValue, Does.Not.StartWith("!"));
            Assert.That(Regex.IsMatch(category, filter.FilterValue), Is.EqualTo(expected));
        }
    }
}
