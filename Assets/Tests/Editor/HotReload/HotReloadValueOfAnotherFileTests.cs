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
    /// Edits of a class whose code takes a value from a class in a file that the reload is not given. The
    /// member that the patch calls on such a value must be the one that the edited source means.
    /// </summary>
    public sealed class HotReloadValueOfAnotherFileTests
    {
        private const string HostFileName = "HotReloadCompilerCalledHost.cs";
        private const string AddedAdd = "public new void Add(int number) { Sum += number * 10; }";
        private const string AddedParts = "public new void Deconstruct(out int first, out int second) { first = 10; second = 20; }";
        private const string Owner = "HotReloadCompilerCalledOwner owner = new HotReloadCompilerCalledOwner(); ";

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
        /// What: a use that would reach a member of the last compile instead of the one that the edit adds
        /// is refused, whether the source names the member or the compiler does.
        /// </summary>
        [TestCase("return new HotReloadCompilerCalledOwner { Host = { 5 } }.Host.Sum;", AddedAdd, "Add(int)")]
        [TestCase("System.Func<int> run = () => new HotReloadCompilerCalledOwner { Host = { 5 } }.Host.Sum; return run();", AddedAdd, "Add(int)")]
        [TestCase("(int first, int second) = new HotReloadCompilerCalledOwner().Host; return first + second;", AddedParts, "Deconstruct(out int, out int)")]
        [TestCase("foreach (int number in new HotReloadCompilerCalledOwner().Host) { return number; } return 0;", "public new IEnumerator<int> GetEnumerator() { yield return 30; }", "GetEnumerator()")]
        [TestCase("return new HotReloadCompilerCalledOwner().Host[^1];", "public new int Length => 60;", "Length")]
        [TestCase("return new HotReloadCompilerCalledOwner().Host.Length;", "public new int Length => 60;", "Length")]
        [TestCase(Owner + "owner.Host.Add(5); return owner.Host.Sum;", AddedAdd, "Add(int)")]
        [TestCase(Owner + "owner?.Host?.Add(5); return owner.Host.Sum;", AddedAdd, "Add(int)")]
        [TestCase(Owner + "System.Action<int> add = owner.Host.Add; add(5); return owner.Host.Sum;", AddedAdd, "Add(int)")]
        public async Task Run_AddedMemberHidesAnother_IsRefused(string statements, string added, string named)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(statements, added);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("." + named + "' on a value from code that this reload was not given"));
        }

        /// <summary>
        /// What: such a use is refused in a method that the edit adds, in a getter, and in the initializer
        /// of an added field.
        /// </summary>
        [TestCase("return Added();", AddedAdd + " private int Added() { " + Owner + "owner.Host.Add(5); return owner.Host.Sum; }", ".Added(", "Add(int)' on a value")]
        [TestCase("return Value;", AddedAdd, ".get_Value(", "Add(int)' on a value")]
        [TestCase("return _added();", AddedAdd + " private System.Func<int> _added = () => { " + Owner + "owner.Host.Add(5); return owner.Host.Sum; };", ".Run(", "'_added'")]
        [TestCase("return _added();", AddedAdd + " private System.Func<int> _added = () => new HotReloadCompilerCalledOwner { Host = { 5 } }.Host.Sum;", ".Run(", "'_added'")]
        public async Task Run_AddedMemberHidesAnotherInAnotherKindOfCode_IsRefused(string statements, string added, string row, string reason)
        {
            HotReloadOrchestratorResult result = await ApplyEditedAsync(
                statements, added, ("get { return -1; }", "get { " + Owner + "owner.Host.Add(5); return owner.Host.Sum; }"));

            HotReloadMethodOutcome outcome = result.Methods.Single(method => method.Method.Contains(row));
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain(reason));
        }

        /// <summary>
        /// What: a use that means the same member with and without the edit is applied, and so is the form
        /// that the refusal tells to write.
        /// </summary>
        [TestCase("HotReloadCompilerCalledHost host = new HotReloadCompilerCalledOwner().Host; host.Add(5); return host.Sum;", AddedAdd, 50)]
        [TestCase(Owner + "owner.Host.Add(5); return owner.Host.Sum;", "public void Add(string text) { Sum = 9; }", 5)]
        [TestCase("(int first, int second) = new HotReloadCompilerCalledOwner().Host; return first + second;", "public int Unrelated() { return 9; }", 3)]
        [TestCase("return HotReloadCompilerCalledInternally.Part.Number;", "private int _unrelated;", 8)]
        [TestCase("return nameof(HotReloadCompilerCalledOwner.Host.Length).Length;", "public new int Length => 60;", 6)]
        [TestCase("HotReloadCompilerCalledHost.Trace(new HotReloadCompilerCalledOwner { Host = { 5 } }); return 9;", AddedAdd, 9)]
        public async Task Run_AddedMemberHidesNone_IsApplied(string statements, string added, int expected)
        {
            await AssertAppliedAsync(statements, added, expected);
        }

        /// <summary>
        /// What: a member that the edit adds to a base class does not count where the class of the value
        /// has its own.
        /// </summary>
        [Test]
        public async Task Run_AddedMemberIsHiddenItself_IsApplied()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "return new HotReloadCompilerCalledOwner().Internally.Own();",
                "private int _unrelated;",
                ("        public int Length => 6;\n", "        public int Own() { return 70; }\n\n        public int Length => 6;\n"));

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadCompilerCalledHost().Run(), Is.EqualTo(7));
        }

        /// <summary>
        /// What: a member that the edit adds to a base class counts where the value has a class of another
        /// file that derives from it.
        /// </summary>
        [Test]
        public async Task Run_AddedMemberOfABaseHidesAnother_IsRefused()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "return new HotReloadCompilerCalledOwner().Internally.GetHashCode();",
                "private int _unrelated;",
                ("        public int Length => 6;\n", "        public new int GetHashCode() { return 70; }\n\n        public int Length => 6;\n"));

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain(".GetHashCode()' on a value from code that this reload was not given"));
        }

        /// <summary>
        /// What: a method that only its assembly may call runs where the patched method itself makes the
        /// call.
        /// </summary>
        [TestCase("return new HotReloadCompilerCalledOwner { Internally = { 5 } }.Internally.Sum;", 50)]
        [TestCase("(int first, int second) = new HotReloadCompilerCalledOwner().Internally; return first + second;", 30)]
        [TestCase(Owner + "owner.Internally.Add(5); return owner.Internally.Sum;", 50)]
        [TestCase("return new HotReloadCompilerCalledOwner().Internally.Mark;", 80)]
        [TestCase("return new HotReloadCompilerCalledOwner().Internally.Length;", 60)]
        [TestCase("return HotReloadCompilerCalledInternally.Kind();", 2)]
        [TestCase("System.Func<string> run = () => nameof(HotReloadCompilerCalledOwner.Internally.Mark); return run().Length;", 4)]
        public async Task Run_InternalMemberInTheOwnStatements_IsApplied(string statements, int expected)
        {
            await AssertAppliedAsync(statements, "private int _unrelated;", expected);
        }

        /// <summary>
        /// What: such a call is refused in code that runs apart from the patched method.
        /// </summary>
        [TestCase("System.Func<int> run = () => new HotReloadCompilerCalledOwner { Internally = { 5 } }.Internally.Sum; return run();", "Add")]
        [TestCase("System.Func<int> run = () => { (int first, int second) = new HotReloadCompilerCalledOwner().Internally; return first + second; }; return run();", "Deconstruct")]
        [TestCase("System.Func<int> run = () => { " + Owner + "owner.Internally.Add(5); return owner.Internally.Sum; }; return run();", "Add")]
        [TestCase("System.Func<int> run = () => new HotReloadCompilerCalledOwner().Internally.Mark; return run();", "Mark")]
        [TestCase("System.Func<int> run = () => new HotReloadCompilerCalledOwner().Internally.Length; return run();", "Length")]
        [TestCase("System.Func<int> run = () => HotReloadCompilerCalledInternally.Kind(); return run();", "Kind")]
        public async Task Run_InternalMemberInALambda_IsRefused(string statements, string named)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(statements, "private int _unrelated;");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.StartWith("'" + named + "' is internal to 'HotReloadCompilerCalledInternally'"));
        }

        /// <summary>
        /// What: a protected member of a base class in such a file is applied in a lambda, where an accessor
        /// stands for it.
        /// </summary>
        [Test]
        public async Task Run_ProtectedMemberInALambda_IsApplied()
        {
            HotReloadOrchestratorResult result = await ApplyEditedAsync(
                "return -1;", "private int _unrelated;", ("return -2;", "System.Func<int> run = () => Kept(); return run();"));

            HotReloadMethodOutcome outcome = result.Methods.Single(method => method.Method.Contains(".Inherit("));
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadCompilerCalledHeir().Inherit(), Is.EqualTo(90));
        }

        /// <summary>
        /// What: a method that the edit adds, and a field that starts with such a call, are refused.
        /// </summary>
        [TestCase("return Added();", "private int Added() { return HotReloadCompilerCalledInternally.Kind(); }", ".Added(", "'Kind' is internal to 'HotReloadCompilerCalledInternally'")]
        [TestCase("return _added;", "private int _added = HotReloadCompilerCalledInternally.Kind();", ".Run(", "'_added'")]
        public async Task Run_InternalMemberInAnAddedMember_IsRefused(string statements, string added, string row, string reason)
        {
            HotReloadOrchestratorResult result = await ApplyEditedAsync(statements, added);

            HotReloadMethodOutcome outcome = result.Methods.Single(method => method.Method.Contains(row));
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain(reason));
        }

        /// <summary>
        /// What: a use that the compiler takes past a private method, which the patch would call, is refused.
        /// </summary>
        [TestCase("return new HotReloadCompilerCalledOwner { Privately = { 5 } }.Privately.Sum;")]
        [TestCase("(int first, int second) = new HotReloadCompilerCalledOwner().Privately; return first + second;")]
        [TestCase(Owner + "owner.Privately.Add(5); return owner.Privately.Sum;")]
        public async Task Run_PrivateMemberHidesAnother_IsRefused(string statements)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(statements, "private int _unrelated;");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("HotReloadCompilerCalledPrivately"));
        }

        private static async Task AssertAppliedAsync(string statements, string added, int expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(statements, added);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadCompilerCalledHost().Run(), Is.EqualTo(expected));
        }

        private static async Task<HotReloadMethodOutcome> RunEditedAsync(
            string statements,
            string added,
            params (string Compiled, string Edited)[] edits)
        {
            HotReloadOrchestratorResult result = await ApplyEditedAsync(statements, added, edits);
            return result.Methods.Single(row => row.Method.Contains(".Run("));
        }

        private static async Task<HotReloadOrchestratorResult> ApplyEditedAsync(
            string statements,
            string added,
            params (string Compiled, string Edited)[] edits)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", HostFileName));
            string edited = File.ReadAllText(path);
            foreach ((string compiledText, string editedText) in edits
                .Append(("public int Run()\n        {\n            return -1;", "public int Run()\n        {\n            " + statements))
                .Append(("        public int Value\n", "        " + added + "\n\n        public int Value\n")))
            {
                Assert.That(edited, Does.Contain(compiledText), "Precondition: the code must be in the file.");
                edited = edited.Replace(compiledText, editedText);
            }

            return await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { path },
                HotReloadTestSourceWriter.WriteEditedSource(HostFileName, edited),
                CancellationToken.None);
        }
    }
}
