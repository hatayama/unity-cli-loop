using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Runs every cell of <see cref="HotReloadMemberUseTable"/> through a hot reload and compares
    /// what happens with the mark of the cell.
    /// </summary>
    public sealed class HotReloadMemberUseTableTests
    {
        private const string HostFileName = "HotReloadMemberUseHost.cs";
        private const int OwnSeed = 1000;
        private const int OtherSeed = 2000;

        private HotReloadDomainTestScope _scope;

        [SetUp]
        public void SetUp()
        {
            _scope = new HotReloadDomainTestScope();
            HotReloadMemberUseHost.ClearStaticEvents();
            HotReloadAutoRefreshHold.SyncToActiveChanges();
        }

        [TearDown]
        public void TearDown()
        {
            _scope.Dispose();
            HotReloadAutoRefreshHold.SyncToActiveChanges();
        }

        /// <summary>
        /// What: a use that is the only one in a closure has the outcome that its mark names.
        /// </summary>
        [TestCaseSource(nameof(ClosureCells))]
        public async Task Run_UseInAClosure_HasTheOutcomeOfItsMark(object cell)
        {
            await AssertClosureAsync((HotReloadMemberUseTable.Cell)cell, "");
        }

        /// <summary>
        /// What: a use beside one that has to be rewritten has the same outcome. Only then does the
        /// step that decides about a use see those that the step before it takes for harmless.
        /// </summary>
        [TestCaseSource(nameof(ClosureCells))]
        public async Task Run_UseBesideARewrittenOne_HasTheOutcomeOfItsMark(object cell)
        {
            await AssertClosureAsync((HotReloadMemberUseTable.Cell)cell, "int beside = HiddenField; ");
        }

        /// <summary>
        /// What: a use in an async body has the outcome that its mark names.
        /// </summary>
        [TestCaseSource(nameof(AsyncCells))]
        public async Task Run_UseInAnAsyncBody_HasTheOutcomeOfItsMark(object cell)
        {
            HotReloadMemberUseTable.Cell use = (HotReloadMemberUseTable.Cell)cell;
            HotReloadMethodOutcome outcome = await RunEditedAsync("InAsync", "return -2;", BodyOf(use.Statements));

            AssertOutcome(outcome, use.Mark);
            await AssertEffectAsync(use, outcome, -2, (own, other) => own.InAsync(other));
        }

        /// <summary>
        /// What: a plain body that reads a hidden event runs as ordinary code of another assembly as
        /// well, so its subscriptions to hidden events have to be rewritten too.
        /// </summary>
        [Test]
        public async Task Run_SubscriptionBesideAReadOfTheEvent_ChangesTheHandlers()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "InClosure",
                "return -1;",
                "HiddenEvent += HotReloadMemberUseHost.Ignore; other.HiddenEvent -= HotReloadMemberUseHost.Ignore; "
                + "return HiddenEvent.GetInvocationList().Length * 100 + other.HiddenEvent.GetInvocationList().Length;");
            HotReloadMemberUseHost own = HotReloadMemberUseHost.WithSeed(OwnSeed);
            HotReloadMemberUseHost other = HotReloadMemberUseHost.WithSeed(OtherSeed);
            int expected = (own.Values()["HiddenEvent"] + 1) * 100 + other.Values()["HiddenEvent"] - 1;

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(own.InClosure(other), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a private event of an interface is reached from the interface's own getter, although
        /// its accessor is a method of an interface that no class overrides.
        /// </summary>
        [Test]
        public async Task Run_SubscriptionToAPrivateEventOfAnInterface_CallsItsAccessor()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "get_Subscribe",
                "return () => -3;",
                "return () => { HiddenDefaultEvent += HotReloadMemberUseHost.Ignore; return Subscriptions; };");
            IHotReloadMemberUseDefault host = new HotReloadMemberUseDefault();

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(host.Subscribe(), Is.EqualTo(1));
        }

        private static IEnumerable<HotReloadMemberUseTable.Cell> ClosureCells()
        {
            return HotReloadMemberUseTable.CellsIn(HotReloadMemberUseTable.Places.Closure);
        }

        private static IEnumerable<HotReloadMemberUseTable.Cell> AsyncCells()
        {
            return HotReloadMemberUseTable.CellsIn(HotReloadMemberUseTable.Places.Async);
        }

        private static async Task AssertClosureAsync(HotReloadMemberUseTable.Cell use, string beside)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "InClosure",
                "return -1;",
                "System.Func<int> run = () => { " + beside + BodyOf(use.Statements) + " }; return run();");

            AssertOutcome(outcome, use.Mark);
            await AssertEffectAsync(use, outcome, -1, (own, other) => Task.FromResult(own.InClosure(other)));
        }

        private static string BodyOf(string statements)
        {
            return "int got = 0; HotReloadMemberUseHost made = null; " + statements + " other.Made = made; return got;";
        }

        private static void AssertOutcome(HotReloadMethodOutcome outcome, string mark)
        {
            switch (mark)
            {
                case HotReloadMemberUseTable.Applied:
                case HotReloadMemberUseTable.FailsWhenItRuns:
                    Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
                    return;
                case HotReloadMemberUseTable.Refused:
                case HotReloadMemberUseTable.RefusedWithoutNeed:
                    Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
                    return;
                default:
                    throw new AssertionException("Unknown mark: " + mark);
            }
        }

        // Calls the method and compares every value of both instances, and of the one it made. A use
        // that fails when it runs is done once it has failed because of the member it names.
        private static async Task AssertEffectAsync(
            HotReloadMemberUseTable.Cell use,
            HotReloadMethodOutcome outcome,
            int compiledResult,
            Func<HotReloadMemberUseHost, HotReloadMemberUseHost, Task<int>> call)
        {
            HotReloadMemberUseHost own = HotReloadMemberUseHost.WithSeed(OwnSeed);
            HotReloadMemberUseHost other = HotReloadMemberUseHost.WithSeed(OtherSeed);
            Dictionary<string, int> ownValues = own.Values();
            Dictionary<string, int> otherValues = other.Values();
            Dictionary<string, int> madeValues = new HotReloadMemberUseHost().Values();

            if (use.Mark == HotReloadMemberUseTable.FailsWhenItRuns)
            {
                MemberAccessException exception = await CatchOutOfReachAsync(() => call(own, other));
                Assert.That(exception?.Message, Does.Contain(use.Member));
                return;
            }

            int got = await call(own, other);

            HotReloadMemberUseTable.Values expected = new HotReloadMemberUseTable.Values(
                use.Column,
                ValueOrZero(ownValues, use.Member),
                ValueOrZero(otherValues, use.Member),
                ValueOrZero(madeValues, use.Member));
            if (use.Mark != HotReloadMemberUseTable.Applied)
            {
                expected.Got = compiledResult;
            }
            else
            {
                use.Change(expected);
            }

            Assert.That(got, Is.EqualTo(expected.Got), outcome.Reason);
            AssertOnlyMemberChanged(own.Values(), ownValues, use.Member, expected.Own);
            AssertOnlyMemberChanged(other.Values(), otherValues, use.Member, expected.Other);
            Assert.That(other.Made != null, Is.EqualTo(expected.IsMade));
            if (expected.IsMade)
            {
                AssertOnlyMemberChanged(other.Made.Values(), madeValues, use.Member, expected.Made);
            }
        }

        private static int ValueOrZero(Dictionary<string, int> values, string member)
        {
            return values.TryGetValue(member, out int value) ? value : 0;
        }

        private static void AssertOnlyMemberChanged(
            Dictionary<string, int> after,
            Dictionary<string, int> before,
            string member,
            int expected)
        {
            Dictionary<string, int> expectedValues = new Dictionary<string, int>(before);
            if (before.ContainsKey(member))
            {
                expectedValues[member] = expected;
            }

            Assert.That(after, Is.EquivalentTo(expectedValues));
        }

        // Why caught here instead of with Assert.ThrowsAsync: that one blocks the main thread, which
        // the awaited call may need.
        private static async Task<MemberAccessException> CatchOutOfReachAsync(Func<Task<int>> call)
        {
            try
            {
                await call();
                return null;
            }
            catch (MemberAccessException exception)
            {
                return exception;
            }
        }

        // Reloads the host with the body of one method replaced, and returns the method's row.
        private static async Task<HotReloadMethodOutcome> RunEditedAsync(
            string methodName,
            string compiledBody,
            string editedBody)
        {
            string hostPath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", HostFileName));
            string onDisk = File.ReadAllText(hostPath);
            Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: the body must be in the host.");
            string editedPath = HotReloadTestSourceWriter.WriteEditedSource(
                "MemberUseTable.cs",
                onDisk.Replace(compiledBody, editedBody));
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath },
                editedPath,
                CancellationToken.None);
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Method.Contains("." + methodName + "("))
                {
                    return outcome;
                }
            }

            throw new AssertionException("No row for " + methodName + ".");
        }
    }
}
