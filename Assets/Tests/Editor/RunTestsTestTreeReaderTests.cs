using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using NUnit.Framework.Internal;
using UnityEditor.TestTools.TestRunner.Api;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using NUnitMethodInfo = NUnit.Framework.Interfaces.IMethodInfo;
using NUnitTypeInfo = NUnit.Framework.Interfaces.ITypeInfo;
using TestRunnerMode = UnityEditor.TestTools.TestRunner.Api.TestMode;
using TestRunState = UnityEditor.TestTools.TestRunner.Api.RunState;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which facts about a test are read from Unity's test tree.
    /// </summary>
    public sealed class RunTestsTestTreeReaderTests
    {
        /// <summary>
        /// What: a test reports its assembly by name, its categories and those of its fixture, and every suite around it.
        /// </summary>
        [Test]
        public void ReadTests_ReportsAssemblyCategoriesAndSuitesOfATest()
        {
            FakeTestNode test = new FakeTestNode("Game.Tests.Player.Jump", null) { Categories = new[] { "Smoke" } };

            RunTestsListedTest listed = ReadTests(CreateTree(TestRunState.Runnable, test)).Single();

            Assert.That(listed.FullName, Is.EqualTo("Game.Tests.Player.Jump"));
            Assert.That(listed.Assembly, Is.EqualTo("Game.Tests"));
            Assert.That(listed.Categories, Is.EqualTo(new[] { "Smoke" }));
            Assert.That(listed.SuiteCategories, Is.EqualTo(new[] { "Player" }));
            // The Test Framework's filters read the root as an empty name, not as the product name it has.
            Assert.That(listed.SuiteNames, Is.EqualTo(new[] { string.Empty, "Game.Tests.dll", "Game.Tests.Player" }));
            Assert.That(listed.IsExplicit, Is.False);
            Assert.That(listed.IsIgnored, Is.False);
        }

        /// <summary>
        /// What: a test counts as explicit or ignored when it or the fixture around it is.
        /// </summary>
        [TestCase(TestRunState.Runnable, TestRunState.Explicit, true, false)]
        [TestCase(TestRunState.Explicit, TestRunState.Runnable, true, false)]
        [TestCase(TestRunState.Runnable, TestRunState.Ignored, false, true)]
        [TestCase(TestRunState.Ignored, TestRunState.Runnable, false, true)]
        public void ReadTests_TakesExplicitAndIgnoredFromTheTestAndItsFixture(
            TestRunState fixtureState,
            TestRunState testState,
            bool expectedExplicit,
            bool expectedIgnored)
        {
            FakeTestNode test = new FakeTestNode("Game.Tests.Player.Jump", null) { RunState = testState };

            RunTestsListedTest listed = ReadTests(CreateTree(fixtureState, test)).Single();

            Assert.That(listed.IsExplicit, Is.EqualTo(expectedExplicit));
            Assert.That(listed.IsIgnored, Is.EqualTo(expectedIgnored));
        }

        /// <summary>
        /// What: a test whose name Unity numbered as a duplicate is listed by the name a filter takes.
        /// </summary>
        [Test]
        public void ReadTests_WithNumberedDuplicate_ListsTheNameAFilterTakes()
        {
            FakeTestNode test = new FakeTestNode("Game.Tests.Player.Jump(1 GeneratedTestCase2)", null) { ChildIndex = 2 };

            RunTestsListedTest listed = ReadTests(CreateTree(TestRunState.Runnable, test)).Single();

            Assert.That(listed.FullName, Is.EqualTo("Game.Tests.Player.Jump(1)"));
        }

        /// <summary>
        /// What: a test counts as uncategorized only when it has no category at all; some Test Framework versions
        /// report that next to a category of the assembly.
        /// </summary>
        [TestCase("Tagged,Uncategorized", "Tagged")]
        [TestCase("Uncategorized", "Uncategorized")]
        public void ReadTests_ReportsUncategorizedOnlyWithoutAnotherCategory(string reported, string expected)
        {
            FakeTestNode test = new FakeTestNode("Game.Tests.Player.Jump", null) { Categories = reported.Split(',') };

            RunTestsListedTest listed = ReadTests(CreateTree(TestRunState.Runnable, test)).Single();

            Assert.That(string.Join(",", listed.Categories), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a test reports the classes it runs with, the set-up fixture of its namespace among them, by the
        /// class they are written in, and the name that selects its fixture.
        /// </summary>
        [Test]
        public void ReadTests_ReportsTheClassesAroundATest()
        {
            FakeTestNode test = new FakeTestNode("Game.Tests.Outer+Inner(1).Jump(2)", null);
            FakeTestNode method = new FakeTestNode("Game.Tests.Outer+Inner(1).Jump", new[] { test });
            FakeTestNode fixture = new FakeTestNode("Game.Tests.Outer+Inner(1)", new[] { method })
            {
                TypeInfo = new TypeWrapper(typeof(FakeTestNode))
            };
            FakeTestNode setUp = new FakeTestNode("Game.Tests", new[] { fixture })
            {
                TypeInfo = new TypeWrapper(typeof(RunTestsListedTestFactory))
            };
            FakeTestNode assembly = new FakeTestNode("/build/Game.Tests.dll", new[] { setUp })
            {
                Name = "Game.Tests.dll",
                IsTestAssembly = true
            };

            RunTestsListedTest listed = ReadTests(new FakeTestNode("ProductName", new[] { assembly })).Single();

            Assert.That(listed.Classes, Is.EqualTo(new[]
            {
                "io.github.hatayama.UnityCliLoop.Tests.Editor.RunTestsListedTestFactory, Game.Tests",
                "io.github.hatayama.UnityCliLoop.Tests.Editor.RunTestsTestTreeReaderTests, Game.Tests"
            }));
            Assert.That(listed.FixtureName, Is.EqualTo("Game.Tests.Outer+Inner(1)"));
        }

        /// <summary>
        /// What: a fixture without tests is not listed as a test.
        /// </summary>
        [Test]
        public void ReadTests_WithEmptyFixture_ListsNothing()
        {
            Assert.That(ReadTests(CreateTree(TestRunState.Runnable)), Is.Empty);
        }

        private static IReadOnlyList<RunTestsListedTest> ReadTests(ITestAdaptor root)
        {
            return RunTestsTestTreeReader.ReadTests(root);
        }

        private static FakeTestNode CreateTree(TestRunState fixtureState, params FakeTestNode[] tests)
        {
            FakeTestNode fixture = new FakeTestNode("Game.Tests.Player", tests)
            {
                RunState = fixtureState,
                Categories = new[] { "Player" }
            };
            FakeTestNode assembly = new FakeTestNode("/build/Game.Tests.dll", new[] { fixture })
            {
                Name = "Game.Tests.dll",
                IsTestAssembly = true
            };
            return new FakeTestNode("ProductName", new[] { assembly });
        }

        /// <summary>
        /// A node of a test tree: a test when it has no children list, a suite otherwise.
        /// </summary>
        private sealed class FakeTestNode : ITestAdaptor
        {
            public FakeTestNode(string fullName, FakeTestNode[] children)
            {
                FullName = fullName;
                Name = fullName;
                IsSuite = children != null;
                Children = children ?? Array.Empty<FakeTestNode>();
            }

            public string Name { get; set; }
            public string FullName { get; }
            public bool IsSuite { get; }
            public IEnumerable<ITestAdaptor> Children { get; }
            public string[] Categories { get; set; } = Array.Empty<string>();
            public bool IsTestAssembly { get; set; }
            public TestRunState RunState { get; set; } = TestRunState.Runnable;
            // Unity reports -1 for every test without a duplicate name.
            public int ChildIndex { get; set; } = -1;

            public string Id => FullName;
            public int TestCaseCount => IsSuite ? 0 : 1;
            public bool HasChildren => Children.Any();
            public ITestAdaptor Parent => null;
            public int TestCaseTimeout => 0;
            public NUnitTypeInfo TypeInfo { get; set; }
            public NUnitMethodInfo Method => null;
            public object[] Arguments => Array.Empty<object>();
            public string Description => string.Empty;
            public string SkipReason => string.Empty;
            public string ParentId => string.Empty;
            public string ParentFullName => string.Empty;
            public string UniqueName => FullName;
            public string ParentUniqueName => string.Empty;
            public TestRunnerMode TestMode => TestRunnerMode.EditMode;
        }
    }
}
