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
    /// What hot reload applies does not depend on the directives that stand around the edited code,
    /// where a patch holds only one of the two that belong together.
    /// </summary>
    public class HotReloadDirectiveTests
    {
        private const string CompiledRun = "public int Run()\n        {\n            return -1;\n        }";
        private const string Fresh = "public class HotReloadDirectiveFresh\n{\n    public static int Value()\n    {\n        return 5;\n    }\n}\n";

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
        /// What: a class that the edit adds is applied with any directives around it or around the lines
        /// before it.
        /// </summary>
        [TestCase("", Fresh)]
        [TestCase("#if UNITY_EDITOR\nusing System;\n#endif\n", Fresh)]
        [TestCase("#if UNITY_EDITOR\nusing System;\n#else\nusing Missing;\n#endif\n", Fresh)]
        [TestCase("#define ULOOP_DIRECTIVE_TEST\n" + Fresh, "")]
        [TestCase("#undef UNITY_EDITOR\n" + Fresh, "")]
        [TestCase("", "#if UNITY_EDITOR\n" + Fresh + "#endif\n")]
        [TestCase("", "#if !UNITY_EDITOR\npublic class Missing : Base\n{\n}\n#else\n" + Fresh + "#endif\n")]
        [TestCase("", "#if !UNITY_EDITOR\n#error Missing\n#elif UNITY_EDITOR\n" + Fresh + "#endif\n")]
        [TestCase("", "#region Fresh\n" + Fresh + "#endregion\n")]
        [TestCase("", "#if UNITY_EDITOR\nusing System;\n#endif\n" + Fresh)]
        [TestCase("", "#if UNITY_EDITOR\n[System.Diagnostics.DebuggerDisplay(\"Fresh\")]\n#endif\n" + Fresh)]
        public async Task Run_AddedClassAmongDirectives_IsApplied(string head, string added)
        {
            await AssertRunsAsync(
                head,
                added,
                "public int Run()\n        {\n            return HotReloadDirectiveFresh.Value();\n        }");
        }

        /// <summary>
        /// What: an edited method and a method that the edit adds are applied with any directives around
        /// them.
        /// </summary>
        [TestCase("#if UNITY_EDITOR\n{0}\n#endif\n")]
        [TestCase("#if !UNITY_EDITOR\n        public int Run() {{ return Missing; }}\n#else\n{0}\n#endif\n")]
        [TestCase("#region Run\n{0}\n#endregion\n")]
        public async Task Run_MethodAmongDirectives_IsApplied(string around)
        {
            string run = string.Format(around, "public int Run()\n        {\n            return Added();\n        }");
            string added = string.Format(around, "private int Added()\n        {\n            return 5;\n        }").Replace("int Run()", "int Added()");

            await AssertRunsAsync(string.Empty, string.Empty, run + added);
        }

        /// <summary>
        /// What: a body with directives of its own runs the part that the symbols of the file choose.
        /// </summary>
        [TestCase("public int Run()\n        {\n#if UNITY_EDITOR\n            return 5;\n#else\n            return Missing;\n#endif\n        }")]
        [TestCase("public int Run()\n#if UNITY_EDITOR\n        {\n            return 5;\n        }\n#else\n        {\n            return Missing;\n        }\n#endif")]
        [TestCase("public int Run()\n        {\n            return\n#if UNITY_EDITOR\n                5;\n#else\n                6;\n#endif\n        }")]
        public async Task Run_DirectivesInsideTheMethod_ChooseThePart(string run)
        {
            await AssertRunsAsync(string.Empty, string.Empty, run);
        }

        /// <summary>
        /// What: the value that an added member starts with is the one that the symbols of the file choose.
        /// </summary>
        [TestCase("private int _added = (\n#if UNITY_EDITOR\n5\n#else\n6\n#endif\n);", "_added")]
        [TestCase("private int Added { get; } = (\n#if UNITY_EDITOR\n5\n#else\n6\n#endif\n);", "Added")]
        [TestCase("private int[] _added = {\n#if UNITY_EDITOR\n5,\n#endif\n6 };", "_added[0]")]
        [TestCase("private int _added =\n#if UNITY_EDITOR\n5;\n#else\n6;\n#endif\n", "_added")]
        [TestCase("private System.Func<int> _added = () =>\n{\n#region Five\n#if UNITY_EDITOR\nreturn 5;\n#else\nreturn 6;\n#endif\n#endregion\n};", "_added()")]
        public async Task Run_DirectivesInsideTheValueOfAnAddedMember_ChooseThePart(string added, string read)
        {
            await AssertRunsAsync(
                string.Empty,
                string.Empty,
                added + "\n        public int Run()\n        {\n            return " + read + ";\n        }");
        }

        // Applies the host's file with these parts, and expects its method to return 5.
        private static async Task AssertRunsAsync(string head, string addedClass, string run)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", "HotReloadDirectiveHost.cs"));
            string compiled = File.ReadAllText(path);
            Assert.That(compiled, Does.Contain(CompiledRun), "Precondition: the host holds the method that the edit replaces.");
            string edited = head + compiled.Replace(CompiledRun, run);
            int start = edited.IndexOf("    /// <summary>", System.StringComparison.Ordinal);
            edited = edited.Substring(0, start) + addedClass + edited.Substring(start);

            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { path },
                HotReloadTestSourceWriter.WriteEditedSource("HotReloadDirectiveHost.cs", edited),
                CancellationToken.None);

            Assert.That(
                result.Methods.Where(row => row.Method.Contains(".Run(")).Select(row => row.Kind + row.Reason),
                Is.EqualTo(new[] { HotReloadMethodOutcomeKind.Patched.ToString() }),
                Newtonsoft.Json.JsonConvert.SerializeObject(new { result.Methods, result.Warnings, result.IntroducedTypes }));
            Assert.That(new HotReloadDirectiveHost().Run(), Is.EqualTo(5));
        }
    }
}
