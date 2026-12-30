using System;
using System.Collections.Generic;
using NUnit.Framework;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.UnitTests
{
    /// <summary>
    /// Pure unit coverage for the lookup of the runs that the Test Framework has not ended yet.
    /// </summary>
    [TestFixture]
    public class TestRunnerActiveRunLookupTests
    {
        [TestCase(typeof(PublicListHolder))]
        [TestCase(typeof(PrivateListHolder))]
        public void Resolve_WhenTheHolderHasTheKnownShape_ShouldReadOnlyTheRunsThatHaveNotEnded(Type runHolderType)
        {
            // Verifies the public list of TF 1.x and the private list of TF 2.0, and that an ended run which is still
            // listed is left out.
            Func<string[]> readActiveRunGuids = TestRunnerActiveRunLookup.Resolve(runHolderType);

            Assert.That(readActiveRunGuids, Is.Not.Null);
            Assert.That(readActiveRunGuids(), Is.EqualTo(new[] { "active" }));
        }

        [TestCase(null)]
        [TestCase(typeof(HolderWithoutList))]
        [TestCase(typeof(HolderOfRunsWithoutState))]
        [TestCase(typeof(HolderOfRunsWithNamedState))]
        public void Resolve_WhenTheHolderHasAnotherShape_ShouldReturnNull(Type runHolderType)
        {
            // Verifies an unknown Test Framework is reported as unknown, so that the caller falls back to its fixed
            // wait instead of failing a finished run.
            Assert.That(TestRunnerActiveRunLookup.Resolve(runHolderType), Is.Null);
        }

        // The Test Framework inherits the instance in the same way, from ScriptableSingleton.
        private abstract class Singleton<T> where T : new()
        {
            public static T instance { get; } = new T();
        }

        private sealed class Run
        {
            public string guid;
            public bool isRunning;

            internal static List<Run> OneEndedAndOneActive()
            {
                return new List<Run>
                {
                    new Run { guid = "ended", isRunning = false },
                    new Run { guid = "active", isRunning = true }
                };
            }
        }

        private sealed class PublicListHolder : Singleton<PublicListHolder>
        {
            public List<Run> TestRuns = Run.OneEndedAndOneActive();
        }

        private sealed class PrivateListHolder : Singleton<PrivateListHolder>
        {
            private List<Run> TestRuns = Run.OneEndedAndOneActive();
        }

        private sealed class HolderWithoutList : Singleton<HolderWithoutList>
        {
        }

        private sealed class RunWithoutState
        {
            public string guid = "run";
        }

        private sealed class HolderOfRunsWithoutState : Singleton<HolderOfRunsWithoutState>
        {
            public List<RunWithoutState> TestRuns = new List<RunWithoutState> { new RunWithoutState() };
        }

        private sealed class RunWithNamedState
        {
            public string guid = "run";
            public string isRunning = "Cleanup";
        }

        private sealed class HolderOfRunsWithNamedState : Singleton<HolderOfRunsWithNamedState>
        {
            public List<RunWithNamedState> TestRuns = new List<RunWithNamedState> { new RunWithNamedState() };
        }
    }
}
