using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.Presentation;
using io.github.hatayama.UnityCliLoop.Runtime;
using io.github.hatayama.UnityCliLoop.Tests.PausePointToolsFixtures;
using io.github.hatayama.UnityCliLoop.Tests.SerializedFieldFixtures;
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
        /// Verifies a component that a prefab can hold is named.
        /// </summary>
        [Test]
        public void Execute_NamesAComponentWithAScriptOfItsOwn()
        {
            Type component = typeof(InputVisualizationCanvas);

            string[] assetTypes = FindAssembly(component.Assembly.GetName().Name).AssetTypes;

            Assert.That(assetTypes, Does.Contain(component.FullName));
        }

        /// <summary>
        /// Verifies a component is named once, although the classes inside it that Unity stores by reference count for
        /// it as well.
        /// </summary>
        [Test]
        public void Execute_NamesATypeForEverythingInsideItOnce()
        {
            string[] assetTypes = FindAssembly("UnityCLILoop.Tests.SerializedFieldFixtures").AssetTypes;

            Assert.That(assetTypes, Is.EqualTo(new[] { typeof(ManagedReferenceFixture).FullName }));
        }

        /// <summary>
        /// Verifies a ScriptableObject that an asset can hold is named, also when only the Editor compiles it.
        /// </summary>
        [Test]
        public void Execute_NamesAScriptableObjectWithAScriptOfItsOwn()
        {
            string[] assetTypes = FindAssembly(ThisAssembly).AssetTypes;

            Assert.That(assetTypes, Does.Contain(typeof(ScriptAssembliesAssetFixture).FullName));
        }

        /// <summary>
        /// Verifies a UI element, which a UXML file names by its class, needs no script of its own to be named.
        /// </summary>
        [Test]
        public void Execute_NamesAUIElement()
        {
            string[] assetTypes = FindAssembly(ThisAssembly).AssetTypes;

            Assert.That(assetTypes, Does.Contain(typeof(ScriptAssembliesElement).FullName));
        }

        /// <summary>
        /// Verifies a class whose objects Unity stores inside those of another one is named, although only the type of
        /// the field tells, be it alone, in a list, or in an array.
        /// </summary>
        [TestCase(typeof(ScriptAssembliesStoredPart))]
        [TestCase(typeof(ScriptAssembliesListedPart))]
        [TestCase(typeof(ScriptAssembliesArrayedPart))]
        public void Execute_NamesAClassStoredByReference(Type part)
        {
            string[] assetTypes = FindAssembly(ThisAssembly).AssetTypes;

            Assert.That(assetTypes, Does.Contain(part.FullName));
        }

        /// <summary>
        /// Verifies a test class is not named for the asset types declared inside it, which Unity cannot store.
        /// </summary>
        [Test]
        public void Execute_LeavesOutTheHelpersInsideAFixture()
        {
            string[] assetTypes = FindAssembly(ThisAssembly).AssetTypes;

            Assert.That(assetTypes, Does.Not.Contain(typeof(GetScriptAssembliesBridgeCommandTests).FullName));
        }

        /// <summary>
        /// Verifies what no scene and no asset holds is not named, although it has a script and derives from a class
        /// whose objects they can hold: a window, an inspector, a singleton of the Editor, and a component that only
        /// the Editor compiles, which Unity attaches to no object.
        /// </summary>
        [TestCase(typeof(UnityCliLoopSettingsWindow))]
        [TestCase(typeof(ScriptAssembliesInspectorFixture))]
        [TestCase(typeof(TestSessionManager))]
        [TestCase(typeof(EnableBySourceLocationPhysicsFixture))]
        public void Execute_LeavesOutWhatNoAssetHolds(Type type)
        {
            string[] assetTypes = FindAssembly(type.Assembly.GetName().Name).AssetTypes;

            Assert.That(assetTypes, Does.Not.Contain(type.FullName));
        }

        /// <summary>
        /// Verifies the assembly of a script that is gone is told from its path: by the assembly definition around it,
        /// by the folder names that count where there is none, and in a package by its folder.
        /// </summary>
        [TestCase("Assets/Tests/Editor/NoSuchFolder/Removed.cs", ThisAssembly)]
        [TestCase("Assets/NoSuchFolder/Removed.cs", "Assembly-CSharp")]
        [TestCase("Assets/NoSuchFolder/Editor/Removed.cs", "Assembly-CSharp-Editor")]
        [TestCase("Packages/src/Editor/Domain/NoSuchFolder/Removed.cs", "UnityCLILoop.Domain")]
        [TestCase("Packages/src/Removed.cs", "")]
        [TestCase("Packages/no-such-package/Editor/Removed.cs", "")]
        public void Execute_NamesTheAssemblyOfARemovedScript(string path, string expected)
        {
            Assert.That(ExecuteForRemovedScripts(path), Is.EqualTo(new[] { expected }));
        }

        /// <summary>
        /// Verifies removed scripts are answered in the order of the request, and those outside the project by their
        /// absolute path, which names an assembly only inside a package.
        /// </summary>
        [Test]
        public void Execute_AnswersAbsolutePathsInOrder()
        {
            string inPackage = Path.GetFullPath("Packages/src/Editor/Domain/Removed.cs").Replace('\\', '/');
            string elsewhere = Path.GetFullPath("../Editor/Removed.cs").Replace('\\', '/');

            string[] assemblies = ExecuteForRemovedScripts(elsewhere, inPackage, "Assets/Tests/Editor/Removed.cs");

            Assert.That(assemblies, Is.EqualTo(new[] { "", "UnityCLILoop.Domain", ThisAssembly }));
        }

        /// <summary>
        /// Verifies a package that can be edited is listed by its name and the folder it is in, and one in Unity's
        /// package cache is not listed.
        /// </summary>
        [Test]
        public void Execute_ListsThePackagesThatCanBeEdited()
        {
            ScriptPackageInfo[] packages = GetScriptAssembliesBridgeCommand.Execute(null).Packages;

            ScriptPackageInfo own = packages.Single(package => package.Name == UnityCliLoopConstants.PACKAGE_NAME);
            Assert.That(own.Folder, Is.EqualTo(Path.GetFullPath("Packages/src").Replace('\\', '/')));
            Assert.That(
                packages.Select(package => package.Name),
                Does.Not.Contain(UnityCliLoopConstants.PACKAGE_NAME_TEST_FRAMEWORK));
        }

        private static ScriptAssemblyInfo FindAssembly(string name)
        {
            return Execute().Single(assembly => assembly.Name == name);
        }

        private static ScriptAssemblyInfo[] Execute()
        {
            return GetScriptAssembliesBridgeCommand.Execute(null).Assemblies;
        }

        private static string[] ExecuteForRemovedScripts(params string[] paths)
        {
            JObject parameters = new JObject { ["RemovedScripts"] = new JArray(paths) };
            return GetScriptAssembliesBridgeCommand.Execute(parameters).RemovedScriptAssemblies;
        }

        /// <summary>
        /// A component without a script of its own.
        /// </summary>
        private sealed class NestedComponent : MonoBehaviour
        {
        }

        /// <summary>
        /// An asset type without a script of its own, with fields that keep the class of what they hold.
        /// </summary>
        private sealed class NestedAsset : ScriptableObject
        {
            [SerializeReference] public IScriptAssembliesStoredPart part;
            [SerializeReference] public List<IScriptAssembliesListedPart> list = new List<IScriptAssembliesListedPart>();
            [SerializeReference] public IScriptAssembliesArrayedPart[] array = Array.Empty<IScriptAssembliesArrayedPart>();
        }
    }

    /// <summary>
    /// A UI element that a UXML file could name.
    /// </summary>
    internal sealed class ScriptAssembliesElement : VisualElement
    {
    }

    /// <summary>
    /// The type of a field by reference in the tests. The other two are those of a list and an array.
    /// </summary>
    internal interface IScriptAssembliesStoredPart
    {
    }

    internal interface IScriptAssembliesListedPart
    {
    }

    internal interface IScriptAssembliesArrayedPart
    {
    }

    /// <summary>
    /// A plain class that only the field of the asset in the tests makes one that Unity stores.
    /// </summary>
    [Serializable]
    internal sealed class ScriptAssembliesStoredPart : IScriptAssembliesStoredPart
    {
    }

    [Serializable]
    internal sealed class ScriptAssembliesListedPart : IScriptAssembliesListedPart
    {
    }

    [Serializable]
    internal sealed class ScriptAssembliesArrayedPart : IScriptAssembliesArrayedPart
    {
    }
}
