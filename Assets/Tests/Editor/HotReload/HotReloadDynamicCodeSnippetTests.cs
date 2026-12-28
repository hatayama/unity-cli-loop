using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Verifies that a dynamic-code snippet that already ran reaches the methods a later hot reload patched.
    /// Only Release code optimization inlines short methods, so only there would a snippet miss the patch; the
    /// scheduled Release run of CI includes this class.
    /// </summary>
    public class HotReloadDynamicCodeSnippetTests
    {
        private const string FixtureNamespace = "io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.";

        private HotReloadDomainTestScope _scope;

        [SetUp]
        public void SetUp()
        {
            _scope = new HotReloadDomainTestScope();
        }

        [TearDown]
        public void TearDown()
        {
            _scope.Dispose();
        }

        /// <summary>
        /// Verifies the compiled snippet returns the patched values when it runs again after a hot reload, for
        /// a snippet of statements, one that declares a type, and one that is a class of its own.
        /// </summary>
        [TestCase("return {0};", "HotReloadStatementSnippetFixture", 1)]
        [TestCase("return T.Sum();\nstatic class T {{ public static int Sum() => {0}; }}", "HotReloadDeclaredTypeSnippetFixture", 10)]
        [TestCase("public class SnippetCommand {{ public object Execute() {{ return {0}; }} }}", "HotReloadClassSnippetFixture", 100)]
        public async Task RunAgain_AfterAHotReload_ReachesThePatchedMethods(
            string snippetFormat,
            string fixtureName,
            int compiledValue)
        {
            string fixture = FixtureNamespace + fixtureName;
            string snippet = string.Format(
                snippetFormat,
                $"{fixture}.StaticValue() + new {fixture}().InstanceValue() + new {fixture}().PropertyValue");
            Assembly compiled = await CompileAsync(snippet);
            Assert.That(Run(compiled), Is.EqualTo(3 * compiledValue), "Precondition: compiled values.");

            HotReloadOrchestratorResult patched = await ReloadFixtureAsync(compiledValue, 2 * compiledValue);
            Assert.That(
                patched.Methods.Count(outcome => outcome.Kind == HotReloadMethodOutcomeKind.Patched),
                Is.EqualTo(3),
                "Precondition: every member must be patched.");

            Assert.That(Run(compiled), Is.EqualTo(6 * compiledValue));
        }

        /// <summary>
        /// Verifies every form of a snippet compiles into an assembly that tells Mono not to inline into it,
        /// which holds in Debug code optimization too.
        /// </summary>
        [TestCase("return 1;")]
        [TestCase("return new T();\nclass T { }")]
        [TestCase("using System;\npublic class SnippetCommand { public object Execute() { return 1; } }")]
        public async Task Compile_WithAnySnippetForm_TurnsInliningOff(string snippet)
        {
            Assembly compiled = await CompileAsync(snippet);

            DebuggableAttribute attribute = compiled.GetCustomAttribute<DebuggableAttribute>();
            Assert.That(attribute, Is.Not.Null);
            Assert.That(attribute.IsJITOptimizerDisabled, Is.True);
        }

        private static async Task<Assembly> CompileAsync(string snippet)
        {
            using DynamicCodeCompiler compiler = new();
            CompilationResult compiled = await compiler.CompileAsync(
                new CompilationRequest
                {
                    Code = snippet,
                    ClassName = "SnippetCommand",
                    Namespace = DynamicCodeConstants.DEFAULT_NAMESPACE
                },
                CancellationToken.None);
            Assert.That(compiled.Success, Is.True, "Precondition: the snippet must compile.");
            return compiled.CompiledAssembly;
        }

        // The snippets await nothing, so a returned task is already complete.
        private static object Run(Assembly assembly)
        {
            Type command = Array.Find(assembly.GetTypes(), type => type.Name == "SnippetCommand");
            object instance = Activator.CreateInstance(command);
            MethodInfo execute = command.GetMethod("Execute");
            if (execute != null)
            {
                return execute.Invoke(instance, Array.Empty<object>());
            }

            Task<object> task = (Task<object>)command.GetMethod("ExecuteAsync").Invoke(
                instance,
                new object[] { new Dictionary<string, object>(), CancellationToken.None });
            Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            return task.Result;
        }

        private static Task<HotReloadOrchestratorResult> ReloadFixtureAsync(int compiledValue, int value)
        {
            string fixturePath = Path.GetFullPath(Path.Combine(
                Application.dataPath, "Tests", "Editor", "HotReload", "HotReloadDynamicCodeSnippetFixture.cs"));
            string edited = File.ReadAllText(fixturePath)
                .Replace($"return {compiledValue};", $"return {value};", StringComparison.Ordinal)
                .Replace($"=> {compiledValue};", $"=> {value};", StringComparison.Ordinal);
            string directory = Path.GetFullPath(Path.Combine(
                Application.dataPath, "..", HotReloadConstants.TestSourcesRelativeDirectory));
            Directory.CreateDirectory(directory);
            string editedPath = Path.Combine(directory, "DynamicCodeSnippetFixture.cs");
            File.WriteAllText(editedPath, edited);
            return HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { fixturePath },
                editedPath,
                CancellationToken.None);
        }
    }
}
