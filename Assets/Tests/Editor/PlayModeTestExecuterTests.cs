using System.Linq;
using NUnit.Framework;
using UnityEditor.TestTools.TestRunner.Api;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests for PlayModeTestExecuter
    /// </summary>
    [TestFixture]
    public class PlayModeTestExecuterTests
    {
        /// <summary>
        /// Verifies Domain Reload is forced off when respect is false.
        /// </summary>
        [Test]
        public void ShouldDisableDomainReload_WhenRespectIsFalse_ReturnsTrue()
        {
            Assert.That(RunTestsPlayModeRunOptions.ShouldDisableDomainReload(false), Is.True);
        }

        /// <summary>
        /// Verifies Domain Reload is left to the project settings when respect is true.
        /// </summary>
        [Test]
        public void ShouldDisableDomainReload_WhenRespectIsTrue_ReturnsFalse()
        {
            Assert.That(RunTestsPlayModeRunOptions.ShouldDisableDomainReload(true), Is.False);
        }

        /// <summary>
        /// Test that when filter is null, a filter for all tests is generated
        /// </summary>
        [Test]
        public void CreateUnityFilter_WithNullFilter_ShouldCreateAllTestsFilter()
        {
            // Act
            System.Reflection.MethodInfo createUnityFilterMethod = typeof(PlayModeTestExecuter)
                .GetMethod("CreateUnityFilter", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            
            if (createUnityFilterMethod == null)
            {
                Assert.Fail("CreateUnityFilter method not found");
                return;
            }
            
            Filter unityFilter = (Filter)createUnityFilterMethod.Invoke(null, new object[] { TestMode.PlayMode, null });
            
            // Assert
            Assert.That(unityFilter, Is.Not.Null);
            Assert.That(unityFilter.testMode, Is.EqualTo(TestMode.PlayMode));
            
            // No other filters are set
            Assert.That(unityFilter.testNames, Is.Null);
            Assert.That(unityFilter.groupNames, Is.Null);
        }
        
        /// <summary>
        /// Test that regex filter works correctly
        /// </summary>
        [Test]
        public void CreateUnityFilter_WithRegexFilter_ShouldCreateCorrectFilter()
        {
            // Arrange
            string regexPattern = "Test.*Method";
            TestExecutionFilter filter = TestExecutionFilter.ByClassName(regexPattern);
            
            // Act
            System.Reflection.MethodInfo createUnityFilterMethod = typeof(PlayModeTestExecuter)
                .GetMethod("CreateUnityFilter", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            
            if (createUnityFilterMethod == null)
            {
                Assert.Fail("CreateUnityFilter method not found");
                return;
            }
            // Act
            Filter unityFilter = (Filter)createUnityFilterMethod.Invoke(
                null,
                new object[] { TestMode.PlayMode, filter }
            );

            // Assert
            Assert.That(unityFilter, Is.Not.Null);
            Assert.That(unityFilter.testMode, Is.EqualTo(TestMode.PlayMode));
            // Depending on your implementation choice, verify groupNames:
            // 1) Raw pattern passed through:
            Assert.That(unityFilter.groupNames, Is.EquivalentTo(new[] { regexPattern }));
            // 2) If you anchor–and–escape internally, comment out 1) above and use this:
            // var expected = "^" + System.Text.RegularExpressions.Regex.Escape(regexPattern) + "(\\.|$)";
            // Assert.That(unityFilter.groupNames, Is.EquivalentTo(new[] { expected }));
        }

        /// <summary>
        /// What: a TestNames filter hands every name to Unity's testNames in order and sets no other filter.
        /// </summary>
        [Test]
        public void CreateUnityFilter_WithTestNamesFilter_PassesEveryNameAsTestNames()
        {
            string[] testNames = { "Ns.C.Second", "Ns.C.M(1)", "Ns.FixtureWhoseOneTimeTearDownThrew" };
            TestExecutionFilter filter = TestExecutionFilter.ByTestNames(testNames);
            System.Reflection.MethodInfo createUnityFilterMethod = typeof(PlayModeTestExecuter)
                .GetMethod("CreateUnityFilter", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.That(createUnityFilterMethod, Is.Not.Null, "CreateUnityFilter method not found");

            Filter unityFilter = (Filter)createUnityFilterMethod.Invoke(
                null,
                new object[] { TestMode.EditMode, filter });

            Assert.That(unityFilter.testMode, Is.EqualTo(TestMode.EditMode));
            Assert.That(unityFilter.testNames, Is.EqualTo(testNames));
            Assert.That(unityFilter.groupNames, Is.Null.Or.Empty);
            Assert.That(unityFilter.assemblyNames, Is.Null.Or.Empty);
        }

        /// <summary>
        /// What: an unknown filter type fails, because an empty Unity filter would run
        /// every test.
        /// </summary>
        [Test]
        public void CreateUnityFilter_WithUnknownType_Throws()
        {
            TestExecutionFilter filter = new TestExecutionFilter((TestExecutionFilterType)999, "Smoke");
            System.Reflection.MethodInfo createUnityFilterMethod = typeof(PlayModeTestExecuter)
                .GetMethod("CreateUnityFilter", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.That(createUnityFilterMethod, Is.Not.Null, "CreateUnityFilter method not found");

            Assert.That(
                () => createUnityFilterMethod.Invoke(null, new object[] { TestMode.EditMode, filter }),
                Throws.InnerException.InstanceOf<System.ArgumentOutOfRangeException>());
        }

        /// <summary>
        /// What: a category filter reaches Unity as one filter for the whole category name, plus one for the tests
        /// that have to be named, so that a test matching either runs.
        /// </summary>
        [Test]
        public void CreateUnityFilters_WithCategoryFilter_CombinesTheCategoryWithTheNamedTests()
        {
            TestExecutionFilter filter = TestExecutionFilter.ByCategory("C++ (fast)", new[] { "Ns.C.M" });

            Filter[] unityFilters = PlayModeTestExecuter.CreateUnityFilters(TestMode.PlayMode, filter);

            Assert.That(unityFilters.Length, Is.EqualTo(2));
            Assert.That(unityFilters[0].testMode, Is.EqualTo(TestMode.PlayMode));
            Assert.That(unityFilters[0].categoryNames, Is.EqualTo(new[] { @"^C\+\+\ \(fast\)$" }));
            Assert.That(unityFilters[0].testNames, Is.Null.Or.Empty);
            Assert.That(unityFilters[1].testMode, Is.EqualTo(TestMode.PlayMode));
            Assert.That(unityFilters[1].testNames, Is.EqualTo(new[] { "Ns.C.M" }));
            Assert.That(unityFilters[1].categoryNames, Is.Null.Or.Empty);
        }

        /// <summary>
        /// What: without tests to name, no second filter is made, because a Unity filter without names runs every test.
        /// </summary>
        [Test]
        public void CreateUnityFilters_WithCategoryFilterWithoutNames_MakesOneFilter()
        {
            Filter[] unityFilters = PlayModeTestExecuter.CreateUnityFilters(
                TestMode.EditMode,
                TestExecutionFilter.ByCategory("Smoke", System.Array.Empty<string>()));

            Assert.That(unityFilters.Length, Is.EqualTo(1));
            Assert.That(unityFilters[0].categoryNames, Is.EqualTo(new[] { "^Smoke$" }));
        }

        /// <summary>
        /// What: tests without a category are selected by excluding every other category, which all Test Framework
        /// versions read the same way.
        /// </summary>
        [Test]
        public void CreateUnityFilters_WithUncategorized_ExcludesEveryOtherCategory()
        {
            Filter[] unityFilters = PlayModeTestExecuter.CreateUnityFilters(
                TestMode.EditMode,
                TestExecutionFilter.ByCategory("Uncategorized", System.Array.Empty<string>()));

            Assert.That(unityFilters.Single().categoryNames, Is.EqualTo(new[] { "!^(?!Uncategorized$)" }));
        }
    }
}