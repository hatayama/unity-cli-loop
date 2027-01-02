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
        [TestCase("host.Note(host.Count());")]
        [TestCase("host?.Self.Note(host.Count());")]
        public async Task Run_SymbolDefinedInAnotherFile_DoesNotCount(string statements)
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
                    [neighborPath] = WriteEdited(neighborPath, string.Empty, CompiledNeighborRun, NeighborRun(statements))
                });

            Assert.That(result.Methods.Select(row => row.Kind), Is.All.EqualTo(HotReloadMethodOutcomeKind.Patched));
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
            string edited = WithFreshClass();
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

        private static async Task AssertSumAsync(string head, string statements, string added, int expected)
        {
            string path = PathOf("HotReloadConditionalCallHost.cs");
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { path },
                WriteEdited(path, head, CompiledRun, added + "        public int Run()\n        {\n            " + statements + " return Sum;"),
                CancellationToken.None);

            HotReloadMethodOutcome outcome = result.Methods.Single(row => row.Method.Contains(".Run("));
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            HotReloadConditionalCallHost host = new HotReloadConditionalCallHost();
            Assert.That(host.Run(), Is.EqualTo(expected));
            Assert.That(host.Counted, Is.EqualTo(expected / 5));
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
