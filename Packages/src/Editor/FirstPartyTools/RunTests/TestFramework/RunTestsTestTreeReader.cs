#if ULOOP_HAS_TEST_FRAMEWORK
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor.TestTools.TestRunner.Api;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads the leaf tests out of Unity's test tree, each with what it takes over from the suites around it.
    /// </summary>
    internal static class RunTestsTestTreeReader
    {
        internal static IReadOnlyList<RunTestsListedTest> ReadTests(ITestAdaptor root)
        {
            List<RunTestsListedTest> tests = new List<RunTestsListedTest>();
            foreach (ITestAdaptor child in root.Children ?? Enumerable.Empty<ITestAdaptor>())
            {
                CollectLeafTests(child, RunTestsSuiteContext.Root, tests);
            }

            return tests;
        }

        private static void CollectLeafTests(
            ITestAdaptor node,
            RunTestsSuiteContext context,
            List<RunTestsListedTest> tests)
        {
            if (!node.IsSuite)
            {
                tests.Add(context.CreateTest(node));
                return;
            }

            RunTestsSuiteContext childContext = context.Enter(node);
            foreach (ITestAdaptor child in node.Children ?? Enumerable.Empty<ITestAdaptor>())
            {
                CollectLeafTests(child, childContext, tests);
            }
        }

        /// <summary>
        /// What a test takes over from the suites that contain it.
        /// </summary>
        private sealed class RunTestsSuiteContext
        {
            // Why an empty name: the tree gives the root the product name, but the Test Framework's filters read
            // its name as empty, and a pattern that matches the empty name selects every test.
            internal static readonly RunTestsSuiteContext Root =
                new RunTestsSuiteContext(string.Empty, new[] { string.Empty }, Array.Empty<string>(), false, false);

            private readonly string _assembly;
            private readonly string[] _suiteNames;
            private readonly string[] _suiteCategories;
            private readonly bool _isExplicit;
            private readonly bool _isIgnored;

            private RunTestsSuiteContext(
                string assembly,
                string[] suiteNames,
                string[] suiteCategories,
                bool isExplicit,
                bool isIgnored)
            {
                _assembly = assembly;
                _suiteNames = suiteNames;
                _suiteCategories = suiteCategories;
                _isExplicit = isExplicit;
                _isIgnored = isIgnored;
            }

            internal RunTestsSuiteContext Enter(ITestAdaptor suite)
            {
                // Why the short name for an assembly: its full name is the path of the dll, while the
                // Test Framework's name filters compare the file name.
                string suiteName = suite.IsTestAssembly
                    ? Path.GetFileName(suite.Name)
                    : SerializableTestResultConverter.ToFilterName(suite);
                return new RunTestsSuiteContext(
                    suite.IsTestAssembly ? Path.GetFileNameWithoutExtension(suiteName) : _assembly,
                    _suiteNames.Append(suiteName).ToArray(),
                    suite.Categories,
                    _isExplicit || suite.RunState == RunState.Explicit,
                    _isIgnored || suite.RunState == RunState.Ignored);
            }

            internal RunTestsListedTest CreateTest(ITestAdaptor test)
            {
                return new RunTestsListedTest(
                    SerializableTestResultConverter.ToFilterName(test),
                    _assembly,
                    ReadCategories(test),
                    _suiteCategories,
                    _isExplicit || test.RunState == RunState.Explicit,
                    _isIgnored || test.RunState == RunState.Ignored,
                    _suiteNames);
            }

            // Some Test Framework versions report "Uncategorized" next to a category that the test takes over from
            // its assembly or from its parameterized method's fixture.
            private static string[] ReadCategories(ITestAdaptor test)
            {
                string[] categories = test.Categories
                    .Where(category => category != RunTestsConstants.UncategorizedName)
                    .ToArray();
                return categories.Length > 0 ? categories : test.Categories;
            }
        }
    }
}
#endif
