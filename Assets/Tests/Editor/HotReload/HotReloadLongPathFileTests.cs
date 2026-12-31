using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Files that hot reload reads or writes at paths of 260 characters and more, which the Editor on
    /// Windows only reaches with a prefix. Elsewhere these tests only show that such a path changes
    /// nothing.
    /// </summary>
    public sealed class HotReloadLongPathFileTests
    {
        private const int WindowsLegacyMaxPathLength = 260;

        // Short enough to be created as it is; a file name of 20 characters or more makes the path long.
        private const int DirectoryLength = 240;

        private const string TestAssemblyName = "UnityCLILoop.Tests.Editor.HotReload";

        private string _temporaryRoot;
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _temporaryRoot = Path.GetFullPath(
                Path.Combine(Path.GetTempPath(), "uloop-test-" + HotReloadShortGuid.Shorten(Guid.NewGuid(), 8)));
            _directory = _temporaryRoot;
            while (_directory.Length < DirectoryLength - 1)
            {
                // Why in steps: a file system takes at most 255 characters for one name.
                int nameLength = Math.Min(100, DirectoryLength - _directory.Length - 1);
                _directory = Path.Combine(_directory, new string('d', nameLength));
            }

            Directory.CreateDirectory(_directory);
        }

        [TearDown]
        public void TearDown()
        {
            HotReloadLongPathDirectory.DeleteIfExists(_temporaryRoot);
        }

        /// <summary>
        /// What: the worker sources of a package below a long path are listed with the paths the compiler
        /// takes, and their hash is the one the same sources have below a short path.
        /// </summary>
        [Test]
        public void WorkerSources_LongPath_AreListedAndHashedLikeBelowAShortPath()
        {
            string[] fileNames = { "TransformWorkerFirstSource.cs", "TransformWorkerSecondSource.cs" };
            string shortDirectory = Path.Combine(_temporaryRoot, "short");
            Directory.CreateDirectory(shortDirectory);
            foreach (string fileName in fileNames)
            {
                File.WriteAllText(Path.Combine(shortDirectory, fileName), "class " + fileName.Length + " {}");
                File.WriteAllText(
                    EditorFileSystemPath.GetFileSystemPath(LongPath(fileName)),
                    "class " + fileName.Length + " {}");
            }

            string[] sourcePaths = TransformWorkerBootstrap.EnumerateWorkerSourceFiles(_directory);

            Assert.That(sourcePaths, Is.EqualTo(Array.ConvertAll(fileNames, LongPath)));
            Assert.That(
                new TransformWorkerSourceHashCache().GetHash(sourcePaths),
                Is.EqualTo(TransformWorkerBootstrap.HashWorkerSourceFiles(
                    TransformWorkerBootstrap.EnumerateWorkerSourceFiles(shortDirectory))));
        }

        /// <summary>
        /// What: two sources at long paths are compiled to an assembly at a long path, which can then be
        /// found and read, and the compiler's request file is gone afterwards.
        /// </summary>
        [Test]
        public async Task Compile_LongPaths_GivesAnAssemblyThatCanBeRead()
        {
            const string assemblyName = "UloopLongPathCompileFixture";
            string dllPath = LongPath(assemblyName + ".dll");
            HotReloadRoslynCompileRequest request = new HotReloadRoslynCompileRequest(
                new[]
                {
                    new HotReloadRoslynCompileSource(LongPath("LongPathCompileFixture_0.cs"), "public class First { }"),
                    new HotReloadRoslynCompileSource(LongPath("LongPathCompileFixture_1.cs"), "public class Second : First { }")
                },
                dllPath,
                CoreReferencePaths(),
                Array.Empty<string>(),
                allowAssemblyBuilderFallback: false);
            HotReloadRoslynCompilerEnvironment environment = new HotReloadRoslynCompilerEnvironment();

            HotReloadRoslynCompileOutcome outcome =
                await new HotReloadRoslynCompiler(environment).CompileAsync(request, CancellationToken.None);

            Assert.That(outcome.PathsResolved, Is.True);
            Assert.That(outcome.BackendResult.CompilerMessages, Is.Empty);
            Assert.That(environment.FileExists(dllPath), Is.True);
            Assert.That(
                environment.ReadAssemblyName(dllPath).FullName,
                Is.EqualTo(new AssemblyName(assemblyName + ", Version=0.0.0.0, Culture=neutral, PublicKeyToken=null").FullName));
            Assert.That(environment.ReadDefinedTypeNames(dllPath), Is.EquivalentTo(new[] { "First", "Second" }));
            Assert.That(environment.ReadAllBytes(dllPath), Is.Not.Empty);
            Assert.That(
                Array.ConvertAll(ListFileNames(), Path.GetExtension),
                Has.None.EqualTo(".worker").And.None.EqualTo(".rsp"));
        }

        /// <summary>
        /// What: the persisted lists of a compiled assembly are written to long paths and read back by
        /// the next index instead of being built again.
        /// </summary>
        [Test]
        public void PersistedIndexes_LongPath_AreReadBackByTheNextIndex()
        {
            string dllPath = Path.GetFullPath(Path.Combine(
                HotReloadConstants.ScriptAssembliesRelativeDirectory,
                TestAssemblyName + HotReloadConstants.CompiledAssemblyExtension));
            string pdbPath = Path.ChangeExtension(dllPath, ".pdb");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            HotReloadReferencedMethodIndex referencedMethods = new HotReloadReferencedMethodIndex(_directory);
            string documentsDirectory = _directory + "D";
            HotReloadPdbDocumentIndex documents = new HotReloadPdbDocumentIndex(documentsDirectory);

            new HotReloadReferencedMethodIndex(_directory).Preload(dllPath);
            referencedMethods.Preload(dllPath);
            new HotReloadPdbDocumentIndex(documentsDirectory).Preload(dllPath, pdbPath, mvid);
            documents.Preload(dllPath, pdbPath, mvid);

            Assert.That(LongPath(TestAssemblyName + ".txt").Length, Is.GreaterThanOrEqualTo(WindowsLegacyMaxPathLength));
            Assert.That(referencedMethods.PersistedLoadCount, Is.EqualTo(1));
            Assert.That(documents.PersistedLoadCount, Is.EqualTo(1));
        }

        /// <summary>
        /// What: the directory of a referenced dll at a long path counts as a place to look for
        /// references.
        /// </summary>
        [Test]
        public void CollectResolverSearchDirectories_LongReferencePath_GivesItsDirectory()
        {
            string reference = LongPath("ReferencedLibraryOfAPackage.dll");
            File.WriteAllText(EditorFileSystemPath.GetFileSystemPath(reference), "dll");

            IReadOnlyCollection<string> directories =
                ReferencePublicizer.CollectResolverSearchDirectories(new[] { reference });

            Assert.That(directories, Is.EqualTo(new[] { _directory }));
        }

        private string LongPath(string fileName)
        {
            string path = Path.Combine(_directory, fileName);
            Assert.That(path.Length, Is.GreaterThanOrEqualTo(WindowsLegacyMaxPathLength), "Precondition: a long path.");
            return path;
        }

        private string[] ListFileNames()
        {
            return Array.ConvertAll(
                Directory.GetFiles(EditorFileSystemPath.GetFileSystemPathWithRoom(_directory, WindowsLegacyMaxPathLength)),
                Path.GetFileName);
        }

        private static string[] CoreReferencePaths()
        {
            return new[] { typeof(object).Assembly.Location };
        }
    }
}
