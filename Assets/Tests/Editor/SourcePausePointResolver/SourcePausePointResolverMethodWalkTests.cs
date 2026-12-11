using System.Collections.Generic;
using System.IO;
using System.Linq;

using Mono.Cecil;
using Mono.Cecil.Cil;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the resolver's walk over the methods compiled from one source file against the
    /// real resolver test assembly and its portable PDB.
    /// </summary>
    [TestFixture]
    public sealed class SourcePausePointResolverMethodWalkTests
    {
        private const string AssemblyRelativePath =
            "Library/ScriptAssemblies/UnityCLILoop.Tests.Editor.SourcePausePointResolver.dll";
        private const string FixturesDirectory = "Assets/Tests/Editor/SourcePausePointResolver/Fixtures/";

        /// <summary>
        /// What: the walk returns exactly the methods whose debug information has a sequence
        /// point in the file, in module order, including the compiler-generated state machines,
        /// iterators and local functions the file compiles to.
        /// </summary>
        [TestCase("AsyncMethodFixture.cs")]
        [TestCase("CoroutineMethodFixture.cs")]
        [TestCase("LocalFunctionMethodFixture.cs")]
        [TestCase("NearbyContainingMethodsFixture.cs")]
        public void EnumerateMethodsWithSequencePointsInFile_ReturnsTheMethodsWhoseDebugInformationIsInTheFile(
            string fixtureFileName)
        {
            string file = FixturesDirectory + fixtureFileName;

            using AssemblyDefinition walkedAssembly = ReadResolverTestAssembly();
            List<string> walked = SourcePausePointResolver
                .EnumerateMethodsWithSequencePointsInFile(walkedAssembly.MainModule, file)
                .Select(method => method.FullName)
                .ToList();

            // Why a second read: the walk must not depend on bodies an earlier pass already loaded.
            using AssemblyDefinition expectedAssembly = ReadResolverTestAssembly();
            List<string> expected = SourcePausePointResolver
                .EnumerateMethodsInModule(expectedAssembly.MainModule)
                .Where(method => method.HasBody && HasSequencePointInFile(method, file))
                .Select(method => method.FullName)
                .ToList();

            Assert.That(expected, Is.Not.Empty, "The fixture must compile to methods with sequence points.");
            Assert.That(walked, Is.EqualTo(expected));
        }

        private static bool HasSequencePointInFile(MethodDefinition method, string file)
        {
            MethodDebugInformation debugInformation = method.DebugInformation;
            if (debugInformation == null || !debugInformation.HasSequencePoints)
            {
                return false;
            }

            return debugInformation.SequencePoints.Any(
                point => SourcePausePointPathNormalizer.PathsReferToSameFile(point.Document.Url, file));
        }

        private static AssemblyDefinition ReadResolverTestAssembly()
        {
            // Unity's working directory is not guaranteed to be the project root, so anchor the
            // path on Assets instead of the process cwd.
            string projectRoot = Path.GetDirectoryName(UnityEngine.Application.dataPath);
            string assemblyPath = Path.Combine(projectRoot, AssemblyRelativePath);
            ReaderParameters readerParameters = new ReaderParameters
            {
                InMemory = true,
                ReadSymbols = true,
                SymbolReaderProvider = new PortablePdbReaderProvider()
            };

            return AssemblyDefinition.ReadAssembly(assemblyPath, readerParameters);
        }
    }
}
