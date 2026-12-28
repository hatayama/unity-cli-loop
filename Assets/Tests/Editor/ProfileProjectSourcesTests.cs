using System.IO;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which source files count as code of the project, and under which path they are shown.
    /// </summary>
    public class ProfileProjectSourcesTests
    {
        private static readonly string Work = Path.GetFullPath(Path.GetTempPath()).Replace('\\', '/').TrimEnd('/');
        private static readonly string ProjectRoot = Work + "/Game";

        /// <summary>
        /// Verifies files in Assets and in packages developed with the project are found under any name the compiler or
        /// Unity gives them, and that code from a registry and generated code are not.
        /// </summary>
        [TestCase("Assets/Spiker.cs", "Assets/Spiker.cs")]
        [TestCase("{project}/Assets/Spiker.cs", "Assets/Spiker.cs")]
        [TestCase("./Packages/tools/Editor/Tool.cs", "Packages/tools/Editor/Tool.cs")]
        [TestCase("Packages/com.example.tools/Editor/Tool.cs", "Packages/tools/Editor/Tool.cs")]
        [TestCase("{work}/shared/Runtime/Shared.cs", "{work}/shared/Runtime/Shared.cs")]
        [TestCase("../shared/Runtime/Shared.cs", "{work}/shared/Runtime/Shared.cs")]
        [TestCase("Packages/com.example.shared/Runtime/Shared.cs", "{work}/shared/Runtime/Shared.cs")]
        [TestCase("Library/PackageCache/com.example.bought@1.0.0/Bought.cs", null)]
        [TestCase("Packages/com.example.bought/Bought.cs", null)]
        [TestCase("Temp/Snippet.cs", null)]
        [TestCase("{work}/other/Assets/Spiker.cs", null)]
        [TestCase("", null)]
        [TestCase(null, null)]
        public void FindPath_KnowsTheCodeOfTheProject(string compiledPath, string expected)
        {
            ProjectSources sources = new ProjectSources(ProjectRoot, new[]
            {
                new ScriptPackageRoot(ProjectRoot + "/Packages/tools", "Packages/com.example.tools"),
                new ScriptPackageRoot(Work + "/shared", "Packages/com.example.shared")
            });

            Assert.That(sources.FindPath(Fill(compiledPath)), Is.EqualTo(Fill(expected)));
        }

        private static string Fill(string path)
        {
            return path?.Replace("{project}", ProjectRoot).Replace("{work}", Work);
        }
    }
}
