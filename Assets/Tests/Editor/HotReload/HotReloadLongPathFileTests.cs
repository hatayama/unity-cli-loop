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
            string longDirectory = CreateLongDirectory();
            foreach (string fileName in fileNames)
            {
                File.WriteAllText(Path.Combine(shortDirectory, fileName), "class " + fileName.Length + " {}");
                File.WriteAllText(
                    EditorFileSystemPath.GetFileSystemPath(Path.Combine(longDirectory, fileName)),
                    "class " + fileName.Length + " {}");
            }

            string[] sourcePaths = TransformWorkerBootstrap.EnumerateWorkerSourceFiles(longDirectory);

            Assert.That(sourcePaths, Is.EqualTo(
                Array.ConvertAll(fileNames, fileName => Path.Combine(longDirectory, fileName))));
            Assert.That(
                new TransformWorkerSourceHashCache().GetHash(sourcePaths),
                Is.EqualTo(TransformWorkerBootstrap.HashWorkerSourceFiles(
                    TransformWorkerBootstrap.EnumerateWorkerSourceFiles(shortDirectory))));
        }

        /// <summary>
        /// What: two sources at long paths, in a directory that does not exist yet and is as long as Windows
        /// takes a file but not a directory, are compiled to an assembly at a long path, which can then be
        /// found and read, and the compiler's request file is gone afterwards.
        /// </summary>
        [Test]
        public async Task Compile_LongPaths_GivesAnAssemblyThatCanBeRead()
        {
            const string assemblyName = "UloopLongPathCompileFixture";
            string directory = Path.Combine(_directory, "artifacts");
            Assert.That(directory.Length, Is.InRange(248, WindowsLegacyMaxPathLength - 1), "Precondition");
            string dllPath = Path.Combine(directory, assemblyName + ".dll");
            HotReloadRoslynCompileRequest request = new HotReloadRoslynCompileRequest(
                new[]
                {
                    new HotReloadRoslynCompileSource(Path.Combine(directory, "LongPathCompileFixture_0.cs"), "public class First { }"),
                    new HotReloadRoslynCompileSource(Path.Combine(directory, "LongPathCompileFixture_1.cs"), "public class Second : First { }")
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
            // Why not the whole list: a newer compiler adds attribute types of its own to an assembly.
            Assert.That(environment.ReadDefinedTypeNames(dllPath), Is.SupersetOf(new[] { "First", "Second" }));
            Assert.That(environment.ReadAllBytes(dllPath), Is.Not.Empty);
            Assert.That(
                Array.ConvertAll(EditorFileSystemPath.ListFiles(directory, "*"), Path.GetExtension),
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
            string directory = CreateLongDirectory();
            string reference = Path.Combine(directory, "ReferencedLibraryOfAPackage.dll");
            File.WriteAllText(EditorFileSystemPath.GetFileSystemPath(reference), "dll");

            IReadOnlyCollection<string> directories =
                ReferencePublicizer.CollectResolverSearchDirectories(new[] { reference });

            Assert.That(directories, Is.EqualTo(new[] { directory }));
        }

        /// <summary>
        /// What: a referenced dll at a long path is recorded with its stamp and its MVID, by which a later
        /// domain finds out that it has not been rebuilt.
        /// </summary>
        [Test]
        public void SavedReference_LongPath_HasTheStampAndTheMvidOfTheDll()
        {
            string sourceDllPath = typeof(HotReloadLongPathFileTests).Assembly.Location;
            string reference = Path.Combine(CreateLongDirectory(), "ReferencedLibraryOfAPackage.dll");
            File.Copy(sourceDllPath, EditorFileSystemPath.GetFileSystemPath(reference));

            HotReloadSavedReference saved = HotReloadSavedReference.Read(reference, _temporaryRoot);

            Assert.That(saved.stamp, Is.Not.Null);
            Assert.That(saved.stamp.length, Is.EqualTo(new FileInfo(sourceDllPath).Length));
            Assert.That(saved.mvid, Is.EqualTo(HotReloadAssemblyMvid.Read(sourceDllPath)));
        }

        /// <summary>
        /// What: for a new source in a directory with a long path the assembly definition beside it is found:
        /// the refusal names it as not imported, and does not say that the directory is missing.
        /// </summary>
        [Test]
        public void MembershipBoundaries_LongSourceDirectory_FindTheAssemblyDefinitionThere()
        {
            string directory = CreateLongDirectory();
            string definition = Path.Combine(directory, "Feature.asmdef");
            File.WriteAllText(EditorFileSystemPath.GetFileSystemPath(definition), "{}");

            string failure = HotReloadNewSourceMembershipBoundaryCollector.TryCapture(
                _temporaryRoot,
                Path.GetRelativePath(_temporaryRoot, Path.Combine(directory, "NewSource.cs")),
                out HotReloadNewSourceMembershipBoundary[] boundaries);

            Assert.That(failure, Does.Contain("Feature.asmdef' changed on disk but is not imported"));
            Assert.That(boundaries, Is.Null);
        }

        /// <summary>
        /// What: the assembly of an introduced type at a long path gets its publicized copy, so a later
        /// edit that uses the type can be compiled against it.
        /// </summary>
        [Test]
        public void IntroducedTypeAssembly_LongPath_IsReferencedByItsPublicizedCopy()
        {
            using InternalsExposureTestImage image = new InternalsExposureTestImage();
            string assemblyName = image.Definition.Name.Name;
            string imageDirectory = Path.GetDirectoryName(image.DllPath);
            string directory = Path.Combine(imageDirectory, new string('d', 130), new string('e', 130));
            string dllPath = Path.Combine(directory, assemblyName + ".dll");
            List<string> references = new List<string>();
            try
            {
                Directory.CreateDirectory(EditorFileSystemPath.GetNewDirectoryPath(directory));
                File.Copy(image.DllPath, EditorFileSystemPath.GetFileSystemPath(dllPath));

                HotReloadShimReferenceBuilder.AppendPublicizedIntroducedTypeArtifactReferences(
                    references,
                    new[] { HotReloadTypeHome.ScriptAssemblies(assemblyName, dllPath) },
                    new[] { Path.GetDirectoryName(typeof(object).Assembly.Location) });

                Assert.That(references, Has.Count.EqualTo(1));
                Assert.That(Path.GetFileName(references[0]), Does.StartWith(assemblyName));
                Assert.That(File.Exists(EditorFileSystemPath.GetFileSystemPath(references[0])), Is.True);
            }
            finally
            {
                PublicizedCopyTestCache.DeleteCopiesOf(
                    assemblyName,
                    HotReloadConstants.PublicizedRefsRelativeDirectory);
                HotReloadLongPathDirectory.DeleteIfExists(imageDirectory);
            }
        }

        private string LongPath(string fileName)
        {
            string path = Path.Combine(_directory, fileName);
            Assert.That(path.Length, Is.GreaterThanOrEqualTo(WindowsLegacyMaxPathLength), "Precondition: a long path.");
            return path;
        }

        // A directory whose own path is long, so that every check, listing and file below it needs the prefix.
        private string CreateLongDirectory()
        {
            string directory = LongPath("LongDirectoryOfAPackage");
            Directory.CreateDirectory(EditorFileSystemPath.GetNewDirectoryPath(directory));
            return directory;
        }

        private static string[] CoreReferencePaths()
        {
            return new[] { typeof(object).Assembly.Location };
        }
    }
}
