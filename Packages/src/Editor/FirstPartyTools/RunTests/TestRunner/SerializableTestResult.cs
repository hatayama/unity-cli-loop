using System;
using Newtonsoft.Json;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Serializable test result for domain reload survival
    /// </summary>
    [Serializable]
    public class SerializableTestResult
    {
        [SerializeField] public bool success;
        [SerializeField] public string status;
        [SerializeField] public bool hasFailures;
        [SerializeField] public bool noTestsFound;
        [SerializeField] public string noTestsFoundExplanation;
        [SerializeField] public string message;
        [SerializeField] public string completedAt;
        [SerializeField] public int testCount;
        [SerializeField] public int passedCount;
        [SerializeField] public int failedCount;
        [SerializeField] public int skippedCount;
        [SerializeField] public int inconclusiveCount;
        [SerializeField] public string xmlPath;

        /// <summary>
        /// The GUID that the Test Framework gave the run. Null when the result was not made from a run.
        /// </summary>
        public string runGuid;

        /// <summary>
        /// Failed leaf tests, capped for the JSON response. Null when none failed.
        /// </summary>
        public FailedTestDetail[] failedTests;

        /// <summary>
        /// Skipped leaf test full names, capped for the JSON response. Null when none skipped.
        /// </summary>
        public string[] skippedTests;

        /// <summary>
        /// Inconclusive leaf tests, capped for the JSON response. Null when none were inconclusive.
        /// </summary>
        public InconclusiveTestDetail[] inconclusiveTests;

        /// <summary>
        /// Suites that failed outside their tests, such as a fixture whose OneTimeTearDown threw,
        /// capped for the JSON response. Null when none failed.
        /// </summary>
        public FailedTestDetail[] failedSuites;

        /// <summary>
        /// Names to pass to the Unity testNames filter to rerun every failed or inconclusive test of this run; not capped. Empty, never null.
        /// </summary>
        // Why an initializer unlike the arrays above: results built without the converter, such as
        // test stubs, would otherwise hand null to the last-run record, which rejects it.
        public string[] rerunTargetFullNames = Array.Empty<string>();

        /// <summary>
        /// One inconclusive test leaf included in a run-tests response, with the message that names
        /// the assumption it could not meet.
        /// </summary>
        [Serializable]
        public class InconclusiveTestDetail
        {
            public string FullName { get; set; }

            public string Message { get; set; }
        }

        /// <summary>
        /// One failed test leaf included in a run-tests response.
        /// </summary>
        [Serializable]
        public class FailedTestDetail
        {
            public string FullName { get; set; }

            public string Message { get; set; }

            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public string File { get; set; }

            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public int? Line { get; set; }
        }

        /// <summary>
        /// The result of a run that selects no test, for a request that is answered without starting one.
        /// </summary>
        internal static SerializableTestResult CreateNoTestsFound()
        {
            return new SerializableTestResult
            {
                success = false,
                status = RunTestsExecutionStatus.NoTestsFound,
                noTestsFound = true,
                noTestsFoundExplanation = RunTestsResponse.NoTestsFoundExplanationText,
                message = RunTestsResponse.NoTestsFoundMessage,
                completedAt = DateTime.UtcNow.ToString("o")
            };
        }

        public static SerializableTestResult CreateTestFrameworkUnavailable()
        {
            return new SerializableTestResult
            {
                success = false,
                status = RunTestsExecutionStatus.ExecutionFailed,
                hasFailures = false,
                noTestsFound = false,
                noTestsFoundExplanation = string.Empty,
                message = RunTestsResponse.TestFrameworkUnavailableMessage,
                completedAt = DateTime.UtcNow.ToString("o"),
                testCount = 0,
                passedCount = 0,
                failedCount = 0,
                skippedCount = 0,
                inconclusiveCount = 0,
                xmlPath = null
            };
        }
    }
}
