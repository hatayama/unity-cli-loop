using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// The table of what hot reload does with each way of using a member, for each way the member
    /// can be out of reach of other assemblies. Closures and async bodies run as ordinary code of
    /// another assembly, so a use there has to be rewritten, left as it is, or refused.
    /// </summary>
    /// <remarks>
    /// Why the expected outcome is written out for each cell instead of derived: several steps judge
    /// a use, and a use that all of them overlook is applied and fails only when it runs. An outcome
    /// that comes from the same rules could not show that.
    /// </remarks>
    public sealed class HotReloadMemberUseTableTests
    {
        private const string HostFileName = "HotReloadMemberUseHost.cs";
        private const int UntouchedSum = 77;
        private const string Applied = "+";
        private const string FailsWhenItRuns = "r";

        private static readonly Dictionary<string, HotReloadMethodOutcomeKind> OutcomeKinds =
            new Dictionary<string, HotReloadMethodOutcomeKind>
            {
                [Applied] = HotReloadMethodOutcomeKind.Patched,
                ["-"] = HotReloadMethodOutcomeKind.Skipped,
                ["c"] = HotReloadMethodOutcomeKind.Failed,
                [FailsWhenItRuns] = HotReloadMethodOutcomeKind.Patched,
            };

        // For each placeholder, the member that stands for each column of the table.
        private static readonly Dictionary<string, string[]> Members = new Dictionary<string, string[]>
        {
            // open, hidden getter, hidden setter, hidden
            ["{P}"] = new[] { "Open", "HiddenGet", "HiddenSet", "Hidden" },
            ["{I}"] = new[] { "0", "0L", "\"0\"", "'0'" },
            ["{Q}"] = new[] { "OpenPart", "HiddenGetPart", "HiddenSetPart", "HiddenPart" },

            // open, hidden
            ["{F}"] = new[] { "OpenField", "HiddenField" },
            ["{M}"] = new[] { "OpenMethod", "HiddenMethod" },
            ["{S}"] = new[] { "OpenStaticMethod", "HiddenStaticMethod" },
            ["{X}"] = new[] { "OpenExtension", "HiddenExtension" },
            ["{N}"] = new[] { "0", "'0'" },
            ["{C}"] = new[] { "OpenConst", "HiddenConst" },
            ["{E}"] = new[] { "OpenEvent", "HiddenEvent" },
        };

        // The marks stand in the order of Members:
        // + the use is applied and does what it says
        // - the use is refused, and the compiled body keeps running
        // c known fault: not refused, and the code made from it does not compile
        // r known fault: reported as applied, and fails when it runs
        private static readonly Use[] Uses =
        {
            // Properties
            new Use("+ + + +", "got = other.{P};", got: 7),
            new Use("+ + + +", "got = {P};", got: 7),
            new Use("+ + + +", "other.{P} = 5;", otherDelta: -2),
            new Use("+ + + +", "{P} = 5;", ownDelta: -2),
            new Use("+ + + +", "(other.{P}) = 5;", otherDelta: -2),
            new Use("+ + - -", "got = other.{P} = 5;", got: 5, otherDelta: -2),
            new Use("+ - + +", "other.{P} += 5;", otherDelta: 5),
            new Use("+ - - -", "other.{P}++;", otherDelta: 1),
            new Use("+ - - -", "got = ++other.{P};", got: 8, otherDelta: 1),
            new Use("+ + - -", "int rest; (other.{P}, rest) = (5, 1);", otherDelta: -2),
            new Use("+ - + -", "got = other?.{P} ?? 0;", got: 7),
            new Use("+ c + c", "got = other?.Self.{P} ?? 0;", got: 7),
            new Use("+ c + c", "HotReloadMemberUseHost[] all = { other }; got = all?[0].{P} ?? 0;", got: 7),
            new Use("+ + - -", "got = new HotReloadMemberUseHost { {P} = 5 }.Sum();", got: 75),
            new Use("+ - + -", "got = other is { {P}: 7 } ? 1 : 0;", got: 1),
            new Use("+ + + +", "got = nameof(other.{P}).Length > 0 ? 1 : 0;", got: 1),

            // Indexers
            new Use("+ - + -", "got = other[{I}];", got: 7),
            new Use("+ + - -", "other[{I}] = 5;", otherDelta: -2),
            new Use("+ + - -", "(other[{I}]) = 5;", otherDelta: -2),
            new Use("+ - - -", "other[{I}] += 5;", otherDelta: 5),
            new Use("+ - - -", "other[{I}]++;", otherDelta: 1),
            new Use("+ + - -", "int rest; (other[{I}], rest) = (5, 1);", otherDelta: -2),
            new Use("+ - + -", "got = other?[{I}] ?? 0;", got: 7),
            new Use("+ - + -", "got = other?.Self[{I}] ?? 0;", got: 7),
            new Use("+ + - -", "got = new HotReloadMemberUseHost { [{I}] = 5 }.Sum();", got: 75),

            // Properties that return an object, which the use goes on with
            new Use("+ + + +", "got = other.{Q}.Number;", got: 7),
            new Use("+ + + +", "other.{Q}.Number = 5;", otherDelta: -2),
            new Use("+ - + -", "got = other?.{Q}.Number ?? 0;", got: 7),
            new Use("+ + + +", "got = other.{Q}?.Number ?? 0;", got: 7),
            new Use("+ - - -", "got = new HotReloadMemberUseHost { {Q} = { Number = 5 } }.Sum();", got: 75),
            new Use("+ + - -", "got = new HotReloadMemberUseHost { {Q} = { } }.Sum();", got: 77),
            new Use("+ - + -", "got = other is { {Q}: { Number: 7 } } ? 1 : 0;", got: 1),

            // Fields
            new Use("+ +", "got = other.{F};", got: 7),
            new Use("+ +", "got = {F};", got: 7),
            new Use("+ +", "other.{F} = 5;", otherDelta: -2),
            new Use("+ +", "{F} = 5;", ownDelta: -2),
            new Use("+ +", "got = other.{F} = 5;", got: 5, otherDelta: -2),
            new Use("+ +", "other.{F} += 5;", otherDelta: 5),
            new Use("+ +", "other.{F}++;", otherDelta: 1),
            new Use("+ +", "int rest; (other.{F}, rest) = (5, 1);", otherDelta: -2),
            new Use("+ +", "ref int place = ref other.{F}; place = 5;", otherDelta: -2, isAllowedInAsync: false),
            new Use("+ +", "System.Threading.Interlocked.Add(ref other.{F}, 5);", otherDelta: 5),
            new Use("+ -", "got = other?.{F} ?? 0;", got: 7),
            new Use("+ c", "got = other?.Self.{F} ?? 0;", got: 7),
            new Use("+ -", "got = new HotReloadMemberUseHost { {F} = 5 }.Sum();", got: 75),
            new Use("+ -", "got = other is { {F}: 7 } ? 1 : 0;", got: 1),

            // Methods
            new Use("+ +", "got = other.{M}(1);", got: 8),
            new Use("+ +", "got = {M}(1);", got: 8),
            new Use("+ -", "got = other?.{M}(1) ?? 0;", got: 8),
            new Use("+ -", "got = other?.Self.{M}(1) ?? 0;", got: 8),
            new Use("+ -", "System.Func<int, int> call = other.{M}; got = call(1);", got: 8),
            new Use("+ +", "got = {S}(1);", got: 8),
            new Use("+ +", "got = HotReloadMemberUseHost.{S}(1);", got: 8),
            new Use("+ -", "System.Func<int, int> call = {S}; got = call(1);", got: 8),
            new Use("+ +", "got = other.{X}(1);", got: 8),
            new Use("+ -", "got = other?.{X}(1) ?? 0;", got: 8),
            new Use("+ +", "got = HotReloadMemberUseExtensions.{X}(other, 1);", got: 8),

            // Constructors and constants
            new Use("+ -", "got = new HotReloadMemberUseHost({N}).Sum();", got: 77),
            new Use("+ +", "got = {C};", got: 7),
            new Use("+ +", "got = HotReloadMemberUseHost.{C};", got: 7),

            // Events
            new Use("+ r", "other.{E} += value => got += value; other.Raise(3);", got: 3),
            new Use("+ r", "{E} += value => got += value; Raise(3);", got: 3),
            new Use("+ r", "other.{E} -= null;"),
            new Use("+ +", "got = other.{E} == null ? 1 : 0;", got: 1),
            new Use("+ +", "other.{E} = value => got += value; other.Raise(3);", got: 3),
            new Use("+ +", "other.{E} = value => got += value; other.{E}(3);", got: 3),
            new Use("+ +", "other.{E} = value => got += value; other.{E}?.Invoke(3);", got: 3),
        };

        private HotReloadDomainTestScope _scope;

        [SetUp]
        public void SetUp()
        {
            _scope = new HotReloadDomainTestScope();
            HotReloadAutoRefreshHold.SyncToActiveChanges();
        }

        [TearDown]
        public void TearDown()
        {
            _scope.Dispose();
            HotReloadAutoRefreshHold.SyncToActiveChanges();
        }

        /// <summary>
        /// What: a use in a closure has the outcome that its mark in the table names: applied with
        /// the result its source says, refused with the compiled body kept, or a known fault.
        /// </summary>
        [TestCaseSource(nameof(Cells))]
        public async Task Run_UseInAClosure_HasTheOutcomeOfTheTable(string statements, string mark, int expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "InClosure",
                "return -1;",
                "System.Func<int> run = () => { " + BodyOf(statements) + " }; return run();");

            Assert.That(outcome.Kind, Is.EqualTo(OutcomeKinds[mark]), outcome.Reason);
            if (mark == FailsWhenItRuns)
            {
                Assert.Throws<MethodAccessException>(
                    () => new HotReloadMemberUseHost().InClosure(new HotReloadMemberUseHost()));
                return;
            }

            int actual = new HotReloadMemberUseHost().InClosure(new HotReloadMemberUseHost());
            Assert.That(actual, Is.EqualTo(mark == Applied ? expected : -1), outcome.Reason);
        }

        /// <summary>
        /// What: the same use in an async body, which is rewritten as a whole, has the same outcome.
        /// </summary>
        [TestCaseSource(nameof(CellsAllowedInAsync))]
        public async Task Run_UseInAnAsyncBody_HasTheOutcomeOfTheTable(string statements, string mark, int expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync("InAsync", "return -2;", BodyOf(statements));

            Assert.That(outcome.Kind, Is.EqualTo(OutcomeKinds[mark]), outcome.Reason);
            Task<int> run = new HotReloadMemberUseHost().InAsync(new HotReloadMemberUseHost());
            if (mark == FailsWhenItRuns)
            {
                Assert.That(run.Exception?.InnerException, Is.TypeOf<MethodAccessException>());
                return;
            }

            Assert.That(await run, Is.EqualTo(mark == Applied ? expected : -2), outcome.Reason);
        }

        private static IEnumerable<TestCaseData> Cells()
        {
            return CellsOf(Uses);
        }

        private static IEnumerable<TestCaseData> CellsAllowedInAsync()
        {
            return CellsOf(Uses.Where(use => use.IsAllowedInAsync));
        }

        private static IEnumerable<TestCaseData> CellsOf(IEnumerable<Use> uses)
        {
            foreach (Use use in uses)
            {
                string placeholder = PlaceholderIn(use.Statements);
                string[] marks = use.Marks.Split(' ');
                Assert.That(marks.Length, Is.EqualTo(Members[placeholder].Length), use.Statements);
                for (int column = 0; column < marks.Length; column++)
                {
                    yield return new TestCaseData(
                        use.Statements.Replace(placeholder, Members[placeholder][column]),
                        marks[column],
                        use.Got * 1000000 + (UntouchedSum + use.OtherDelta) * 1000 + UntouchedSum + use.OwnDelta);
                }
            }
        }

        // The result holds the value read and both sums, each in digits of its own.
        private static string BodyOf(string statements)
        {
            return "int got = 0; " + statements + " return got * 1000000 + other.Sum() * 1000 + Sum();";
        }

        private static string PlaceholderIn(string statements)
        {
            foreach (string placeholder in Members.Keys)
            {
                if (statements.Contains(placeholder))
                {
                    return placeholder;
                }
            }

            throw new AssertionException("No placeholder in: " + statements);
        }

        // Reloads the host with the body of one method replaced, and returns the method's row.
        private static async Task<HotReloadMethodOutcome> RunEditedAsync(string methodName, string compiledBody, string editedBody)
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

        /// <summary>
        /// One row of the table: statements that use a member, which the placeholder names, and what
        /// they do when they run.
        /// </summary>
        private sealed class Use
        {
            internal Use(
                string marks,
                string statements,
                int got = 0,
                int otherDelta = 0,
                int ownDelta = 0,
                bool isAllowedInAsync = true)
            {
                Marks = marks;
                Statements = statements;
                Got = got;
                OtherDelta = otherDelta;
                OwnDelta = ownDelta;
                IsAllowedInAsync = isAllowedInAsync;
            }

            internal string Marks { get; }

            internal string Statements { get; }

            /// <summary>The value that the statements leave in the local variable "got".</summary>
            internal int Got { get; }

            /// <summary>What the statements add to the sum of the instance passed in.</summary>
            internal int OtherDelta { get; }

            /// <summary>What the statements add to the sum of the instance running them.</summary>
            internal int OwnDelta { get; }

            /// <summary>Whether C# accepts the statements in an async body at all.</summary>
            internal bool IsAllowedInAsync { get; }
        }
    }
}
