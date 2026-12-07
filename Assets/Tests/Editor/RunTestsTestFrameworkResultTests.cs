using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

using NUnitMethodInfo = NUnit.Framework.Interfaces.IMethodInfo;
using NUnitTNode = NUnit.Framework.Interfaces.TNode;
using NUnitTypeInfo = NUnit.Framework.Interfaces.ITypeInfo;
using TestRunnerMode = UnityEditor.TestTools.TestRunner.Api.TestMode;
using TestResultStatus = UnityEditor.TestTools.TestRunner.Api.TestStatus;
using TestRunState = UnityEditor.TestTools.TestRunner.Api.RunState;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests Run Tests Test Framework result serialization behavior.
    /// </summary>
    public sealed class RunTestsTestFrameworkResultTests
    {
        private const short MultiByteOpCodePrefix = 0xFE;
        private const int SwitchCaseCountSize = 4;
        private const int SwitchCaseSize = 4;
        private const string TearDownFailureMessage = "TearDown : System.InvalidOperationException : teardown failed";
        private const string SetUpFailureMessage = "System.InvalidOperationException : setup failed";
        private const string ChildFailureMessage = "One or more child tests had errors";

        // Unity's NUnit renders a suite's result state as Status[:Label][(Site)]; these are the
        // strings it produces for the suite outcomes the tests below model.
        private const string ChildFailureResultState = "Failed(Child)";
        private const string TearDownErrorResultState = "Failed:Error(TearDown)";
        private const string SetUpErrorResultState = "Failed:Error(SetUp)";
        private const string ParentErrorResultState = "Failed:Error(Parent)";
        private const string CancelledResultState = "Failed:Cancelled";

        [Test]
        public void SaveTestResultAsXml_WhenSavingResult_UsesCollisionResistantFileName()
        {
            // Verifies that NUnit XML filenames include entropy beyond second-resolution timestamps.
            ITestResultAdaptor result = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Passed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1)
                });

            string filePath = NUnitXmlResultExporter.SaveTestResultAsXml(result);

            try
            {
                string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(filePath);

                Assert.That(fileNameWithoutExtension, Does.Not.Match("^\\d{8}_\\d{6}$"));
            }
            finally
            {
                DeleteIfExists(filePath);
            }
        }

        [Test]
        public void SaveTestResultAsXml_WhenCurrentCultureUsesCommaDecimal_WritesInvariantDuration()
        {
            // Verifies that NUnit XML duration values use invariant decimal separators.
            CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
            CultureInfo originalUiCulture = Thread.CurrentThread.CurrentUICulture;
            CultureInfo commaDecimalCulture = new CultureInfo("fr-FR");
            ITestResultAdaptor result = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Passed,
                1.25,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 1.25)
                });

            Thread.CurrentThread.CurrentCulture = commaDecimalCulture;
            Thread.CurrentThread.CurrentUICulture = commaDecimalCulture;

            string filePath = null;
            try
            {
                XmlDocument document = SaveResultAndLoadXml(result, out filePath);
                XmlElement testRun = document.DocumentElement;

                Assert.That(testRun.GetAttribute("duration"), Is.EqualTo("1.250"));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
                Thread.CurrentThread.CurrentUICulture = originalUiCulture;
                DeleteIfExists(filePath);
            }
        }

        [Test]
        public void SaveTestResultAsXml_WhenResultIsInconclusive_WritesInconclusiveAggregate()
        {
            // Verifies that inconclusive test results are not reported as passed in NUnit XML.
            ITestResultAdaptor result = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Inconclusive,
                0.5,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("InconclusiveTest", TestResultStatus.Inconclusive, 0.5)
                });

            string filePath = null;
            try
            {
                XmlDocument document = SaveResultAndLoadXml(result, out filePath);
                XmlElement testRun = document.DocumentElement;
                XmlNode testCase = document.SelectSingleNode("//test-case");

                Assert.That(testRun.GetAttribute("result"), Is.EqualTo("Inconclusive"));
                Assert.That(testRun.GetAttribute("inconclusive"), Is.EqualTo("1"));
                Assert.That(testCase.Attributes["result"].Value, Is.EqualTo("Inconclusive"));
            }
            finally
            {
                DeleteIfExists(filePath);
            }
        }

        /// <summary>
        /// What: the saved XML records an inconclusive leaf's unmet assumption as its reason, not as
        /// a failure, so the leaves beyond the response's listing limit keep their messages.
        /// </summary>
        [Test]
        public void SaveTestResultAsXml_WhenALeafIsInconclusive_WritesItsMessageAsReason()
        {
            ITestResultAdaptor result = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Passed,
                0.5,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("InconclusiveTest", TestResultStatus.Inconclusive, 0.5, "Release is required.")
                });

            string filePath = null;
            try
            {
                XmlDocument document = SaveResultAndLoadXml(result, out filePath);
                XmlNode reasonMessage = document.SelectSingleNode("//test-case/reason/message");

                Assert.That(reasonMessage, Is.Not.Null);
                Assert.That(reasonMessage.InnerText, Is.EqualTo("Release is required."));
                Assert.That(document.SelectSingleNode("//test-case/failure"), Is.Null);
            }
            finally
            {
                DeleteIfExists(filePath);
            }
        }

        /// <summary>
        /// What: the saved XML keeps the message of a fixture that failed outside its tests on the
        /// fixture's test-suite element, since no test case carries it.
        /// </summary>
        [Test]
        public void SaveTestResultAsXml_WhenAFixtureFailsOutsideItsTests_WritesItsMessageOnTheSuite()
        {
            string filePath = null;
            try
            {
                XmlDocument document = SaveResultAndLoadXml(CreateRunWithFailedTearDownFixture(), out filePath);
                XmlNode suiteMessage = document.SelectSingleNode("//test-suite[@name='TearDownFixture']/failure/message");

                Assert.That(suiteMessage, Is.Not.Null);
                Assert.That(suiteMessage.InnerText, Is.EqualTo(TearDownFailureMessage));
            }
            finally
            {
                DeleteIfExists(filePath);
            }
        }

        /// <summary>
        /// What: the saved XML marks the whole run Failed when a fixture failed although every test
        /// case passed.
        /// </summary>
        [Test]
        public void SaveTestResultAsXml_WhenOnlyAFixtureFailed_MarksTheRunFailed()
        {
            string filePath = null;
            try
            {
                XmlDocument document = SaveResultAndLoadXml(CreateRunWithFailedTearDownFixture(), out filePath);
                XmlNode runResult = document.SelectSingleNode("/test-run/@result");

                Assert.That(runResult, Is.Not.Null);
                Assert.That(runResult.Value, Is.EqualTo("Failed"));
            }
            finally
            {
                DeleteIfExists(filePath);
            }
        }

        [Test]
        public void FromTestResult_WhenResultIsNull_ReturnsFailureWithoutCounts()
        {
            // Verifies that missing Unity Test Runner results are surfaced as execution failures.
            LogAssert.Expect(LogType.Assert, "ITestResultAdaptor must not be null");
            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(null);

            Assert.That(result.success, Is.False);
            Assert.That(result.status, Is.EqualTo(RunTestsExecutionStatus.ExecutionFailed));
            Assert.That(result.hasFailures, Is.False);
            Assert.That(result.noTestsFound, Is.False);
            Assert.That(result.noTestsFoundExplanation, Is.Empty);
            Assert.That(result.message, Is.EqualTo("Test execution failed: no test result was produced"));
            Assert.That(result.testCount, Is.EqualTo(0));
            Assert.That(result.passedCount, Is.EqualTo(0));
            Assert.That(result.failedCount, Is.EqualTo(0));
            Assert.That(result.skippedCount, Is.EqualTo(0));
            Assert.That(result.xmlPath, Is.Null);
            Assert.That(result.failedTests, Is.Null);
        }

        [Test]
        public void FromTestResult_WhenNoTestsWereDiscovered_ReturnsNoTestsFoundState()
        {
            // Verifies that zero discovered tests are reported separately from failed tests.
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Passed,
                0.1,
                new List<ITestResultAdaptor>());

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.success, Is.False);
            Assert.That(result.status, Is.EqualTo(RunTestsExecutionStatus.NoTestsFound));
            Assert.That(result.hasFailures, Is.False);
            Assert.That(result.noTestsFound, Is.True);
            Assert.That(result.noTestsFoundExplanation, Is.EqualTo("No tests were discovered for this run. This is not a test failure; check TestMode, FilterType, and FilterValue. If newly added test scripts are never discovered, the most common cause is a missing test assembly: add an .asmdef with Test Assemblies enabled to the test folder (EditMode test assemblies target the Editor platform only), reference the assemblies under test, then run 'uloop compile' and rerun the tests. An .asmdef cannot reference the predefined Assembly-CSharp: if the code under test lives there, move it into its own .asmdef and add any package assemblies it uses to that .asmdef's references."));
            Assert.That(result.message, Is.EqualTo(RunTestsResponse.NoTestsFoundMessage));
            Assert.That(result.testCount, Is.EqualTo(0));
            Assert.That(result.failedCount, Is.EqualTo(0));
            Assert.That(result.failedTests, Is.Null);
        }

        [Test]
        public void FromTestResult_WhenAChildTestFails_ReturnsFailureState()
        {
            // Verifies that real failed tests are marked independently from command success.
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("FailingTest", TestResultStatus.Failed, 0.1)
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.success, Is.False);
            Assert.That(result.status, Is.EqualTo(RunTestsExecutionStatus.Failed));
            Assert.That(result.hasFailures, Is.True);
            Assert.That(result.noTestsFound, Is.False);
            Assert.That(result.noTestsFoundExplanation, Is.Empty);
            Assert.That(result.testCount, Is.EqualTo(1));
            Assert.That(result.failedCount, Is.EqualTo(1));
        }

        /// <summary>
        /// What: passed and skipped leaves with a skipped root aggregate are reported as a passed run.
        /// </summary>
        [Test]
        public void FromTestResult_WhenPassedAndSkippedLeavesHaveSkippedRoot_ReturnsPassedSuccess()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Skipped,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1),
                    CreateTestCase("SkippedTest", TestResultStatus.Skipped, 0.1)
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.success, Is.True);
            Assert.That(result.status, Is.EqualTo("Passed"));
            Assert.That(result.message, Is.EqualTo("Test execution completed with status: Passed"));
        }

        /// <summary>
        /// What: a skipped leaf is exposed by full name alongside a fully passed classification.
        /// </summary>
        [Test]
        public void FromTestResult_WhenPassedAndSkippedLeavesHaveSkippedRoot_CollectsSkippedTestFullNames()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Skipped,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1),
                    CreateTestCase("SkippedTest", TestResultStatus.Skipped, 0.1)
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.skippedCount, Is.EqualTo(1));
            Assert.That(result.skippedTests, Is.EqualTo(new[] { "Example.Tests.SkippedTest" }));
        }

        /// <summary>
        /// What: only the first 10 skipped leaves are listed while SkippedCount retains the full count.
        /// </summary>
        [Test]
        public void FromTestResult_WhenElevenTestsAreSkipped_ListsFirstTenSkippedFullNames()
        {
            List<ITestResultAdaptor> children = new List<ITestResultAdaptor>();
            for (int index = 0; index < 11; index++)
            {
                string suffix = index.ToString(CultureInfo.InvariantCulture);
                children.Add(CreateTestCase("SkippedTest" + suffix, TestResultStatus.Skipped, 0.1));
            }

            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Skipped,
                0.1,
                children);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.success, Is.False);
            Assert.That(result.status, Is.EqualTo("Skipped"));
            Assert.That(result.message, Is.EqualTo("Test execution completed with status: Skipped"));
            Assert.That(result.skippedCount, Is.EqualTo(11));
            Assert.That(result.skippedTests, Is.Not.Null);
            Assert.That(result.skippedTests.Length, Is.EqualTo(10));
            Assert.That(result.skippedTests[0], Is.EqualTo("Example.Tests.SkippedTest0"));
            Assert.That(result.skippedTests[9], Is.EqualTo("Example.Tests.SkippedTest9"));
        }

        /// <summary>
        /// What: passed and skipped leaves use the all-green aggregation when the root is Inconclusive.
        /// </summary>
        [Test]
        public void FromTestResult_WhenPassedAndSkippedLeavesHaveInconclusiveRoot_ReturnsPassedSuccess()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Inconclusive,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1),
                    CreateTestCase("SkippedTest", TestResultStatus.Skipped, 0.1)
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.success, Is.True);
            Assert.That(result.status, Is.EqualTo("Passed"));
            Assert.That(result.message, Is.EqualTo("Test execution completed with status: Passed"));
        }

        /// <summary>
        /// What: skipped full names preserve depth-first result-tree order across nested suites.
        /// </summary>
        [Test]
        public void FromTestResult_WhenSkippedLeavesSpanNestedSuites_CollectsAllNamesInTraversalOrder()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Skipped,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("SkippedBefore", TestResultStatus.Skipped, 0.1),
                    CreateTestSuite(
                        "NestedSuite",
                        TestResultStatus.Skipped,
                        0.1,
                        new List<ITestResultAdaptor>
                        {
                            CreateTestCase("SkippedNestedFirst", TestResultStatus.Skipped, 0.1),
                            CreateTestCase("SkippedNestedSecond", TestResultStatus.Skipped, 0.1)
                        }),
                    CreateTestCase("SkippedAfter", TestResultStatus.Skipped, 0.1)
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(
                result.skippedTests,
                Is.EqualTo(
                    new[]
                    {
                        "Example.Tests.SkippedBefore",
                        "Example.Tests.SkippedNestedFirst",
                        "Example.Tests.SkippedNestedSecond",
                        "Example.Tests.SkippedAfter"
                    }));
        }

        /// <summary>
        /// What: an inconclusive leaf makes the run non-successful even when the root aggregate is Passed,
        /// as Unity's batchmode test run does with its exit code.
        /// </summary>
        [Test]
        public void FromTestResult_WhenPassedAndInconclusiveLeavesHavePassedRoot_ReturnsInconclusiveFailure()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Passed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1),
                    CreateTestCase("InconclusiveTest", TestResultStatus.Inconclusive, 0.1)
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.success, Is.False);
            Assert.That(result.status, Is.EqualTo("Inconclusive"));
            Assert.That(result.message, Is.EqualTo("Test execution completed with status: Inconclusive"));
        }

        /// <summary>
        /// What: an inconclusive leaf is counted and listed with its name and the message that
        /// explains the unmet assumption.
        /// </summary>
        [Test]
        public void FromTestResult_WhenALeafIsInconclusive_CountsItAndListsItsNameAndMessage()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Passed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1),
                    CreateTestCase("InconclusiveTest", TestResultStatus.Inconclusive, 0.1, "Release is required.")
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.testCount, Is.EqualTo(2));
            Assert.That(result.passedCount, Is.EqualTo(1));
            Assert.That(result.inconclusiveCount, Is.EqualTo(1));
            Assert.That(result.inconclusiveTests, Is.Not.Null);
            Assert.That(result.inconclusiveTests.Length, Is.EqualTo(1));
            Assert.That(result.inconclusiveTests[0].FullName, Is.EqualTo("Example.Tests.InconclusiveTest"));
            Assert.That(result.inconclusiveTests[0].Message, Is.EqualTo("Release is required."));
        }

        /// <summary>
        /// What: a failed leaf keeps the Failed status over an inconclusive sibling, and the
        /// inconclusive leaf is still counted and listed.
        /// </summary>
        [Test]
        public void FromTestResult_WhenFailedAndInconclusiveLeaves_ReportsFailedAndStillListsInconclusive()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("FailingTest", TestResultStatus.Failed, 0.1, "boom"),
                    CreateTestCase("InconclusiveTest", TestResultStatus.Inconclusive, 0.1, "Release is required.")
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.success, Is.False);
            Assert.That(result.status, Is.EqualTo("Failed"));
            Assert.That(result.hasFailures, Is.True);
            Assert.That(result.inconclusiveCount, Is.EqualTo(1));
            Assert.That(result.inconclusiveTests, Is.Not.Null);
            Assert.That(result.inconclusiveTests.Length, Is.EqualTo(1));
        }

        /// <summary>
        /// What: only the first 10 inconclusive leaves are listed while the count keeps all of them.
        /// </summary>
        [Test]
        public void FromTestResult_WhenElevenTestsAreInconclusive_ListsFirstTenInconclusiveDetails()
        {
            List<ITestResultAdaptor> children = new List<ITestResultAdaptor>();
            for (int index = 0; index < 11; index++)
            {
                string suffix = index.ToString(CultureInfo.InvariantCulture);
                children.Add(
                    CreateTestCase(
                        "InconclusiveTest" + suffix,
                        TestResultStatus.Inconclusive,
                        0.1,
                        "assumption " + suffix));
            }

            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Inconclusive,
                0.1,
                children);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.inconclusiveCount, Is.EqualTo(11));
            Assert.That(result.inconclusiveTests, Is.Not.Null);
            Assert.That(result.inconclusiveTests.Length, Is.EqualTo(10));
            Assert.That(result.inconclusiveTests[0].FullName, Is.EqualTo("Example.Tests.InconclusiveTest0"));
            Assert.That(result.inconclusiveTests[9].FullName, Is.EqualTo("Example.Tests.InconclusiveTest9"));
        }

        /// <summary>
        /// What: a Failed root outranks an inconclusive leaf when no leaf failed, as when a
        /// OneTimeTearDown exception fails only the fixture, and the inconclusive leaf is still listed.
        /// </summary>
        [Test]
        public void FromTestResult_WhenFailedRootHasInconclusiveLeafAndNoFailedLeaf_KeepsFailedStatus()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1),
                    CreateTestCase("InconclusiveTest", TestResultStatus.Inconclusive, 0.1, "Release is required.")
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.success, Is.False);
            Assert.That(result.status, Is.EqualTo("Failed"));
            Assert.That(result.inconclusiveCount, Is.EqualTo(1));
            Assert.That(result.inconclusiveTests, Has.Length.EqualTo(1));
        }

        /// <summary>
        /// What: a run in which every test passed but a fixture's OneTimeTearDown threw is reported
        /// as a failure instead of a pass.
        /// </summary>
        [Test]
        public void FromTestResult_WhenFixtureTearDownFailsAndEveryTestPassed_ReportsFailed()
        {
            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(
                CreateRunWithFailedTearDownFixture());

            Assert.That(result.success, Is.False);
            Assert.That(result.status, Is.EqualTo("Failed"));
            Assert.That(result.hasFailures, Is.True);
            Assert.That(result.failedCount, Is.EqualTo(0));
        }

        /// <summary>
        /// What: the fixture that failed outside its tests is listed with its message and the source
        /// location from its stack trace.
        /// </summary>
        [Test]
        public void FromTestResult_WhenFixtureTearDownFails_ListsTheFixtureWithMessageAndLocation()
        {
            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(
                CreateRunWithFailedTearDownFixture());

            Assert.That(result.failedSuites, Is.Not.Null);
            Assert.That(result.failedSuites.Length, Is.EqualTo(1));
            Assert.That(result.failedSuites[0].FullName, Is.EqualTo("Example.Tests.TearDownFixture"));
            Assert.That(result.failedSuites[0].Message, Is.EqualTo(TearDownFailureMessage));
            Assert.That(result.failedSuites[0].File, Is.EqualTo("Assets/Tests/TearDownFixture.cs"));
            Assert.That(result.failedSuites[0].Line, Is.EqualTo(12));
        }

        /// <summary>
        /// What: when a setup fixture's OneTimeTearDown throws, only that suite is listed, not the
        /// ancestors whose Failed status merely rolls it up.
        /// </summary>
        [Test]
        public void FromTestResult_WhenSetUpFixtureTearDownFails_ListsOnlyTheSetUpFixture()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestSuite(
                        "NamespaceSuite",
                        TestResultStatus.Failed,
                        0.1,
                        new List<ITestResultAdaptor>
                        {
                            CreateTestSuite(
                                "SetUpFixtureSuite",
                                TestResultStatus.Failed,
                                0.1,
                                new List<ITestResultAdaptor>
                                {
                                    CreateTestSuite(
                                        "PassingFixture",
                                        TestResultStatus.Passed,
                                        0.1,
                                        new List<ITestResultAdaptor>
                                        {
                                            CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1)
                                        })
                                },
                                TearDownFailureMessage,
                                resultState: TearDownErrorResultState)
                        },
                        ChildFailureMessage,
                        resultState: ChildFailureResultState)
                },
                ChildFailureMessage,
                resultState: ChildFailureResultState);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.failedSuites, Is.Not.Null);
            Assert.That(result.failedSuites.Length, Is.EqualTo(1));
            Assert.That(result.failedSuites[0].FullName, Is.EqualTo("Example.Tests.SetUpFixtureSuite"));
        }

        /// <summary>
        /// What: a fixture that is Failed only because one of its tests failed is not listed as a
        /// failed suite; the failed test already carries the failure.
        /// </summary>
        [Test]
        public void FromTestResult_WhenATestFails_DoesNotListItsFixtureAsAFailedSuite()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestSuite(
                        "FixtureWithFailingTest",
                        TestResultStatus.Failed,
                        0.1,
                        new List<ITestResultAdaptor>
                        {
                            CreateTestCase("FailingTest", TestResultStatus.Failed, 0.1, "Expected 2 But was: 1")
                        },
                        ChildFailureMessage,
                        resultState: ChildFailureResultState)
                },
                ChildFailureMessage,
                resultState: ChildFailureResultState);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.failedCount, Is.EqualTo(1));
            Assert.That(result.failedSuites, Is.Null);
        }

        /// <summary>
        /// What: a fixture whose OneTimeTearDown threw is listed even when one of its tests failed
        /// too, so the teardown error is not hidden behind the test failure.
        /// </summary>
        [Test]
        public void FromTestResult_WhenFixtureTearDownFailsAlongsideAFailedTest_ListsTheFixture()
        {
            string fixtureMessage = ChildFailureMessage + "\n" + TearDownFailureMessage;
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestSuite(
                        "TearDownFixture",
                        TestResultStatus.Failed,
                        0.1,
                        new List<ITestResultAdaptor>
                        {
                            CreateTestCase("FailingTest", TestResultStatus.Failed, 0.1, "Expected 2 But was: 1")
                        },
                        fixtureMessage,
                        resultState: TearDownErrorResultState)
                },
                ChildFailureMessage,
                resultState: ChildFailureResultState);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.failedCount, Is.EqualTo(1));
            Assert.That(result.failedSuites, Is.Not.Null);
            Assert.That(result.failedSuites.Length, Is.EqualTo(1));
            Assert.That(result.failedSuites[0].FullName, Is.EqualTo("Example.Tests.TearDownFixture"));
            Assert.That(result.failedSuites[0].Message, Is.EqualTo(fixtureMessage));
        }

        /// <summary>
        /// What: a setup fixture whose OneTimeTearDown threw is listed even when a fixture under it
        /// failed, while that fixture, Failed only through its failing test, is not.
        /// </summary>
        [Test]
        public void FromTestResult_WhenSetUpFixtureTearDownFailsAlongsideAFailedFixture_ListsOnlyTheSetUpFixture()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestSuite(
                        "SetUpFixtureSuite",
                        TestResultStatus.Failed,
                        0.1,
                        new List<ITestResultAdaptor>
                        {
                            CreateTestSuite(
                                "FixtureWithFailingTest",
                                TestResultStatus.Failed,
                                0.1,
                                new List<ITestResultAdaptor>
                                {
                                    CreateTestCase("FailingTest", TestResultStatus.Failed, 0.1, "Expected 2 But was: 1")
                                },
                                ChildFailureMessage,
                                resultState: ChildFailureResultState)
                        },
                        ChildFailureMessage + "\n" + TearDownFailureMessage,
                        resultState: TearDownErrorResultState)
                },
                ChildFailureMessage,
                resultState: ChildFailureResultState);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.failedSuites, Is.Not.Null);
            Assert.That(result.failedSuites.Length, Is.EqualTo(1));
            Assert.That(result.failedSuites[0].FullName, Is.EqualTo("Example.Tests.SetUpFixtureSuite"));
        }

        /// <summary>
        /// What: when a setup fixture's OneTimeSetUp throws, that suite is listed, while the fixture
        /// it skipped, which inherits the failure from it, is not.
        /// </summary>
        [Test]
        public void FromTestResult_WhenSetUpFixtureSetUpFails_ListsOnlyTheSetUpFixture()
        {
            string inheritedMessage = "OneTimeSetUp: " + SetUpFailureMessage;
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestSuite(
                        "SetUpFixtureSuite",
                        TestResultStatus.Failed,
                        0.1,
                        new List<ITestResultAdaptor>
                        {
                            CreateTestSuite(
                                "FixtureUnderFailedSetUp",
                                TestResultStatus.Failed,
                                0.1,
                                new List<ITestResultAdaptor>
                                {
                                    CreateTestCase("TestUnderFailedSetUp", TestResultStatus.Failed, 0.1, inheritedMessage)
                                },
                                inheritedMessage,
                                resultState: ParentErrorResultState)
                        },
                        SetUpFailureMessage,
                        resultState: SetUpErrorResultState)
                },
                ChildFailureMessage,
                resultState: ChildFailureResultState);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.failedCount, Is.EqualTo(1));
            Assert.That(result.failedSuites, Is.Not.Null);
            Assert.That(result.failedSuites.Length, Is.EqualTo(1));
            Assert.That(result.failedSuites[0].FullName, Is.EqualTo("Example.Tests.SetUpFixtureSuite"));
        }

        /// <summary>
        /// What: a run cancelled after every executed test passed is reported as a failure that lists
        /// only the cancelled fixture, not the ancestors cancelled along with it.
        /// </summary>
        [Test]
        public void FromTestResult_WhenAFixtureIsCancelled_ListsOnlyThatFixtureAndReportsFailed()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestSuite(
                        "PassingFixture",
                        TestResultStatus.Passed,
                        0.1,
                        new List<ITestResultAdaptor>
                        {
                            CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1)
                        }),
                    CreateTestSuite(
                        "CancelledFixture",
                        TestResultStatus.Failed,
                        0.1,
                        new List<ITestResultAdaptor>(),
                        "Test cancelled by user",
                        resultState: CancelledResultState)
                },
                "Cancelled by user",
                resultState: CancelledResultState);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.success, Is.False);
            Assert.That(result.failedSuites, Is.Not.Null);
            Assert.That(result.failedSuites.Length, Is.EqualTo(1));
            Assert.That(result.failedSuites[0].FullName, Is.EqualTo("Example.Tests.CancelledFixture"));
        }

        /// <summary>
        /// What: a non-Passed root aggregate containing an inconclusive leaf remains non-successful.
        /// </summary>
        [Test]
        public void FromTestResult_WhenPassedAndInconclusiveLeavesHaveInconclusiveRoot_ReturnsRootStatusFailure()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Inconclusive,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1),
                    CreateTestCase("InconclusiveTest", TestResultStatus.Inconclusive, 0.1)
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.success, Is.False);
            Assert.That(result.status, Is.EqualTo("Inconclusive"));
            Assert.That(result.message, Is.EqualTo("Test execution completed with status: Inconclusive"));
        }

        /// <summary>
        /// What: a failed leaf takes precedence over a root Passed aggregate for all response fields.
        /// </summary>
        [Test]
        public void FromTestResult_WhenPassedAndFailedLeavesHavePassedRoot_ReturnsFailedClassification()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Passed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1),
                    CreateTestCase("FailingTest", TestResultStatus.Failed, 0.1)
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.success, Is.False);
            Assert.That(result.status, Is.EqualTo("Failed"));
            Assert.That(result.message, Is.EqualTo("Test execution completed with status: Failed"));
        }

        /// <summary>
        /// What: a failed leaf copies FullName, Message, and File/Line parsed from (at path:line).
        /// </summary>
        [Test]
        public void FromTestResult_WhenAChildTestFails_CollectsFailedTestDetailWithStackLocation()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase(
                        "FailingTest",
                        TestResultStatus.Failed,
                        0.1,
                        "Expected 2 But was: 1",
                        "at Example.Tests.FailingTest () [0x00000] in /ignored/path.cs:1\n  (at Assets/Tests/FailingTest.cs:42)")
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.failedTests, Is.Not.Null);
            Assert.That(result.failedTests.Length, Is.EqualTo(1));
            Assert.That(result.failedTests[0].FullName, Is.EqualTo("Example.Tests.FailingTest"));
            Assert.That(result.failedTests[0].Message, Is.EqualTo("Expected 2 But was: 1"));
            Assert.That(result.failedTests[0].File, Is.EqualTo("Assets/Tests/FailingTest.cs"));
            Assert.That(result.failedTests[0].Line, Is.EqualTo(42));
        }

        /// <summary>
        /// What: only the first 10 failed leaves are listed when eleven tests fail.
        /// </summary>
        [Test]
        public void FromTestResult_WhenElevenTestsFail_ListsFirstTenFailedDetails()
        {
            List<ITestResultAdaptor> children = new List<ITestResultAdaptor>();
            for (int index = 0; index < 11; index++)
            {
                string suffix = index.ToString(CultureInfo.InvariantCulture);
                children.Add(
                    CreateTestCase(
                        "FailingTest" + suffix,
                        TestResultStatus.Failed,
                        0.1,
                        "boom " + suffix,
                        "(at Assets/Tests/FailingTest.cs:" + (10 + index).ToString(CultureInfo.InvariantCulture) + ")"));
            }

            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                children);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.failedCount, Is.EqualTo(11));
            Assert.That(result.failedTests, Is.Not.Null);
            Assert.That(result.failedTests.Length, Is.EqualTo(10));
            Assert.That(result.failedTests[0].FullName, Is.EqualTo("Example.Tests.FailingTest0"));
            Assert.That(result.failedTests[9].FullName, Is.EqualTo("Example.Tests.FailingTest9"));
        }

        /// <summary>
        /// What: a passing leaf is omitted from FailedTests even when a sibling failed.
        /// </summary>
        [Test]
        public void FromTestResult_WhenMixedPassAndFail_OmitsPassingLeafFromFailedTests()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1),
                    CreateTestCase(
                        "FailingTest",
                        TestResultStatus.Failed,
                        0.1,
                        "failed")
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.failedCount, Is.EqualTo(1));
            Assert.That(result.failedTests.Length, Is.EqualTo(1));
            Assert.That(result.failedTests[0].FullName, Is.EqualTo("Example.Tests.FailingTest"));
            Assert.That(result.failedTests[0].File, Is.Null);
            Assert.That(result.failedTests[0].Line, Is.Null);
        }

        [Test]
        public void TrySaveFailureXml_WhenExporterThrows_ReturnsNull()
        {
            // Verifies that XML export failure does not prevent test completion.
            ITestResultAdaptor result = new FakeTestResultAdaptor(
                null,
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>());
            Regex warningPattern = new Regex("^Failed to save failure XML result file: ");

            LogAssert.Expect(LogType.Warning, warningPattern);

            string xmlPath = PlayModeTestExecuter.TrySaveFailureXml(result);

            Assert.That(xmlPath, Is.Null);
        }

        /// <summary>
        /// What: a run whose only non-passed leaves are inconclusive still saves the result XML.
        /// </summary>
        [Test]
        public void ShouldSaveResultXml_WhenALeafIsInconclusiveAndNoneFailed_ReturnsTrue()
        {
            SerializableTestResult result = new SerializableTestResult
            {
                testCount = 2,
                passedCount = 1,
                failedCount = 0,
                inconclusiveCount = 1
            };

            Assert.That(SerializableTestResultConverter.ShouldSaveResultXml(result), Is.True);
        }

        /// <summary>
        /// What: a run with a failed leaf saves the result XML.
        /// </summary>
        [Test]
        public void ShouldSaveResultXml_WhenALeafFailed_ReturnsTrue()
        {
            SerializableTestResult result = new SerializableTestResult
            {
                testCount = 2,
                passedCount = 1,
                failedCount = 1,
                inconclusiveCount = 0
            };

            Assert.That(SerializableTestResultConverter.ShouldSaveResultXml(result), Is.True);
        }

        /// <summary>
        /// What: a run of only passed and skipped leaves saves no result XML.
        /// </summary>
        [Test]
        public void ShouldSaveResultXml_WhenLeavesOnlyPassedOrWereSkipped_ReturnsFalse()
        {
            SerializableTestResult result = new SerializableTestResult
            {
                testCount = 2,
                passedCount = 1,
                skippedCount = 1,
                failedCount = 0,
                inconclusiveCount = 0
            };

            Assert.That(SerializableTestResultConverter.ShouldSaveResultXml(result), Is.False);
        }

        /// <summary>
        /// What: a run whose only failure is a suite that failed outside its tests still saves the
        /// result XML, which keeps the suite's message.
        /// </summary>
        [Test]
        public void ShouldSaveResultXml_WhenOnlyASuiteFailed_ReturnsTrue()
        {
            SerializableTestResult result = new SerializableTestResult
            {
                testCount = 1,
                passedCount = 1,
                failedCount = 0,
                inconclusiveCount = 0,
                failedSuites = new[]
                {
                    new SerializableTestResult.FailedTestDetail
                    {
                        FullName = "Example.Tests.TearDownFixture",
                        Message = TearDownFailureMessage
                    }
                }
            };

            Assert.That(SerializableTestResultConverter.ShouldSaveResultXml(result), Is.True);
        }

        [Test]
        public void SaveTestResultAsXml_DoesNotCallAssetDatabaseRefresh()
        {
            // Verifies the exporter never triggers an asset import. Guards against re-adding a
            // Refresh inside the Test Framework assembly lock: the import it queues reloads the
            // domain the moment the run unlocks assemblies, discarding hot-reload patches and
            // dropping the IPC session mid-response.
            MethodInfo exportMethod = typeof(NUnitXmlResultExporter).GetMethod(
                "SaveTestResultAsXml",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(exportMethod, Is.Not.Null, "SaveTestResultAsXml must exist for this guard to mean anything.");

            IReadOnlyList<MethodBase> calledMethods = ResolveCalledMethods(exportMethod);
            Assert.That(
                calledMethods.Count,
                Is.GreaterThan(0),
                "The IL scan resolved no calls, so the guard would pass vacuously.");

            MethodBase refreshCall = null;
            for (int index = 0; index < calledMethods.Count; index++)
            {
                MethodBase candidate = calledMethods[index];
                if (candidate.DeclaringType == typeof(AssetDatabase) && candidate.Name == "Refresh")
                {
                    refreshCall = candidate;
                    break;
                }
            }

            Assert.That(refreshCall, Is.Null, "SaveTestResultAsXml must not call AssetDatabase.Refresh.");
        }

        /// <summary>
        /// What: every failed leaf becomes a rerun target, beyond the cap that applies to FailedTests.
        /// </summary>
        [Test]
        public void FromTestResult_WhenTwelveTestsFail_CollectsEveryFailedLeafAsRerunTarget()
        {
            List<ITestResultAdaptor> children = new List<ITestResultAdaptor>();
            for (int index = 1; index <= 12; index++)
            {
                children.Add(CreateTestCase("FailingTest" + index, TestResultStatus.Failed, 0.1));
            }

            ITestResultAdaptor resultAdaptor = CreateTestSuite("RootSuite", TestResultStatus.Failed, 0.1, children);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.failedTests.Length, Is.EqualTo(RunTestsConstants.FailedTestDetailsLimit));
            Assert.That(result.rerunTargetFullNames.Length, Is.EqualTo(12));
            Assert.That(result.rerunTargetFullNames[0], Is.EqualTo("Example.Tests.FailingTest1"));
            Assert.That(result.rerunTargetFullNames[11], Is.EqualTo("Example.Tests.FailingTest12"));
        }

        /// <summary>
        /// What: only failed and inconclusive leaves become rerun targets, in depth-first order.
        /// </summary>
        [Test]
        public void FromTestResult_WhenLeafStatusesAreMixed_CollectsFailedAndInconclusiveLeavesInOrder()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1),
                    CreateTestCase("FailingTest", TestResultStatus.Failed, 0.1),
                    CreateTestSuite(
                        "NestedFixture",
                        TestResultStatus.Failed,
                        0.1,
                        new List<ITestResultAdaptor>
                        {
                            CreateTestCase("NestedFailingTest", TestResultStatus.Failed, 0.1)
                        },
                        ChildFailureMessage,
                        resultState: ChildFailureResultState),
                    CreateTestCase("SkippedTest", TestResultStatus.Skipped, 0.1),
                    CreateTestCase("InconclusiveTest", TestResultStatus.Inconclusive, 0.1)
                },
                ChildFailureMessage,
                resultState: ChildFailureResultState);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(
                result.rerunTargetFullNames,
                Is.EqualTo(new[]
                {
                    "Example.Tests.FailingTest",
                    "Example.Tests.NestedFailingTest",
                    "Example.Tests.InconclusiveTest"
                }));
        }

        /// <summary>
        /// What: a fixture whose OneTimeTearDown threw becomes one rerun target, while its passed tests do not.
        /// </summary>
        [Test]
        public void FromTestResult_WhenFixtureTearDownFails_CollectsFixtureAsRerunTarget()
        {
            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(
                CreateRunWithFailedTearDownFixture());

            Assert.That(result.rerunTargetFullNames, Is.EqualTo(new[] { "Example.Tests.TearDownFixture" }));
        }

        /// <summary>
        /// What: a fixture whose OneTimeSetUp threw becomes one rerun target instead of its failed tests.
        /// </summary>
        [Test]
        public void FromTestResult_WhenFixtureSetUpFails_CollectsOnlyFixtureAsRerunTarget()
        {
            string inheritedMessage = "OneTimeSetUp: " + SetUpFailureMessage;
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestSuite(
                        "SetUpFixture",
                        TestResultStatus.Failed,
                        0.1,
                        new List<ITestResultAdaptor>
                        {
                            CreateTestCase("FirstTest", TestResultStatus.Failed, 0.1, inheritedMessage),
                            CreateTestCase("SecondTest", TestResultStatus.Failed, 0.1, inheritedMessage)
                        },
                        SetUpFailureMessage,
                        resultState: SetUpErrorResultState)
                },
                ChildFailureMessage,
                resultState: ChildFailureResultState);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.rerunTargetFullNames, Is.EqualTo(new[] { "Example.Tests.SetUpFixture" }));
        }

        /// <summary>
        /// What: a failed test-assembly suite, whose name no filter matches, is replaced by every leaf under it.
        /// </summary>
        [Test]
        public void FromTestResult_WhenTestAssemblySuiteFailsOutsideItsTests_CollectsEveryLeafUnderIt()
        {
            ITestResultAdaptor assemblySuite = new FakeTestResultAdaptor(
                new FakeTestAdaptor(
                    "Example.Tests.dll",
                    true,
                    fullName: "Library/ScriptAssemblies/Example.Tests.dll",
                    isTestAssembly: true),
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("FirstTest", TestResultStatus.Passed, 0.1),
                    CreateTestCase("SecondTest", TestResultStatus.Passed, 0.1)
                },
                TearDownFailureMessage,
                resultState: TearDownErrorResultState);
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor> { assemblySuite },
                ChildFailureMessage,
                resultState: ChildFailureResultState);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(
                result.rerunTargetFullNames,
                Is.EqualTo(new[] { "Example.Tests.FirstTest", "Example.Tests.SecondTest" }));
        }

        /// <summary>
        /// What: a root that failed outside its tests, as a cancelled run does, is replaced by every leaf under it.
        /// </summary>
        [Test]
        public void FromTestResult_WhenRootFailsOutsideItsTests_CollectsEveryLeafUnderIt()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestSuite(
                        "PassingFixture",
                        TestResultStatus.Passed,
                        0.1,
                        new List<ITestResultAdaptor>
                        {
                            CreateTestCase("FirstTest", TestResultStatus.Passed, 0.1),
                            CreateTestCase("SecondTest", TestResultStatus.Passed, 0.1)
                        })
                },
                "Cancelled by user",
                resultState: CancelledResultState);

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(
                result.rerunTargetFullNames,
                Is.EqualTo(new[] { "Example.Tests.FirstTest", "Example.Tests.SecondTest" }));
        }

        /// <summary>
        /// What: failed leaves sharing one name are rerun once under the unsuffixed name the filter compares.
        /// </summary>
        [Test]
        public void FromTestResult_WhenDuplicateNamedLeavesFail_CollectsSharedFilterNameOnce()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCaseWithFullName("Ns.C.M(1)", -1, TestResultStatus.Failed),
                    CreateTestCaseWithFullName("Ns.C.M(1 GeneratedTestCase2)", 2, TestResultStatus.Failed)
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.rerunTargetFullNames, Is.EqualTo(new[] { "Ns.C.M(1)" }));
        }

        /// <summary>
        /// What: ToFilterName strips the GeneratedTestCase suffix only when it matches the test's own ChildIndex.
        /// </summary>
        [TestCase("Ns.C.M(1 GeneratedTestCase2)", 2, "Ns.C.M(1)")]
        [TestCase("Ns.C.M GeneratedTestCase3", 3, "Ns.C.M")]
        [TestCase("Ns.C.M(1 GeneratedTestCase2)", -1, "Ns.C.M(1 GeneratedTestCase2)")]
        public void ToFilterName_StripsOnlySuffixOfOwnChildIndex(string fullName, int childIndex, string expected)
        {
            FakeTestAdaptor test = new FakeTestAdaptor("M", false, fullName: fullName, childIndex: childIndex);

            Assert.That(SerializableTestResultConverter.ToFilterName(test), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a fully passed run has an empty, non-null rerun target list.
        /// </summary>
        [Test]
        public void FromTestResult_WhenAllTestsPass_HasNoRerunTargets()
        {
            ITestResultAdaptor resultAdaptor = CreateTestSuite(
                "RootSuite",
                TestResultStatus.Passed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1)
                });

            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(resultAdaptor);

            Assert.That(result.rerunTargetFullNames, Is.Not.Null);
            Assert.That(result.rerunTargetFullNames, Is.Empty);
        }

        /// <summary>
        /// What: a run that produced no result tree has an empty, non-null rerun target list.
        /// </summary>
        [Test]
        public void FromTestResult_WhenResultIsNull_HasNoRerunTargets()
        {
            LogAssert.Expect(LogType.Assert, "ITestResultAdaptor must not be null");
            SerializableTestResult result = SerializableTestResultConverter.FromTestResult(null);

            Assert.That(result.rerunTargetFullNames, Is.Not.Null);
            Assert.That(result.rerunTargetFullNames, Is.Empty);
        }

        // Resolves every method a method body calls, so a test can assert on the callee set
        // instead of on source text.
        private static IReadOnlyList<MethodBase> ResolveCalledMethods(MethodInfo method)
        {
            MethodBody body = method.GetMethodBody();
            Assert.That(body, Is.Not.Null, "A managed method body is required for the IL scan.");

            byte[] il = body.GetILAsByteArray();
            Assert.That(il, Is.Not.Null, "IL bytes are required for the IL scan.");

            IReadOnlyDictionary<short, OpCode> opCodesByValue = BuildOpCodeLookup();
            Type[] typeGenericArguments = method.DeclaringType.IsGenericType
                ? method.DeclaringType.GetGenericArguments()
                : Type.EmptyTypes;
            Type[] methodGenericArguments = method.IsGenericMethod
                ? method.GetGenericArguments()
                : Type.EmptyTypes;

            List<MethodBase> resolved = new List<MethodBase>();
            int offset = 0;
            while (offset < il.Length)
            {
                short opCodeValue = il[offset];
                offset++;
                if (opCodeValue == MultiByteOpCodePrefix)
                {
                    opCodeValue = (short)((MultiByteOpCodePrefix << 8) | il[offset]);
                    offset++;
                }

                Assert.That(
                    opCodesByValue.ContainsKey(opCodeValue),
                    Is.True,
                    "Unknown IL opcode 0x" + opCodeValue.ToString("X4") + "; the decoder is out of sync.");
                OpCode opCode = opCodesByValue[opCodeValue];
                if (opCode.OperandType == OperandType.InlineMethod)
                {
                    int metadataToken = BitConverter.ToInt32(il, offset);
                    resolved.Add(
                        method.Module.ResolveMethod(
                            metadataToken,
                            typeGenericArguments,
                            methodGenericArguments));
                }

                offset += MeasureOperandSize(opCode, il, offset);
            }

            return resolved;
        }

        // Why the OpCodes reflection table: decoding every instruction exactly keeps token reads
        // aligned, so no invalid token is ever passed to ResolveMethod.
        private static IReadOnlyDictionary<short, OpCode> BuildOpCodeLookup()
        {
            Dictionary<short, OpCode> lookup = new Dictionary<short, OpCode>();
            FieldInfo[] fields = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static);
            for (int index = 0; index < fields.Length; index++)
            {
                if (fields[index].FieldType != typeof(OpCode))
                {
                    continue;
                }

                OpCode opCode = (OpCode)fields[index].GetValue(null);
                lookup[opCode.Value] = opCode;
            }

            return lookup;
        }

        private static int MeasureOperandSize(OpCode opCode, byte[] il, int operandOffset)
        {
            if (opCode.OperandType == OperandType.InlineSwitch)
            {
                int caseCount = BitConverter.ToInt32(il, operandOffset);
                return SwitchCaseCountSize + (caseCount * SwitchCaseSize);
            }

            if (opCode.OperandType == OperandType.InlineNone)
            {
                return 0;
            }

            if (opCode.OperandType == OperandType.ShortInlineBrTarget
                || opCode.OperandType == OperandType.ShortInlineI
                || opCode.OperandType == OperandType.ShortInlineVar)
            {
                return 1;
            }

            if (opCode.OperandType == OperandType.InlineVar)
            {
                return 2;
            }

            if (opCode.OperandType == OperandType.InlineI8 || opCode.OperandType == OperandType.InlineR)
            {
                return 8;
            }

            return 4;
        }

        private static XmlDocument SaveResultAndLoadXml(ITestResultAdaptor result, out string filePath)
        {
            filePath = NUnitXmlResultExporter.SaveTestResultAsXml(result);
            XmlDocument document = new XmlDocument();
            document.Load(filePath);
            return document;
        }

        private static void DeleteIfExists(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                return;
            }

            if (!File.Exists(filePath))
            {
                return;
            }

            File.Delete(filePath);
        }

        private static ITestResultAdaptor CreateTestSuite(
            string name,
            TestResultStatus status,
            double durationSeconds,
            IReadOnlyList<ITestResultAdaptor> children,
            string message = "",
            string stackTrace = "",
            string resultState = null)
        {
            FakeTestAdaptor test = new FakeTestAdaptor(name, true);
            return new FakeTestResultAdaptor(
                test,
                status,
                durationSeconds,
                children,
                message,
                stackTrace,
                resultState);
        }

        // Mirrors how Unity reports a fixture whose OneTimeTearDown threw: the fixture is Failed at
        // the TearDown site with the teardown message while its only test keeps Passed, and the root
        // rolls it up as a child failure.
        private static ITestResultAdaptor CreateRunWithFailedTearDownFixture()
        {
            return CreateTestSuite(
                "RootSuite",
                TestResultStatus.Failed,
                0.1,
                new List<ITestResultAdaptor>
                {
                    CreateTestSuite(
                        "TearDownFixture",
                        TestResultStatus.Failed,
                        0.1,
                        new List<ITestResultAdaptor>
                        {
                            CreateTestCase("PassingTest", TestResultStatus.Passed, 0.1)
                        },
                        TearDownFailureMessage,
                        "--TearDown\n  at Example.Tests.TearDownFixture.TearDownOnce () [0x00000] in /ignored/path.cs:1\n  (at Assets/Tests/TearDownFixture.cs:12)",
                        TearDownErrorResultState)
                },
                ChildFailureMessage,
                resultState: ChildFailureResultState);
        }

        private static ITestResultAdaptor CreateTestCase(
            string name,
            TestResultStatus status,
            double durationSeconds,
            string message = "",
            string stackTrace = "")
        {
            FakeTestAdaptor test = new FakeTestAdaptor(name, false);
            return new FakeTestResultAdaptor(
                test,
                status,
                durationSeconds,
                new List<ITestResultAdaptor>(),
                message,
                stackTrace);
        }

        // Builds a leaf with a full name and ChildIndex as Unity reports them, for duplicate-name cases.
        private static ITestResultAdaptor CreateTestCaseWithFullName(
            string fullName,
            int childIndex,
            TestResultStatus status)
        {
            FakeTestAdaptor test = new FakeTestAdaptor(fullName, false, fullName: fullName, childIndex: childIndex);
            return new FakeTestResultAdaptor(test, status, 0.1, new List<ITestResultAdaptor>());
        }

        private sealed class FakeTestResultAdaptor : ITestResultAdaptor
        {
            private readonly ITestAdaptor _test;
            private readonly TestResultStatus _status;
            private readonly double _durationSeconds;
            private readonly IReadOnlyList<ITestResultAdaptor> _children;
            private readonly string _message;
            private readonly string _stackTrace;
            private readonly string _resultState;

            public FakeTestResultAdaptor(
                ITestAdaptor test,
                TestResultStatus status,
                double durationSeconds,
                IReadOnlyList<ITestResultAdaptor> children,
                string message = "",
                string stackTrace = "",
                string resultState = null)
            {
                _test = test;
                _status = status;
                _durationSeconds = durationSeconds;
                _children = children;
                _message = message ?? string.Empty;
                _stackTrace = stackTrace ?? string.Empty;
                _resultState = resultState ?? status.ToString();
            }

            public ITestAdaptor Test => _test;
            public string Name => _test.Name;
            public string FullName => _test.FullName;
            public string ResultState => _resultState;
            public TestResultStatus TestStatus => _status;
            public double Duration => _durationSeconds;
            public DateTime StartTime => new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            public DateTime EndTime => StartTime.AddSeconds(_durationSeconds);
            public string Message => _message;
            public string StackTrace => _stackTrace;
            public int AssertCount => 0;
            public int FailCount => CountByStatus(TestResultStatus.Failed);
            public int PassCount => CountByStatus(TestResultStatus.Passed);
            public int SkipCount => CountByStatus(TestResultStatus.Skipped);
            public int InconclusiveCount => CountByStatus(TestResultStatus.Inconclusive);
            public bool HasChildren => _children.Count > 0;
            public IEnumerable<ITestResultAdaptor> Children => _children;
            public string Output => string.Empty;

            public NUnitTNode ToXml()
            {
                return new NUnitTNode("test-result");
            }

            private int CountByStatus(TestResultStatus status)
            {
                if (!_test.IsSuite)
                {
                    return _status == status ? 1 : 0;
                }

                int count = 0;
                foreach (ITestResultAdaptor child in _children)
                {
                    if (child.TestStatus == status)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        private sealed class FakeTestAdaptor : ITestAdaptor
        {
            private readonly string _name;
            private readonly bool _isSuite;
            private readonly string _fullName;
            private readonly int _childIndex;
            private readonly bool _isTestAssembly;

            // Why childIndex defaults to -1: Unity reports -1 for every test without a duplicate name.
            public FakeTestAdaptor(
                string name,
                bool isSuite,
                string fullName = null,
                int childIndex = -1,
                bool isTestAssembly = false)
            {
                _name = name;
                _isSuite = isSuite;
                _fullName = fullName ?? $"Example.Tests.{name}";
                _childIndex = childIndex;
                _isTestAssembly = isTestAssembly;
            }

            public string Id => FullName;
            public string Name => _name;
            public string FullName => _fullName;
            public int TestCaseCount => _isSuite ? 0 : 1;
            public bool HasChildren => false;
            public bool IsSuite => _isSuite;
            public IEnumerable<ITestAdaptor> Children => new List<ITestAdaptor>();
            public ITestAdaptor Parent => null;
            public int TestCaseTimeout => 0;
            public NUnitTypeInfo TypeInfo => null;
            public NUnitMethodInfo Method => null;
            public object[] Arguments => Array.Empty<object>();
            public string[] Categories => Array.Empty<string>();
            public bool IsTestAssembly => _isTestAssembly;
            public TestRunState RunState => TestRunState.Runnable;
            public string Description => string.Empty;
            public string SkipReason => string.Empty;
            public string ParentId => string.Empty;
            public string ParentFullName => string.Empty;
            public string UniqueName => FullName;
            public string ParentUniqueName => string.Empty;
            public int ChildIndex => _childIndex;
            public TestRunnerMode TestMode => TestRunnerMode.EditMode;
        }
    }
}
