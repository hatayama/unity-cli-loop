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
    /// What hot reload does with a member that an edit adds where only the compiler calls it. The
    /// class under edit inherits members of the same names, which would answer instead.
    /// </summary>
    public sealed class HotReloadCompilerCalledTests
    {
        private const string HostFileName = "HotReloadCompilerCalledHost.cs";
        private const string ExtensionsFileName = "HotReloadCompilerCalledExtensions.cs";
        private const string AddedParts = "public new void Deconstruct(out int first, out int second) { first = 10; second = 20; }";
        private const string AddedAdd = "public new void Add(int number) { Sum += number * 10; }";
        private const string TakeApart = "(int first, int second) = this; return first + second;";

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
        /// What: each syntax that leaves the call to the compiler is refused with a reason that names the
        /// added member, also where the compiled class has none that it hides.
        /// </summary>
        [TestCase(AddedParts, TakeApart, "Deconstruct(out int, out int)")]
        [TestCase("public void Deconstruct(out int first, out string second) { first = 10; second = null; }", "return this is (10, null) ? 1 : 0;", "Deconstruct(out int, out string)")]
        [TestCase("public new IEnumerator<int> GetEnumerator() { yield return 30; }", "foreach (int number in this) { return number; } return 0;", "GetEnumerator()")]
        [TestCase("public new int Select(Func<int, int> selector) { return selector(40); }", "return from number in this select number + 1;", "Select(System.Func<int, int>)")]
        [TestCase("public int Where(Func<int, bool> filter) { return 41; }", "return from number in this where number > 1 select number;", "Where(System.Func<int, bool>)")]
        [TestCase(AddedAdd, "return new HotReloadCompilerCalledHost { 5 }.Sum;", "Add(int)")]
        [TestCase("public void Add(string text) { Sum += text.Length; }", "return new HotReloadCompilerCalledHost { \"five\" }.Sum;", "Add(string)")]
        [TestCase("public void Add<T>(T item) { Sum += 100; }", "return new HotReloadCompilerCalledHost { 'c' }.Sum;", "Add<T>(T)")]
        [TestCase("public int Slice(int start, int length) { return start + length; }", "return this[1..3];", "Slice(int, int)")]
        [TestCase("public new int Length => 60;", "return this[^1];", "Length")]
        public async Task Run_AddedMemberThatOnlyTheCompilerCalls_IsRefused(string added, string statements, string named)
        {
            AssertRefused(await RunEditedAsync("Run", added, "public int Run()\n        {\n            return -1;", "public int Run()\n        {\n            " + statements), named);
        }

        /// <summary>
        /// What: the use is refused in every kind of body.
        /// </summary>
        [TestCase("Run", "public int Run()\n        {\n            return -1;", "public int Run()\n        {\n            Func<int> run = () => { " + TakeApart + " }; return run();", AddedParts, "Deconstruct(out int, out int)")]
        [TestCase("get_Value", "get { return -1; }", "get { " + TakeApart + " }", AddedParts, "Deconstruct(out int, out int)")]
        [TestCase("RunAsync", "public Task<int> RunAsync()\n        {\n            return Task.FromResult(-1);", "public async Task<int> RunAsync()\n        {\n            await Task.Yield(); " + TakeApart, AddedParts, "Deconstruct(out int, out int)")]
        [TestCase("Added", "        public int Run()\n", "        public int Added() { " + TakeApart + " }\n\n        public int Run()\n", AddedParts, "Deconstruct(out int, out int)")]
        [TestCase("RunAsync", "public Task<int> RunAsync()\n        {\n            return Task.FromResult(-1);", "public async Task<int> RunAsync()\n        {\n            return await this;", "public new TaskAwaiter<int> GetAwaiter() { return Task.FromResult(50).GetAwaiter(); }", "GetAwaiter()")]
        public async Task Run_AddedMemberInAnotherKindOfBody_IsRefused(
            string method,
            string compiled,
            string edited,
            string added,
            string named)
        {
            AssertRefused(await RunEditedAsync(method, added, compiled, edited), named);
        }

        /// <summary>
        /// What: an added field whose initializer leaves the call of an added member to the compiler is
        /// refused.
        /// </summary>
        [Test]
        public async Task Run_AddedFieldStartsWithSuchACall_IsRefused()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                AddedParts + " private Func<int> _seed = () => { (int first, int second) = new HotReloadCompilerCalledHost(); return first + second; };",
                "return -1;\n        }\n\n        public Task",
                "return _seed();\n        }\n\n        public Task");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("'_seed'"));
        }

        /// <summary>
        /// What: a call that the source names reaches the added member, and syntax that calls a compiled
        /// member is applied beside an added one.
        /// </summary>
        [TestCase(AddedParts, "Deconstruct(out int first, out int second); return first + second;", 30)]
        [TestCase("public int Unrelated() { return 9; }", TakeApart, 3)]
        [TestCase(AddedAdd, "Trace(new HotReloadCompilerCalledHost { 5 }); return 9;", 9)]
        [TestCase("private Func<int> _seed = () => { (int first, int second) = new HotReloadCompilerCalledHost(); return first + second; };", "return _seed();", 3)]
        public async Task Run_CallThatTheAddedMemberDoesNotHide_IsApplied(string added, string statements, int expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run", added, "public int Run()\n        {\n            return -1;", "public int Run()\n        {\n            " + statements);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadCompilerCalledHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a class that the edit adds does not call the hidden method instead of the added one.
        /// </summary>
        [TestCase(AddedParts, "(int first, int second) = new HotReloadCompilerCalledHost(); return first + second;", "Deconstruct(out int, out int)")]
        [TestCase("public new int Length => 60;", "return new HotReloadCompilerCalledHost()[^1];", "Length")]
        public async Task Run_AddedClassLeavesTheCallToTheCompiler_IsRefused(string added, string statements, string named)
        {
            string path = PathOf(HostFileName);
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { path },
                WriteEdited(
                    path,
                    ("return -1;\n        }\n\n        public Task", "return HotReloadCompilerCalledFresh.Read();\n        }\n\n        public Task"),
                    ("        public int Value\n", "        " + added + "\n\n        public int Value\n"),
                    ("    /// <summary>\n    /// The class that the tests edit.", "    public class HotReloadCompilerCalledFresh\n    {\n        public static int Read()\n        {\n            " + statements + "\n        }\n    }\n\n    /// <summary>\n    /// The class that the tests edit.")),
                CancellationToken.None);

            AssertRefused(result.Methods.Single(row => row.Method.Contains(".Read(")), named);
        }

        /// <summary>
        /// What: an added field is refused as well where the added member belongs to a class that an
        /// earlier reload added.
        /// </summary>
        [Test]
        public async Task Run_AddedFieldUsesAClassAddedBefore_IsRefused()
        {
            string path = PathOf(HostFileName);
            (string, string) fresh = (
                "    /// <summary>\n    /// The class that the tests edit.",
                "    public class HotReloadCompilerCalledFresh : HotReloadCompilerCalledBase\n    {\n        // Members\n    }\n\n    /// <summary>\n    /// The class that the tests edit.");
            await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(new[] { path }, WriteEdited(path, fresh), CancellationToken.None);

            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { path },
                WriteEdited(
                    path,
                    fresh,
                    ("        // Members\n", "        " + AddedParts + "\n"),
                    ("        public int Value\n", "        private Func<int> _seed = () => { (int first, int second) = new HotReloadCompilerCalledFresh(); return first + second; };\n\n        public int Value\n"),
                    ("return -1;\n        }\n\n        public Task", "return _seed();\n        }\n\n        public Task")),
                CancellationToken.None);

            HotReloadMethodOutcome outcome = result.Methods.Single(row => row.Method.Contains("Host.Run("));
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("'_seed'"));
        }

        /// <summary>
        /// What: an extension method that the edit adds in another file is refused as well, when both files
        /// are reloaded together and when the other one was reloaded before.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public async Task Run_ExtensionMethodAddedInAnotherFile_IsRefused(bool together)
        {
            string hostPath = PathOf(HostFileName);
            string extensionsPath = PathOf(ExtensionsFileName);
            Dictionary<string, string> sources = new Dictionary<string, string>
            {
                [hostPath] = WriteEdited(hostPath, ("public int Run()\n        {\n            return -1;", "public int Run()\n        {\n            (int first, int second) = 5; return first + second;")),
                [extensionsPath] = WriteEdited(extensionsPath, ("        public static int Doubled", "        public static void Deconstruct(this int number, out int first, out int second) { first = number; second = 1; }\n\n        public static int Doubled"))
            };
            if (!together)
            {
                await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(new[] { extensionsPath }, null, CancellationToken.None, sources);
            }

            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                together ? new[] { hostPath, extensionsPath } : new[] { hostPath }, null, CancellationToken.None, sources);

            AssertRefused(result.Methods.Single(row => row.Method.Contains(".Run(")), "Deconstruct(int, out int, out int)");
        }

        private static void AssertRefused(HotReloadMethodOutcome outcome, string named)
        {
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("." + named + "'"));
            Assert.That(outcome.Reason, Does.Contain("leaves the call to the compiler"));
        }

        private static async Task<HotReloadMethodOutcome> RunEditedAsync(string method, string added, string compiled, string edited)
        {
            string path = PathOf(HostFileName);
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { path },
                WriteEdited(path, (compiled, edited), ("        public int Value\n", "        " + added + "\n\n        public int Value\n")),
                CancellationToken.None);
            return result.Methods.Single(row => row.Method.Contains("." + method + "("));
        }

        private static string PathOf(string fileName)
        {
            return Path.GetFullPath(Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", fileName));
        }

        private static string WriteEdited(string path, params (string Compiled, string Edited)[] edits)
        {
            string edited = File.ReadAllText(path);
            foreach ((string compiledText, string editedText) in edits)
            {
                Assert.That(edited, Does.Contain(compiledText), "Precondition: the code must be in the file.");
                edited = edited.Replace(compiledText, editedText);
            }

            return HotReloadTestSourceWriter.WriteEditedSource(Path.GetFileName(path), edited);
        }
    }
}
