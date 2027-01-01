using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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

        private const string OtherFileName = "HotReloadUnimplementedPartialHost.Other.cs";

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
        /// What: a method that another part implements, and one that this edit implements, are called.
        /// </summary>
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

        /// <summary>
        /// What: a call is refused when this edit deletes the implementation, in the file of the call
        /// or in another one passed with it. The running assembly still holds the method.
        /// </summary>
        [TestCase(true, "DeletedHere(ref number);", "DeletedHere(ref int)")]
        [TestCase(false, "ImplementedElsewhere(ref number);", "ImplementedElsewhere(ref int)")]
        public async Task Run_CallOfAMethodWhoseImplementationThisEditDeletes_IsRefused(bool isInTheSameFile, string call, string named)
        {
            string hostPath = PathOf(HostFileName);
            string otherPath = PathOf(OtherFileName);
            string host = File.ReadAllText(hostPath).Replace("return -1;", "int number = 1; " + call + " return number;");
            string other = File.ReadAllText(otherPath);
            string edited = Regex.Replace(
                isInTheSameFile ? host : other,
                @"partial void (DeletedHere|ImplementedElsewhere)\(ref int number\)\s*\{[^}]*\}",
                string.Empty);
            Assert.That(edited, Is.Not.EqualTo(isInTheSameFile ? host : other), "Precondition: the implementation must be in the file.");
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, otherPath },
                null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource("UnimplementedPartial.cs", isInTheSameFile ? edited : host),
                    [otherPath] = HotReloadTestSourceWriter.WriteEditedSource("UnimplementedPartialOther.cs", isInTheSameFile ? other : edited)
                });

            AssertRefused(result.Methods.Single(row => row.Method.Contains(".Run(")), named);
        }

        /// <summary>
        /// What: a call is refused as well when the deleted implementation names a type that a file
        /// outside the reload declares in the same class.
        /// </summary>
        [Test]
        public async Task Run_CallOfADeletedImplementationThatNamesATypeOfAnotherPart_IsRefused()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                "return -1;",
                "int number = 1; Nested(default, ref number); return number;",
                "partial void Nested(HotReloadUnimplementedPartialKind kind, ref int number) { number += 92; }",
                string.Empty);

            AssertRefused(outcome, "Nested(io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.HotReloadUnimplementedPartialHost.HotReloadUnimplementedPartialKind, ref int)");
        }

        /// <summary>
        /// What: a call is refused as well when the deleted implementation names a type through a global
        /// using directive.
        /// </summary>
        [Test]
        public async Task Run_CallOfADeletedImplementationThatNamesATypeByAGlobalUsing_IsRefused()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                "return -1;",
                "int number = 1; GloballyNamed(null, ref number); return number;",
                "partial void GloballyNamed(HotReloadGlobalAlias builder, ref int number) { number += 93; }",
                string.Empty);

            AssertRefused(outcome, "GloballyNamed(System.Text.StringBuilder, ref int)");
        }

        /// <summary>
        /// What: a call is refused when this edit turns an ordinary method into a declaration that no
        /// part implements.
        /// </summary>
        [Test]
        public async Task Run_CallOfAnOrdinaryMethodMadeADeclaration_IsRefused()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                "return -1;",
                "int number = 1; Ordinary(ref number); return number;",
                "private void Ordinary(ref int number) { number += 90; }",
                "partial void Ordinary(ref int number);");

            AssertRefused(outcome, "Ordinary(ref int)");
        }

        /// <summary>
        /// What: a call is applied when no source ever held the implementation that the running
        /// assembly holds, as with a source generator, also when a source holds the one of an overload.
        /// </summary>
        [TestCase("DeletedHere")]
        [TestCase("Overloaded")]
        [TestCase("Required")]
        public async Task Run_CallOfAMethodThatOnlyTheCompiledTypeImplements_IsApplied(string method)
        {
            TransformWorkerClientResult result = await CallMethodThatNoSourceImplementsAsync(method, hasSnapshot: true);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.skipped.Select(row => row.method), Has.None.Contains(".Run("));
            Assert.That(result.Output.entries.Select(entry => entry.methodName), Has.Member("Run"));
        }

        /// <summary>
        /// What: when the source of the last compile is not known, the same call is refused, because the
        /// edit may have deleted the implementation. One that the type does not compile without is called.
        /// </summary>
        [TestCase("DeletedHere", true)]
        [TestCase("Required", false)]
        public async Task Run_CallOfAMethodWhoseImplementationMayBeDeleted_IsRefused(string method, bool isRefused)
        {
            TransformWorkerClientResult result = await CallMethodThatNoSourceImplementsAsync(method, hasSnapshot: false);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.skipped.Any(row => row.method.Contains(".Run(")), Is.EqualTo(isRefused));
            Assert.That(result.Output.entries.Any(entry => entry.methodName == "Run"), Is.Not.EqualTo(isRefused));
        }

        private static async Task<TransformWorkerClientResult> CallMethodThatNoSourceImplementsAsync(string method, bool hasSnapshot)
        {
            string compiled = File.ReadAllText(PathOf(HostFileName));
            string withoutImplementation = Regex.Replace(
                compiled,
                @"partial void " + method + @"\(ref int number\) \{[^}]*\}",
                string.Empty);
            Assert.That(withoutImplementation, Is.Not.EqualTo(compiled), "Precondition: the implementation must be in the file.");
            string editedPath = HotReloadTestSourceWriter.WriteEditedSource(
                "UnimplementedPartial.cs",
                withoutImplementation.Replace("return -1;", "int number = 1; " + method + "(ref number); return number;"));
            TransformWorkerInputDto input = TransformWorkerClientTests.BuildInputForSource(
                editedPath,
                "Assets/Tests/Editor/HotReload/" + HostFileName,
                hasSnapshot ? withoutImplementation : null);
            input.changedSiblingScanComplete = true;
            return await HotReloadCompositionRoot.Services.TransformWorkerClient.RunAsync(input, CancellationToken.None);
        }

        /// <summary>
        /// What: a declaration without an implementation, compiled or added in this edit, is no method
        /// to report and no edit to warn about.
        /// </summary>
        [TestCase("partial void DeclaredHere(ref int number);", "partial void DeclaredHere(ref int number);")]
        [TestCase("partial void DeclaredHere(ref int number);", "partial void DeclaredHere(ref int number); partial void AddedHere(int number);")]
        public async Task Run_DeclarationWithoutAnImplementation_IsNotReported(string compiled, string edited)
        {
            HotReloadOrchestratorResult result = await RunAsync(HostFileName, "return -1;", "return 7;", compiled, edited);

            Assert.That(result.Methods, Has.Count.EqualTo(1));
            Assert.That(result.Warnings, Has.None.Contains("outside method bodies"));
            Assert.That(new HotReloadUnimplementedPartialHost().Run(), Is.EqualTo(7));
        }

        /// <summary>
        /// What: in a file that both declares and implements a partial method, an edit of the
        /// implementation is the only one that is applied.
        /// </summary>
        [Test]
        public async Task Run_ImplementationBesideItsDeclaration_IsTheOnlyEditApplied()
        {
            HotReloadOrchestratorResult result = await RunAsync(OtherFileName, "number += 40;", "number += 41;");

            Assert.That(result.Methods.Select(row => row.Method), Has.Exactly(1).Contains("Implemented("));
            Assert.That(result.Methods, Has.Count.EqualTo(1));
            Assert.That(result.Warnings, Has.None.Contains("duplicate"));
            Assert.That(new HotReloadUnimplementedPartialHost().NumberOfOther(), Is.EqualTo(41));
        }

        /// <summary>
        /// What: a partial method that the edit turns into an ordinary one is edited, not removed.
        /// </summary>
        [Test]
        public async Task Run_DeclarationAndImplementationMergedIntoOneMethod_IsNotReportedAsRemoved()
        {
            HotReloadOrchestratorResult result = await RunAsync(
                OtherFileName,
                "number += 82;",
                "number += 83;",
                "partial void Merged(ref int number);\n\n        partial void Merged(ref int number)",
                "private void Merged(ref int number)");

            Assert.That(result.Methods.Select(row => row.Method), Has.Exactly(1).Contains("Merged("));
            Assert.That(result.Warnings, Has.None.Contains("no longer call them"));
        }

        /// <summary>
        /// What: a reload of the file that declares a partial method keeps the applied edit of its
        /// implementation in another file.
        /// </summary>
        [Test]
        public async Task Run_DeclarationReloadedAfterTheImplementation_KeepsTheEditOfTheImplementation()
        {
            await RunAsync(OtherFileName, "number += 70;", "number += 71;");
            await RunAsync(HostFileName, "return -1;", "int number = 0; ImplementedElsewhere(ref number); return number;");

            Assert.That(new HotReloadUnimplementedPartialHost().Run(), Is.EqualTo(71));
        }

        private static string PathOf(string fileName)
        {
            return Path.GetFullPath(Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", fileName));
        }

        private static void AssertRefused(HotReloadMethodOutcome outcome, string named)
        {
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("." + named + "'"));
            Assert.That(outcome.Reason, Does.Contain("whose implementation hot reload does not find"));
        }

        // Changes one body of the host and, when given, one declaration.
        private static async Task<HotReloadMethodOutcome> RunEditedAsync(
            string methodName,
            string compiledBody,
            string editedBody,
            string compiledDeclaration = null,
            string editedDeclaration = null)
        {
            HotReloadOrchestratorResult result = await RunAsync(
                HostFileName,
                compiledBody,
                editedBody,
                compiledDeclaration,
                editedDeclaration);
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Method.Contains("." + methodName + "("))
                {
                    return outcome;
                }
            }

            throw new AssertionException("No row for " + methodName + ". " + string.Join(" ", result.Methods.Select(row => row.Method + ": " + row.Reason)));
        }

        private static async Task<HotReloadOrchestratorResult> RunAsync(
            string fileName,
            string compiledBody,
            string editedBody,
            string compiledDeclaration = null,
            string editedDeclaration = null)
        {
            string hostPath = PathOf(fileName);
            string onDisk = File.ReadAllText(hostPath);
            Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: the body must be in the host.");
            string edited = onDisk.Replace(compiledBody, editedBody);
            if (compiledDeclaration != null)
            {
                Assert.That(onDisk, Does.Contain(compiledDeclaration), "Precondition: the declaration must be in the host.");
                edited = edited.Replace(compiledDeclaration, editedDeclaration);
            }

            return await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath },
                HotReloadTestSourceWriter.WriteEditedSource("UnimplementedPartial.cs", edited),
                CancellationToken.None);
        }
    }
}
