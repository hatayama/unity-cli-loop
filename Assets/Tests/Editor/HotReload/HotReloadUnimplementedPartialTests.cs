using System.IO;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Verifies what hot reload does with a call of a partial method that no part implements. The
    /// compiler leaves such a call out, so the running assembly has no method to call.
    /// </summary>
    public sealed class HotReloadUnimplementedPartialTests
    {
        private const string HostFileName = "HotReloadUnimplementedPartialHost.cs";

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
        /// What: the call is refused with a reason that names the method, in the method's own
        /// statements and in a lambda, with and without another use that needs an accessor.
        /// </summary>
        [TestCase("Plain();", "Plain()")]
        [TestCase("this.Plain();", "Plain()")]
        [TestCase("Shared(number);", "Shared(int)")]
        [TestCase("WithRef(ref number);", "WithRef(ref int)")]
        [TestCase("DeclaredHere(ref number);", "DeclaredHere(ref int)")]
        public async Task Run_CallOfAMethodThatNoPartImplements_IsRefused(string call, string named)
        {
            string statements = "int number = 1; " + call + " return number";
            AssertRefused(await RunEditedAsync("Run", "return -1;", statements + ";"), named);
            AssertRefused(
                await RunEditedAsync("Run", "return -1;", "Func<int> run = () => { " + statements + "; }; return run();"),
                named);
            AssertRefused(
                await RunEditedAsync("Run", "return -1;", "Func<int> run = () => { " + statements + " + _number; }; return run();"),
                named);
        }

        /// <summary>
        /// What: the call is refused in every kind of body.
        /// </summary>
        [TestCase("get_Value", "return -2;", "Plain(); return 2;")]
        [TestCase("set_Value", "_number = -3;", "Plain(); _number = value;")]
        [TestCase("RunAsync", "public Task<int> RunAsync()\n        {\n            return Task.FromResult(-4);", "public async Task<int> RunAsync()\n        {\n            await Task.Yield(); Plain(); return 4;")]
        [TestCase("Added", "        public int Number()\n", "        public int Added() { Plain(); return 5; }\n\n        public int Number()\n")]
        [TestCase("get_AddedValue", "        public int Number()\n", "        public int AddedValue { get { Plain(); return 6; } }\n\n        public int Number()\n")]
        public async Task Run_CallInAnotherKindOfBody_IsRefused(string method, string compiledBody, string editedBody)
        {
            AssertRefused(await RunEditedAsync(method, compiledBody, editedBody), "Plain()");
        }

        /// <summary>
        /// What: a method that another part implements, one that this edit implements, and one that only
        /// the compiled type implements, as with a source generator, are called.
        /// </summary>
        [TestCase("partial void Generated(ref int number) { number += 60; }", "", "Generated(ref number);", 61)]
        [TestCase("        public int Number()\n", "        public int Number()\n", "Implemented(ref number);", 41)]
        [TestCase("partial void DeclaredHere(ref int number);", "partial void DeclaredHere(ref int number); partial void DeclaredHere(ref int number) { number += 50; }", "DeclaredHere(ref number);", 51)]
        public async Task Run_CallOfAnImplementedMethod_IsApplied(string compiled, string edited, string call, int expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                "return -1;",
                "int number = 1; " + call + " return number;",
                compiled,
                edited);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadUnimplementedPartialHost().Run(), Is.EqualTo(expected));
        }

        private static void AssertRefused(HotReloadMethodOutcome outcome, string named)
        {
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("." + named + "'"));
            Assert.That(outcome.Reason, Does.Contain("no part of the type implements"));
        }

        // Changes one body of the host and, when given, one declaration.
        private static async Task<HotReloadMethodOutcome> RunEditedAsync(
            string methodName,
            string compiledBody,
            string editedBody,
            string compiledDeclaration = null,
            string editedDeclaration = null)
        {
            string hostPath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", HostFileName));
            string onDisk = File.ReadAllText(hostPath);
            Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: the body must be in the host.");
            string edited = onDisk.Replace(compiledBody, editedBody);
            if (compiledDeclaration != null)
            {
                Assert.That(onDisk, Does.Contain(compiledDeclaration), "Precondition: the declaration must be in the host.");
                edited = edited.Replace(compiledDeclaration, editedDeclaration);
            }

            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath },
                HotReloadTestSourceWriter.WriteEditedSource("UnimplementedPartial.cs", edited),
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
