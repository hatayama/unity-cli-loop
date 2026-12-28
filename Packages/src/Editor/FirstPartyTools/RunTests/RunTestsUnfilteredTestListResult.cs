using System;
using System.Collections.Generic;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Outcome of listing tests in a TestMode with no filter applied.
    /// </summary>
    internal sealed class RunTestsUnfilteredTestListResult
    {
        public bool Retrieved { get; }

        public IReadOnlyList<RunTestsListedTest> Tests { get; }

        private RunTestsUnfilteredTestListResult(bool retrieved, IReadOnlyList<RunTestsListedTest> tests)
        {
            Retrieved = retrieved;
            Tests = tests;
        }

        public static RunTestsUnfilteredTestListResult NotRetrieved()
        {
            return new RunTestsUnfilteredTestListResult(false, Array.Empty<RunTestsListedTest>());
        }

        public static RunTestsUnfilteredTestListResult Success(IReadOnlyList<RunTestsListedTest> tests)
        {
            Debug.Assert(tests != null, "tests must not be null");
            return new RunTestsUnfilteredTestListResult(true, tests);
        }
    }
}
