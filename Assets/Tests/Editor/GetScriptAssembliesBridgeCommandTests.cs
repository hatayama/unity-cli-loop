using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies what the CLI learns about the script assemblies, by the example of this project's own.
    /// </summary>
    public sealed class GetScriptAssembliesBridgeCommandTests
    {
        private const string ThisAssembly = "UnityCLILoop.Tests.Editor";

        /// <summary>
        /// Verifies the request is answered as an internal command under the name the CLI sends.
        /// </summary>
        [Test]
        public void GetScriptAssemblies_IsAnInternalCommand()
        {
            Assert.That(InternalBridgeCommandRouter.IsInternalCommand("get-script-assemblies"), Is.True);
            Assert.That(UnityCliLoopConstants.COMMAND_NAME_GET_SCRIPT_ASSEMBLIES, Is.EqualTo("get-script-assemblies"));
        }

        /// <summary>
        /// Verifies a test assembly is listed with its scripts, its references, and that it has tests.
        /// </summary>
        [Test]
        public void Execute_ListsATestAssembly()
        {
            ScriptAssemblyInfo assembly = FindAssembly(ThisAssembly);

            Assert.That(assembly.Sources, Does.Contain("Assets/Tests/Editor/GetScriptAssembliesBridgeCommandTests.cs"));
            Assert.That(assembly.References, Does.Contain("UnityCLILoop.Infrastructure"));
            Assert.That(assembly.HasTests, Is.True);
        }

        /// <summary>
        /// Verifies the scripts of a package are listed by the path they have on disk, and that an assembly that
        /// does not use the test framework is told apart.
        /// </summary>
        [Test]
        public void Execute_ListsAPackageAssemblyByPathsOnDisk()
        {
            ScriptAssemblyInfo assembly = FindAssembly("UnityCLILoop.Infrastructure");

            Assert.That(assembly.Sources.Where(source => !File.Exists(source)), Is.Empty);
            Assert.That(assembly.HasTests, Is.False);
        }

        /// <summary>
        /// Verifies assemblies that no change of the project can touch are left out.
        /// </summary>
        [Test]
        public void Execute_LeavesOutThePackageCache()
        {
            string[] names = Execute().Select(assembly => assembly.Name).ToArray();

            Assert.That(names, Does.Not.Contain("UnityEditor.TestRunner"));
            Assert.That(names, Is.Unique);
        }

        /// <summary>
        /// Verifies types that scenes and assets can hold are named by the class they are written in, once, and
        /// that other types and Editor windows are not.
        /// </summary>
        [Test]
        public void Execute_NamesTheTypesOfAssets()
        {
            string[] assetTypes = FindAssembly(ThisAssembly).AssetTypes;

            Assert.That(assetTypes, Does.Contain(typeof(GetScriptAssembliesBridgeCommandTests).FullName));
            Assert.That(assetTypes, Does.Not.Contain(typeof(RunTestsAffectedSelectionTests).FullName));
            Assert.That(assetTypes, Is.Unique);
        }

        private static ScriptAssemblyInfo FindAssembly(string name)
        {
            return Execute().Single(assembly => assembly.Name == name);
        }

        private static ScriptAssemblyInfo[] Execute()
        {
            return GetScriptAssembliesBridgeCommand.Execute().Assemblies;
        }

        /// <summary>
        /// Makes this class one that assets can hold an object of.
        /// </summary>
        private sealed class NestedAsset : ScriptableObject
        {
        }
    }
}
