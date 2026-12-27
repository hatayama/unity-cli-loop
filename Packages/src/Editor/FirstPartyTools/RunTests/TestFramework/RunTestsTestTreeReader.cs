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
            CollectLeafTests(root, RunTestsSuiteContext.Root, tests);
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
            internal static readonly RunTestsSuiteContext Root =
                new RunTestsSuiteContext(string.Empty, Array.Empty<string>(), false, false);

            private readonly string _assembly;
            private readonly string[] _suiteNames;
            private readonly bool _isExplicit;
            private readonly bool _isIgnored;

            private RunTestsSuiteContext(string assembly, string[] suiteNames, bool isExplicit, bool isIgnored)
            {
                _assembly = assembly;
                _suiteNames = suiteNames;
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
                    _isExplicit || suite.RunState == RunState.Explicit,
                    _isIgnored || suite.RunState == RunState.Ignored);
            }

            internal RunTestsListedTest CreateTest(ITestAdaptor test)
            {
                return new RunTestsListedTest(
                    SerializableTestResultConverter.ToFilterName(test),
                    _assembly,
                    test.Categories,
                    _isExplicit || test.RunState == RunState.Explicit,
                    _isIgnored || test.RunState == RunState.Ignored,
                    _suiteNames);
            }
        }
    }
}
#endif
