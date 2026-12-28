using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Type of test execution filter.
    /// </summary>
    public enum TestExecutionFilterType
    {
        /// <summary>
        /// Run all tests without any filter.
        /// </summary>
        All,
        
        /// <summary>
        /// Filter by exact test method name (complete match).
        /// </summary>
        Exact,
        
        /// <summary>
        /// Filter by regex pattern (class name or namespace).
        /// </summary>
        Regex,
        
        /// <summary>
        /// Filter by assembly name.
        /// </summary>
        AssemblyName,

        /// <summary>
        /// Runs the tests whose full name equals any of FilterValues; used by --rerun-failed.
        /// </summary>
        TestNames,

        /// <summary>
        /// Filter by category; FilterValue is the whole category name, and FilterValues are tests to run besides.
        /// </summary>
        Category
    }
    
    /// <summary>
    /// Class that holds test execution filter information.
    /// </summary>
    public class TestExecutionFilter
    {
        /// <summary>
        /// The type of filter to apply (TestName, ClassName, Namespace, or AssemblyName).
        /// This determines how the FilterValue will be interpreted.
        /// </summary>
        public TestExecutionFilterType FilterType { get; }
        
        /// <summary>
        /// The specific value to filter tests by, based on the FilterType.
        /// Examples:
        /// • When FilterType is Exact: "io.github.hatayama.UnityCliLoop.ConsoleLogRetrieverTests.GetAllLogs_WithMaskAllOff_StillReturnsAllLogs"
        /// • When FilterType is Regex: "io.github.hatayama.UnityCliLoop.ConsoleLogRetrieverTests" or "io.github.hatayama.UnityCliLoop"
        /// • When FilterType is AssemblyName: "UnityCLILoop.Tests.Editor"
        /// </summary>
        public string FilterValue { get; }

        /// <summary>
        /// The full names to run when FilterType is TestNames, or besides the category when it is Category;
        /// empty for every other filter type.
        /// </summary>
        public string[] FilterValues { get; }
        
        /// <summary>
        /// Creates a test execution filter.
        /// </summary>
        public TestExecutionFilter(TestExecutionFilterType filterType, string filterValue, string[] filterValues = null)
        {
            FilterType = filterType;
            FilterValue = filterValue;
            FilterValues = filterValues ?? Array.Empty<string>();
        }
        
        /// <summary>
        /// Creates a filter by exact test method name.
        /// </summary>
        public static TestExecutionFilter ByTestName(string testName)
        {
            return new TestExecutionFilter(TestExecutionFilterType.Exact, testName);
        }
        
        /// <summary>
        /// Creates a filter by regex pattern (class name or namespace).
        /// </summary>
        public static TestExecutionFilter ByClassName(string className)
        {
            return new TestExecutionFilter(TestExecutionFilterType.Regex, className);
        }
        
        /// <summary>
        /// Creates a filter that runs every test of one class, given either a bare class name
        /// or a namespace-qualified one. Delivered as a regex because Unity's Filter has no
        /// class field.
        /// </summary>
        public static TestExecutionFilter ByTestClass(string className)
        {
            Debug.Assert(!string.IsNullOrWhiteSpace(className), "className must not be null or whitespace");

            // Why this shape: NUnit leaf full names are "Namespace.Class.Method" or
            // "Namespace.Class.Method(args)", and nested fixtures are "Outer+Inner". A qualified
            // name is anchored at the start so "Tests.PlayerTests" cannot match inside
            // "Other.Tests.PlayerTests"; a bare name is anchored on the namespace or nested-fixture
            // boundary so "EnemyPlayerTests" does not match "PlayerTests". The right anchor
            // requires exactly one method segment, so a namespace segment of the same name and the
            // fixture node itself do not match. Args may contain dots, hence the paren branch.
            string leftAnchor = className.Contains(".") ? "^" : "(^|[.+])";
            string pattern = leftAnchor + Regex.Escape(className) + @"\.[^.(]+(\(.*\))?$";
            return new TestExecutionFilter(TestExecutionFilterType.Regex, pattern);
        }

        /// <summary>
        /// Creates a filter by assembly name.
        /// </summary>
        public static TestExecutionFilter ByAssemblyName(string assemblyName)
        {
            return new TestExecutionFilter(TestExecutionFilterType.AssemblyName, assemblyName);
        }
        
        /// <summary>
        /// Creates a filter that selects every test of one category, matching the whole name literally, plus the
        /// tests with these full names.
        /// </summary>
        public static TestExecutionFilter ByCategory(string category, string[] additionalTestNames)
        {
            Debug.Assert(!string.IsNullOrWhiteSpace(category), "category must not be null or whitespace");
            Debug.Assert(additionalTestNames != null, "additionalTestNames must not be null");

            return new TestExecutionFilter(TestExecutionFilterType.Category, category, additionalTestNames);
        }

        /// <summary>
        /// Creates a filter that runs exactly the tests with these full names, used by --rerun-failed.
        /// </summary>
        public static TestExecutionFilter ByTestNames(string[] testNames)
        {
            if (testNames == null)
            {
                throw new ArgumentNullException(nameof(testNames));
            }

            // Why reject an empty list: Unity treats empty testNames as no filter and runs every test.
            if (testNames.Length == 0)
            {
                throw new ArgumentException("At least one test name is required.", nameof(testNames));
            }

            if (Array.Exists(testNames, string.IsNullOrWhiteSpace))
            {
                throw new ArgumentException("Test names must not be empty.", nameof(testNames));
            }

            // Why copy: the names were validated here, so later edits to the caller's array must not reach the filter.
            string[] copiedTestNames = (string[])testNames.Clone();
            return new TestExecutionFilter(TestExecutionFilterType.TestNames, string.Empty, copiedTestNames);
        }

        /// <summary>
        /// Creates a filter to run all tests without any filter.
        /// </summary>
        public static TestExecutionFilter All()
        {
            return new TestExecutionFilter(TestExecutionFilterType.All, string.Empty);
        }
    }
} 