using System.IO;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Covers members that an edit makes public in the source while the running ones still have the
    /// visibility they were compiled with.
    /// </summary>
    public sealed class HotReloadWidenedMemberTests
    {
        private const string HostFileName = "HotReloadWidenedMemberHost.cs";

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
        /// What: a lambda that uses such a member is refused, with a reason that names the member, and
        /// the same use in the method's own statements is applied.
        /// </summary>
        [TestCase("internal int Field", "public int Field", "Field", 1, "Field")]
        [TestCase("internal static int StaticField", "public static int StaticField", "StaticField", 2, "StaticField")]
        [TestCase("internal int Digits", "public int Digits", "Digits", 4, "Digits")]
        [TestCase("internal int Digits", "public int Digits", "Digits += 2", 6, "Digits")]
        [TestCase("internal set;", "set;", "OnlySetHidden = 3", 3, "OnlySetHidden")]
        [TestCase("internal int this[", "public int this[", "this[1]", 8, "this[int]")]
        [TestCase("internal int Method(int", "public int Method(int", "Method(1)", 9, "Method(int)")]
        [TestCase("internal T Return(T", "public T Return(T", "new HotReloadWidenedMemberBox<int>().Return(15)", 15, "Return(T)")]
        [TestCase("protected int ProtectedMethod", "public int ProtectedMethod", "ProtectedMethod()", 9, "ProtectedMethod()")]
        [TestCase("internal HotReloadWidenedMemberHost(", "public HotReloadWidenedMemberHost(", "new HotReloadWidenedMemberHost(5).FieldValue", 5, "HotReloadWidenedMemberHost(int)")]
        [TestCase("internal static class", "public static class", "HotReloadWidenedMemberHiddenClass.Method()", 12, "HotReloadWidenedMemberHiddenClass")]
        [TestCase("internal static class", "public static class", "HotReloadWidenedMemberHiddenClass.ExtensionMethod(this)", 13, "HotReloadWidenedMemberHiddenClass")]
        [TestCase("internal static class", "public static class", "this.ExtensionMethod()", 13, "HotReloadWidenedMemberHiddenClass")]
        public async Task Run_MemberMadePublic_IsRefusedOnlyInALambda(
            string compiled,
            string edited,
            string use,
            int expected,
            string named)
        {
            HotReloadMethodOutcome lambda = await RunEditedAsync("Run", compiled, edited, "return -1;", "Func<int> run = () => " + use + "; return run();");
            AssertRefused(lambda, named);

            HotReloadMethodOutcome statement = await RunEditedAsync("Run", compiled, edited, "return -1;", "return " + use + ";");
            Assert.That(statement.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), statement.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a subscription to such an event is refused in a lambda, also when the event belongs to
        /// a generic class, and applied in the method's own statements.
        /// </summary>
        [TestCase("internal event Action<int> Changed", "public event Action<int> Changed", "HotReloadWidenedMemberHost item = new HotReloadWidenedMemberHost();", "Changed")]
        [TestCase("internal event Action<T> Filled", "public event Action<T> Filled", "HotReloadWidenedMemberBox<int> item = new HotReloadWidenedMemberBox<int>();", "Filled")]
        public async Task Run_EventMadePublic_IsRefusedOnlyInALambda(string compiled, string edited, string item, string named)
        {
            HotReloadMethodOutcome lambda = await RunEditedAsync(
                "Run",
                compiled,
                edited,
                "return -1;",
                item + " Action run = () => item." + named + " += value => { }; run(); return item.HandlerCount;");
            AssertRefused(lambda, named);

            HotReloadMethodOutcome statement = await RunEditedAsync(
                "Run",
                compiled,
                edited,
                "return -1;",
                item + " item." + named + " += null; return item.HandlerCount + 20;");
            Assert.That(statement.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), statement.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(20));
        }

        /// <summary>
        /// What: a call that only the compiler writes counts as a use.
        /// </summary>
        [TestCase("internal void Deconstruct", "public void Deconstruct", "(int first, int second) = this; return first + second;", "Deconstruct(out int, out int)")]
        [TestCase("internal IEnumerator<int> GetEnumerator", "public IEnumerator<int> GetEnumerator", "int sum = 0; foreach (int item in this) { sum += item; } return sum;", "GetEnumerator()")]
        [TestCase("internal set { Last", "set { Last", "HotReloadWidenedMemberTail tail = new HotReloadWidenedMemberTail(); tail[^1] = 5; return tail.Last;", "this[int]")]
        [TestCase("internal set { Last", "set { Last", "HotReloadWidenedMemberTail tail = new HotReloadWidenedMemberTail(); int rest; (tail[^1], rest) = (5, 6); return tail.Last + rest;", "this[int]")]
        public async Task Run_MethodMadePublicCalledByTheCompiler_IsRefusedInALambda(string compiled, string edited, string statements, string named)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                compiled,
                edited,
                "return -1;",
                "Func<int> run = () => { " + statements + " }; return run();");

            AssertRefused(outcome, named);
        }

        /// <summary>
        /// What: all of an async body, of an added method, of a getter that needs an accessor, and of a
        /// body that raises an event runs outside the member's assembly, so a use in their own statements is refused as well.
        /// </summary>
        [TestCase("RunAsync", "public Task<int> RunAsync()\n        {\n            return Task.FromResult(-3);", "public async Task<int> RunAsync()\n        {\n            await Task.Yield(); return Field;")]
        [TestCase("Added", "        public int Run()\n", "        public int Added() { return Field; }\n\n        public int Run()\n")]
        [TestCase("get_RunValue", "return -2;", "Func<int> run = () => _unchanged; return run() + Field;")]
        [TestCase("Run", "return -1;", "Unwatched?.Invoke(); return Field;")]
        public async Task Run_BodyOutsideTheAssemblyUsesAMemberMadePublic_IsRefused(string method, string compiledBody, string editedBody)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(method, "internal int Field", "public int Field", compiledBody, editedBody);

            AssertRefused(outcome, "Field");
        }

        /// <summary>
        /// What: a lambda is not refused for a constant, whose value the compiler writes into the body,
        /// for a name, for reading through the accessor that was public before, for another overload,
        /// for a member that is still private, for an event that it reads, or for
        /// an extension method of a type from elsewhere, which an accessor stands for.
        /// </summary>
        [TestCase("internal const int Constant", "public const int Constant", "Constant", 3)]
        [TestCase("internal int Field", "public int Field", "nameof(Field).Length", 5)]
        [TestCase("internal set;", "set;", "OnlySetHidden", 5)]
        [TestCase("internal int Method(int", "public int Method(int", "Method(\"ab\")", 2)]
        [TestCase("internal int Field", "public int Field", "_unchanged", 6)]
        [TestCase("internal event Action<int> Changed", "public event Action<int> Changed", "Changed == null ? 7 : 8", 7)]
        [TestCase("internal static class", "public static class", "3.ExtensionOfNumber()", 17)]
        public async Task Run_LambdaBesideAMemberMadePublic_IsApplied(string compiled, string edited, string use, int expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync("Run", compiled, edited, "return -1;", "Func<int> run = () => " + use + "; return run();");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(expected));
        }

        private static void AssertRefused(HotReloadMethodOutcome outcome, string named)
        {
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain(named + "'"));
            Assert.That(outcome.Reason, Does.Contain("this edit makes visible to other assemblies"));
        }

        // Changes one declaration and one body of the host.
        private static async Task<HotReloadMethodOutcome> RunEditedAsync(
            string methodName,
            string compiledDeclaration,
            string editedDeclaration,
            string compiledBody,
            string editedBody)
        {
            string hostPath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", HostFileName));
            string onDisk = File.ReadAllText(hostPath);
            Assert.That(onDisk, Does.Contain(compiledDeclaration), "Precondition: the declaration must be in the host.");
            Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: the body must be in the host.");
            string edited = onDisk.Replace(compiledBody, editedBody).Replace(compiledDeclaration, editedDeclaration);
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath },
                HotReloadTestSourceWriter.WriteEditedSource("WidenedMember.cs", edited),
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
