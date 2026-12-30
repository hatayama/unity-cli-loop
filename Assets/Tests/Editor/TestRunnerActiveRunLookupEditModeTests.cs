using System;

using NUnit.Framework;
using UnityEditor.TestTools.TestRunner.Api;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// EditMode coverage that the installed Test Framework tells which runs have not ended yet.
    /// </summary>
    public sealed class TestRunnerActiveRunLookupEditModeTests
    {
        /// <summary>
        /// Verifies the service tells the run that executes this test from one that has ended, and gives no answer
        /// without a run to ask about. A Test Framework with other internal names would silently bring the fixed
        /// wait back after every run.
        /// </summary>
        [Test]
        public void IsRunActive_WithTheInstalledTestFramework_TellsTheRunOfThisTestFromAnEndedOne()
        {
            Type runHolderType =
                typeof(TestRunnerApi).Assembly.GetType(TestRunnerActiveRunLookup.RunHolderTypeName);
            Func<string[]> readActiveRunGuids = TestRunnerActiveRunLookup.Resolve(runHolderType);
            Assert.That(readActiveRunGuids, Is.Not.Null);
            string[] activeRunGuids = readActiveRunGuids();
            Assert.That(activeRunGuids, Is.Not.Empty);
            UnityTestFrameworkExecutionService executionService = new UnityTestFrameworkExecutionService();

            Assert.That(executionService.IsRunActive(activeRunGuids[0]), Is.True);
            Assert.That(executionService.IsRunActive("ended-run"), Is.False);
            Assert.That(executionService.IsRunActive(null), Is.Null);
        }

        /// <summary>
        /// Verifies the service knows that a run is going on without being told which one, as a run that somebody
        /// started in the Test Runner window has no GUID this tool knows.
        /// </summary>
        [Test]
        public void IsAnyRunActive_WhileATestRuns_IsTrue()
        {
            UnityTestFrameworkExecutionService executionService = new UnityTestFrameworkExecutionService();

            Assert.That(executionService.IsAnyRunActive(), Is.True);
        }

        /// <summary>
        /// Verifies that no run can be going on without the Test Framework.
        /// </summary>
        [Test]
        public void IsAnyRunActive_WithoutTheTestFramework_IsFalse()
        {
            TestFrameworkUnavailableExecutionService executionService = new TestFrameworkUnavailableExecutionService();

            Assert.That(executionService.IsAnyRunActive(), Is.False);
        }
    }
}
