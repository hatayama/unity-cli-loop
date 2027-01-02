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
    /// Whether an edited body calls a [Conditional] method exactly where the compiler would. In each
    /// edit the call adds the 5 that its argument returns.
    /// </summary>
    public sealed class HotReloadConditionalCallTests
    {
        private const string Define = "#define ULOOP_CONDITIONAL_CALL_TEST\n";
        private const string AddedMethod = "[Conditional(\"ULOOP_CONDITIONAL_CALL_TEST\")]\n        private void Added(int number) { Sum += number; }\n\n";
        private const string CompiledRun = "public int Run()\n        {\n            return -1;";
        private const string TakingFunction = "() => { int count = 0; HotReloadConditionalCallUnpassed.Take(++count); return count; }";
        private const string CompiledNeighborRun = "public int Run(HotReloadConditionalCallHost host)\n        {\n            return -1;";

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
        /// What: a call that the compiler leaves out does not run, and neither do its receiver and its
        /// arguments. Where the file defines the symbol, all of them run.
        /// </summary>
        [TestCase("Note(Count());", "")]
        [TestCase("Self.Note(Count());", "")]
        [TestCase("Self?.Note(Count());", "")]
        [TestCase("Self?.Self?.Note(Count());", "")]
        [TestCase("Action run = () => Note(Count()); run();", "")]
        [TestCase("Action run = () => Self?.Self.Note(Count()); run();", "")]
        [TestCase("Action run = () => NoteHidden(Count()); run();", "")]
        [TestCase("Action run = () => { NoteHidden(Count()); }; run();", "")]
        [TestCase("void Go() => NoteHidden(Count()); Go();", "")]
        [TestCase("Action run = () => { for (int i = 0; i < 1; NoteHidden(Count()), i++) { } }; run();", "")]
        [TestCase("Action run = () => this.NoteFromOutside(Count()); run();", "")]
        [TestCase("base.NoteBase(Count());", "")]
        [TestCase("NoteBase(Count());", "")]
        [TestCase("Added(Count());", AddedMethod)]
        [TestCase("Action run = () => Added(Count()); run();", AddedMethod)]
        public async Task Run_ConditionalCall_RunsWhereTheFileDefinesTheSymbol(string statements, string added)
        {
            await AssertSumAsync(string.Empty, statements, added, 0);
            await AssertSumAsync(Define, statements, added, 5);
        }

        /// <summary>
        /// What: the receiver of a call that is left out is not evaluated.
        /// </summary>
        [TestCase("Self.Note(Count());", 1)]
        [TestCase("Self?.Note(Count());", 1)]
        [TestCase("Self?.Self?.Note(Count());", 2)]
        [TestCase("Self.Self.NoteFromOutside(Count());", 2)]
        public async Task Run_ConditionalCallWithAReceiver_AsksForItWhereItRuns(string statements, int asked)
        {
            Assert.That((await AssertSumAsync(string.Empty, statements, string.Empty, 0)).Asked, Is.EqualTo(0));
            Assert.That((await AssertSumAsync(Define, statements, string.Empty, 5)).Asked, Is.EqualTo(asked));
        }

        /// <summary>
        /// What: a variable that the left out call declares stays one that the code after it can use.
        /// </summary>
        [TestCase("Note(int.TryParse(\"1\", out int seen) ? Count() : 0); seen = 7; Keep(seen);")]
        [TestCase("Note(int.TryParse(\"1\", out var seen) ? Count() : 0); seen = 7; Keep(seen);")]
        [TestCase("Self?.Note(int.TryParse(\"1\", out int seen) ? Count() : 0); seen = 7; Keep(seen);")]
        [TestCase("Note(int.TryParse(\"1\", out int one) & int.TryParse(\"2\", out int two) ? Count() : 0); one = 3; two = 4; Keep(one + two);")]
        [TestCase("Note((object)5 is int seen ? Count() : 0); seen = 7; Keep(seen);")]
        [TestCase("Note((object)\"\" is HotReloadConditionalCallHost seen ? 0 : Count()); seen = this; seen.Keep(7);")]
        [TestCase("Note(new { Number = 1 } is var seen ? Count() : 0); seen = new { Number = 7 }; Keep(seen.Number);")]
        [TestCase("Note(new[] { new { Number = 1 } } is var seen ? Count() : 0); seen = new[] { new { Number = 7 } }; Keep(seen[0].Number);")]
        [TestCase("Note(new[,] { { new { Number = 1 } } } is var seen ? Count() : 0); seen = new[,] { { new { Number = 7 } } }; Keep(seen[0, 0].Number);")]
        [TestCase("Action run = () => { Note(int.TryParse(\"1\", out int seen) ? Count() : 0); seen = 7; Keep(seen); }; run();")]
        [TestCase("Note(int.TryParse(\"1\", out int _) ? Count() : 0); Keep(7);")]
        [TestCase("Note((object)5 switch { int seen => Count(), _ => 0 }); { Action<int> run = seen => Keep(seen); run(7); }")]
        public async Task Run_ConditionalCallDeclaresAVariable_LeavesItToTheCodeAfterIt(string statements)
        {
            await AssertSumAndCountAsync(string.Empty, statements, string.Empty, 7, 0);
            await AssertSumAndCountAsync(Define, statements, string.Empty, 12, 1);
        }

        /// <summary>
        /// What: a symbol that the attribute names through a constant is known where the constant stands in
        /// a file that the reload is not given and only its assembly may read it.
        /// </summary>
        [TestCase("", 5)]
        [TestCase("#undef UNITY_EDITOR\n", 0)]
        public async Task Run_SymbolNamedByAConstantOfAnotherFile_IsKnown(string head, int expected)
        {
            await AssertSumAsync(head, "NoteInTheNamedEditor(Count());", string.Empty, expected);
        }

        /// <summary>
        /// What: a call stays where the constant that names its symbol is not known.
        /// </summary>
        [Test]
        public async Task Run_SymbolNamedByAnUnknownConstant_KeepsTheCall()
        {
            await AssertSumAsync(
                string.Empty,
                "Added(Count());",
                AddedMethod.Replace("\"ULOOP_CONDITIONAL_CALL_TEST\"", "HotReloadConditionalCallUnpassed.Missing"),
                5);
        }

        /// <summary>
        /// What: a call stays where another method of the name fits as well and is not conditional.
        /// </summary>
        [TestCase("HotReloadConditionalCallUnpassed.Put(this, Count());", 1)]
        [TestCase("HotReloadConditionalCallUnpassed.Swap(this, HotReloadConditionalCallUnpassed.Another());", 0)]
        public async Task Run_AnotherMethodMayBeMeant_KeepsTheCall(string statements, int counted)
        {
            await AssertSumAndCountAsync(string.Empty, statements, string.Empty, 5, counted);
        }

        /// <summary>
        /// What: an edit is refused where a private method, which the patch would call in the place or for the
        /// argument, makes a call look like one that the compiler leaves out.
        /// </summary>
        [TestCase("HotReloadConditionalCallUnpassed.Send(HotReloadConditionalCallUnpassed.Make(1));", "HotReloadConditionalCallUnpassed.Make(int)")]
        [TestCase("int number = 0; HotReloadConditionalCallSink.Send(++number); Keep(number);", "HotReloadConditionalCallSink.Send(int)")]
        public async Task Run_PrivateMethodMakesACallConditional_IsRefused(string statements, string named)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(string.Empty, statements, string.Empty);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain(named));
        }

        /// <summary>
        /// What: the call of an added method on a value from another file, which hot reload finds by its name,
        /// is left out like any other.
        /// </summary>
        [Test]
        public async Task Run_AddedMethodOnAValueOfAnotherFile_IsLeftOutToo()
        {
            await AssertSumAsync(string.Empty, "HotReloadConditionalCallUnpassed.Another().Added(Count());", AddedMethod.Replace("private", "public"), 0);
        }

        /// <summary>
        /// What: the called method is known where only the assembly of the edited file may use a part of
        /// the call: a better match that is internal, and an internal value as the argument.
        /// </summary>
        [TestCase("", "HotReloadConditionalCallUnpassed.Weigh(Count());", 1)]
        [TestCase("#undef DEBUG\n", "System.Diagnostics.Debug.WriteLine(HotReloadConditionalCallUnpassed.EditorSymbol + Count());", 0)]
        public async Task Run_CallUsesAnInternalMember_IsJudgedByTheCalledMethod(string head, string statements, int counted)
        {
            await AssertSumAndCountAsync(head, statements, string.Empty, 0, counted);
        }

        /// <summary>
        /// What: 'nameof', which calls no method, is not taken for a call that the compiler leaves out.
        /// </summary>
        [TestCase("Keep(nameof(Count).Length);")]
        [TestCase("Action run = () => Keep(nameof(Count).Length); run();")]
        public async Task Run_Nameof_Stays(string statements)
        {
            await AssertSumAndCountAsync(string.Empty, statements, string.Empty, 5, 0);
        }

        /// <summary>
        /// What: one defined symbol of several is enough, a symbol of the project counts, and a file can
        /// take a symbol back.
        /// </summary>
        [TestCase("", 5)]
        [TestCase("#undef UNITY_EDITOR\n", 0)]
        [TestCase("#undef UNITY_EDITOR\n" + Define, 5)]
        [TestCase(Define + "#undef ULOOP_CONDITIONAL_CALL_TEST\n#undef UNITY_EDITOR\n", 0)]
        [TestCase("#if !UNITY_EDITOR\n#undef UNITY_EDITOR\n#endif\n", 5)]
        [TestCase("#undef UNITY_EDITOR\n#if UNITY_EDITOR\n" + Define + "#endif\n", 0)]
        public async Task Run_CallWithTwoSymbols_RunsWhereOneIsDefined(string head, int expected)
        {
            await AssertSumAsync(head, "Action run = () => NoteInEditor(Count()); run();", string.Empty, expected);
        }

        /// <summary>
        /// What: a symbol that one file defines does not count for another file of the same reload.
        /// </summary>
        [TestCase("host.Note(host.Count());", "")]
        [TestCase("host?.Self.Note(host.Count());", "")]
        [TestCase("HotReloadConditionalCallUnpassed.Note(host, host.Count());", "")]
        [TestCase("HotReloadConditionalCallUnpassed.NoteInternal(host, host.Count());", "")]
        [TestCase("System.Action run = () => HotReloadConditionalCallUnpassed.Note(host, host.Count()); run();", "")]
        [TestCase("return _added();", "private System.Func<int> _added = " + TakingFunction + ";")]
        [TestCase("return Added();", "private System.Func<int> Added { get; } = " + TakingFunction + ";")]
        [TestCase("return Added();", "private event System.Func<int> Added = " + TakingFunction + ";")]
        public async Task Run_SymbolDefinedInAnotherFile_DoesNotCount(string statements, string added)
        {
            string hostPath = PathOf("HotReloadConditionalCallHost.cs");
            string neighborPath = PathOf("HotReloadConditionalCallNeighbor.cs");
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, neighborPath },
                null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = WriteEdited(hostPath, Define, CompiledRun, "public int Run()\n        {\n            Note(Count()); return Sum;"),
                    [neighborPath] = WriteEdited(neighborPath, string.Empty, CompiledNeighborRun, added + "\n        " + NeighborRun(statements))
                });

            Assert.That(
                result.Methods.Where(row => row.Method.Contains(".Run(")).Select(row => row.Kind + row.Reason),
                Is.EqualTo(new[] { "Patched", "Patched" }));
            Assert.That(new HotReloadConditionalCallHost().Run(), Is.EqualTo(5));
            Assert.That(new HotReloadConditionalCallNeighbor().Run(new HotReloadConditionalCallHost()), Is.EqualTo(0));
        }

        /// <summary>
        /// What: a class that the edit adds is compiled with the symbols that its file defines, whatever
        /// stands around the using directives of the file.
        /// </summary>
        [TestCase("", 1)]
        [TestCase(Define, 7)]
        [TestCase(Define + "using System;\n", 7)]
        [TestCase("#if UNITY_EDITOR\nusing System;\n#endif\n", 1)]
        [TestCase("#if !UNITY_EDITOR\n" + Define + "#endif\n#undef UNITY_EDITOR\nusing System;\n", 1)]
        public async Task Run_AddedClassInAFileWithASymbol_SeesTheSymbol(string head, int expected)
        {
            HotReloadOrchestratorResult result = await RunNeighborAsync(head + WithFreshClass());

            HotReloadMethodOutcome outcome = result.Methods.Single(row => row.Method.Contains("Neighbor.Run("));
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadConditionalCallNeighbor().Run(new HotReloadConditionalCallHost()), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: an added class whose text stays the same is not taken for unchanged when its file
        /// defines another symbol.
        /// </summary>
        [Test]
        public async Task Run_SymbolDefinedAfterAClassWasAdded_RequiresACompileForTheClass()
        {
            string edited = WithFreshClass().Replace(" + 2;", ";").Replace(" + 1;", ";");
            await RunNeighborAsync(edited);

            HotReloadOrchestratorResult result = await RunNeighborAsync(Define + edited);

            HotReloadIntroducedTypeOutcome outcome = result.IntroducedTypes.Single();
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadIntroducedTypeOutcomeKind.Failed));
            Assert.That(outcome.Reason, Does.Contain("Declaration differences: defines"));
        }

        /// <summary>
        /// What: a file keeps its symbols when a class that an earlier reload added is taken out of it.
        /// </summary>
        [Test]
        public async Task Run_EditedAfterAClassWasAdded_SeesTheSymbolOfTheFile()
        {
            string added = Define + WithFreshClass();
            await RunNeighborAsync(added);

            HotReloadOrchestratorResult result = await RunNeighborAsync(
                added.Replace("return HotReloadConditionalCallFresh.Run(host);", "host.Note(5); return HotReloadConditionalCallFresh.Run(host);"));

            Assert.That(result.IntroducedTypes.Single().Kind, Is.EqualTo(HotReloadIntroducedTypeOutcomeKind.AlreadyActive));
            Assert.That(new HotReloadConditionalCallNeighbor().Run(new HotReloadConditionalCallHost()), Is.EqualTo(12));
        }

        /// <summary>
        /// What: an edit that only changes the symbols of a file is reported, because the methods it
        /// leaves as they are keep the calls of the last compile. A line that changes nothing is not.
        /// </summary>
        [TestCase(Define, 1)]
        [TestCase("#undef UNITY_EDITOR\n", 1)]
        [TestCase("#define UNITY_EDITOR\n", 0)]
        [TestCase("#undef ULOOP_CONDITIONAL_CALL_TEST\n", 0)]
        public async Task Run_OnlyTheSymbolsChange_IsReported(string head, int expected)
        {
            HotReloadOrchestratorResult result = await RunNeighborAsync(head + File.ReadAllText(PathOf("HotReloadConditionalCallNeighbor.cs")));

            Assert.That(result.Warnings.Count(warning => warning.Contains("'#define' or '#undef'")), Is.EqualTo(expected), string.Join("\n", result.Warnings));
        }

        private static Task<HotReloadConditionalCallHost> AssertSumAsync(string head, string statements, string added, int expected)
        {
            return AssertSumAndCountAsync(head, statements, added, expected, expected / 5);
        }

        // Runs the edited method on a new host, and returns that.
        private static async Task<HotReloadConditionalCallHost> AssertSumAndCountAsync(
            string head,
            string statements,
            string added,
            int expected,
            int counted)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(head, statements, added);
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            HotReloadConditionalCallHost host = new HotReloadConditionalCallHost();
            Assert.That(host.Run(), Is.EqualTo(expected));
            Assert.That(host.Counted, Is.EqualTo(counted));
            return host;
        }

        private static async Task<HotReloadMethodOutcome> RunEditedAsync(string head, string statements, string added)
        {
            string path = PathOf("HotReloadConditionalCallHost.cs");
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { path },
                WriteEdited(path, head, CompiledRun, added + "        public int Run()\n        {\n            " + statements + " return Sum;"),
                CancellationToken.None);
            return result.Methods.Single(row => row.Method.Contains(".Run("));
        }

        // The neighbor's file with a class that the edit adds, which the edited method calls.
        private static string WithFreshClass()
        {
            string added = "public class HotReloadConditionalCallFresh\n    {\n        public static int Run(HotReloadConditionalCallHost host)\n        {\n"
                + "            host.Note(5);\n#if ULOOP_CONDITIONAL_CALL_TEST\n            return host.Sum + 2;\n#else\n            return host.Sum + 1;\n#endif\n        }\n    }\n\n    ";
            return File.ReadAllText(PathOf("HotReloadConditionalCallNeighbor.cs"))
                .Replace(CompiledNeighborRun, NeighborRun("return HotReloadConditionalCallFresh.Run(host);"))
                .Replace("public class HotReloadConditionalCallNeighbor", added + "public class HotReloadConditionalCallNeighbor");
        }

        private static Task<HotReloadOrchestratorResult> RunNeighborAsync(string edited)
        {
            return HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { PathOf("HotReloadConditionalCallNeighbor.cs") },
                HotReloadTestSourceWriter.WriteEditedSource("HotReloadConditionalCallNeighbor.cs", edited),
                CancellationToken.None);
        }

        private static string NeighborRun(string statements)
        {
            return "public int Run(HotReloadConditionalCallHost host)\n        {\n            " + statements
                + (statements.StartsWith("return") ? string.Empty : " return host.Sum;");
        }

        private static string PathOf(string fileName)
        {
            return Path.GetFullPath(Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", fileName));
        }

        private static string WriteEdited(string path, string head, string compiled, string edited)
        {
            string onDisk = File.ReadAllText(path);
            Assert.That(onDisk, Does.Contain(compiled), "Precondition: the code must be in the file.");
            return HotReloadTestSourceWriter.WriteEditedSource(Path.GetFileName(path), head + onDisk.Replace(compiled, edited));
        }
    }
}
