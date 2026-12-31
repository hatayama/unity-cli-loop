using System.IO;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// EditMode coverage for transform-worker source enumeration, response-file membership,
    /// and cache-key sensitivity. These cases cannot be covered by the live TransformWorker~
    /// folder while it still contains a single .cs file.
    /// </summary>
    public class TransformWorkerBootstrapSourceEnumerationTests
    {
        /// <summary>
        /// What: EnumerateWorkerSourceFiles sorts by file name with StringComparer.Ordinal.
        /// Mixed-case names (Beta.cs before alpha.cs) discriminate culture-sensitive and
        /// case-insensitive sorts. GetFiles order cannot be forced from a test, so this does
        /// not by itself prove a no-sort implementation fails on every filesystem.
        /// </summary>
        [Test]
        public void EnumerateWorkerSourceFiles_SortsByFileNameOrdinal()
        {
            string directoryPath = CreateWorkDirectory();
            WriteSource(directoryPath, "zeta.cs", "class Zeta {}");
            WriteSource(directoryPath, "alpha.cs", "class Alpha {}");
            WriteSource(directoryPath, "mu.cs", "class Mu {}");
            WriteSource(directoryPath, "Beta.cs", "class Beta {}");

            string[] sourcePaths = TransformWorkerBootstrap.EnumerateWorkerSourceFiles(directoryPath);

            Assert.That(sourcePaths.Length, Is.EqualTo(4));
            Assert.That(Path.GetFileName(sourcePaths[0]), Is.EqualTo("Beta.cs"));
            Assert.That(Path.GetFileName(sourcePaths[1]), Is.EqualTo("alpha.cs"));
            Assert.That(Path.GetFileName(sourcePaths[2]), Is.EqualTo("mu.cs"));
            Assert.That(Path.GetFileName(sourcePaths[3]), Is.EqualTo("zeta.cs"));
        }

        /// <summary>
        /// What: the csc response file lists every enumerated source path, in ordinal file-name
        /// order, so a second .cs file cannot be silently dropped.
        /// </summary>
        [Test]
        public void WriteWorkerResponseFile_AppendsEverySourceInOrdinalOrder()
        {
            string directoryPath = CreateWorkDirectory();
            WriteSource(directoryPath, "zeta.cs", "class Zeta {}");
            WriteSource(directoryPath, "alpha.cs", "class Alpha {}");
            string[] sourcePaths = TransformWorkerBootstrap.EnumerateWorkerSourceFiles(directoryPath);

            string sharedDirectoryPath = Path.Combine(directoryPath, "shared");
            Directory.CreateDirectory(sharedDirectoryPath);
            string responseFilePath = Path.Combine(directoryPath, "worker.rsp");
            TransformWorkerBootstrap.WriteWorkerResponseFile(
                responseFilePath,
                sourcePaths,
                Path.Combine(directoryPath, "worker.dll"),
                CreateDummyCompilerPaths(sharedDirectoryPath, "csc.dll"));

            string[] lines = File.ReadAllLines(responseFilePath);
            int firstSourceIndex = lines.Length - sourcePaths.Length;
            Assert.That(firstSourceIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(lines[firstSourceIndex], Is.EqualTo("\"" + sourcePaths[0] + "\""));
            Assert.That(lines[firstSourceIndex + 1], Is.EqualTo("\"" + sourcePaths[1] + "\""));
            Assert.That(Path.GetFileName(sourcePaths[0]), Is.EqualTo("alpha.cs"));
            Assert.That(Path.GetFileName(sourcePaths[1]), Is.EqualTo("zeta.cs"));
        }

        /// <summary>
        /// What: ComputeCacheKey changes when any source file is renamed or when any source
        /// file's bytes change, including a file that is not first in ordinal order, so hashing
        /// only the first file's content cannot pass.
        /// </summary>
        [Test]
        public void ComputeCacheKey_ChangesWhenAnySourceNameOrContentChanges()
        {
            string directoryPath = CreateWorkDirectory();
            WriteSource(directoryPath, "alpha.cs", "class Alpha {}");
            WriteSource(directoryPath, "zeta.cs", "class Zeta {}");
            ExternalCompilerPaths paths = CreateDummyCompilerPaths(directoryPath, "csc.dll");

            string originalKey = TransformWorkerBootstrap.ComputeCacheKey(
                TransformWorkerBootstrap.HashWorkerSourceFiles(
                    TransformWorkerBootstrap.EnumerateWorkerSourceFiles(directoryPath)),
                paths);

            File.Move(
                Path.Combine(directoryPath, "zeta.cs"),
                Path.Combine(directoryPath, "mu.cs"));
            string renamedKey = TransformWorkerBootstrap.ComputeCacheKey(
                TransformWorkerBootstrap.HashWorkerSourceFiles(
                    TransformWorkerBootstrap.EnumerateWorkerSourceFiles(directoryPath)),
                paths);
            Assert.That(renamedKey, Is.Not.EqualTo(originalKey));

            File.WriteAllText(Path.Combine(directoryPath, "alpha.cs"), "class AlphaChanged {}");
            string firstContentChangedKey = TransformWorkerBootstrap.ComputeCacheKey(
                TransformWorkerBootstrap.HashWorkerSourceFiles(
                    TransformWorkerBootstrap.EnumerateWorkerSourceFiles(directoryPath)),
                paths);
            Assert.That(firstContentChangedKey, Is.Not.EqualTo(renamedKey));
            Assert.That(firstContentChangedKey, Is.Not.EqualTo(originalKey));

            File.WriteAllText(Path.Combine(directoryPath, "mu.cs"), "class MuChanged {}");
            string secondContentChangedKey = TransformWorkerBootstrap.ComputeCacheKey(
                TransformWorkerBootstrap.HashWorkerSourceFiles(
                    TransformWorkerBootstrap.EnumerateWorkerSourceFiles(directoryPath)),
                paths);
            Assert.That(secondContentChangedKey, Is.Not.EqualTo(firstContentChangedKey));
            Assert.That(secondContentChangedKey, Is.Not.EqualTo(renamedKey));
            Assert.That(secondContentChangedKey, Is.Not.EqualTo(originalKey));
        }

        /// <summary>
        /// What: the same sources get another key when the compiler lies elsewhere, so a worker built
        /// by one Editor is not reused by another one, and a key is short enough to name a directory
        /// below a long project path on Windows.
        /// </summary>
        [Test]
        public void ComputeCacheKey_ChangesWhenTheCompilerPathsChange()
        {
            string directoryPath = CreateWorkDirectory();
            WriteSource(directoryPath, "alpha.cs", "class Alpha {}");
            byte[] sourceHash = TransformWorkerBootstrap.HashWorkerSourceFiles(
                TransformWorkerBootstrap.EnumerateWorkerSourceFiles(directoryPath));

            string key = TransformWorkerBootstrap.ComputeCacheKey(
                sourceHash,
                CreateDummyCompilerPaths(directoryPath, "first/csc.dll"));
            string otherCompilerKey = TransformWorkerBootstrap.ComputeCacheKey(
                sourceHash,
                CreateDummyCompilerPaths(directoryPath, "second/csc.dll"));

            Assert.That(otherCompilerKey, Is.Not.EqualTo(key));
            Assert.That(key, Does.Match("^[0-9a-f]{32}$"));
        }

        /// <summary>
        /// What: every source the worker compiles resolves to a file that exists in the package,
        /// so moving a shared source (for example into another assembly folder) without updating
        /// the package-relative path constant fails here instead of at worker bootstrap time.
        /// </summary>
        [Test]
        public void CollectWorkerSourcePaths_ResolvesEverySourceToAnExistingFile()
        {
            string workerSourceDirectory = TransformWorkerBootstrap.ResolveWorkerSourceDirectory();

            string[] sourcePaths = TransformWorkerBootstrap.CollectWorkerSourcePaths(workerSourceDirectory);

            Assert.That(sourcePaths.Length, Is.GreaterThan(0));
            foreach (string sourcePath in sourcePaths)
            {
                Assert.That(
                    File.Exists(EditorFileSystemPath.GetFileSystemPath(sourcePath)),
                    Is.True,
                    "Worker source missing: " + sourcePath);
            }
        }

        private static string CreateWorkDirectory()
        {
            string projectRootPath = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string workRootPath = Path.Combine(
                projectRootPath,
                "Library",
                "UloopHotReloadTests",
                "TransformWorkerBootstrap",
                Path.GetRandomFileName());
            Directory.CreateDirectory(workRootPath);
            return workRootPath;
        }

        private static void WriteSource(string directoryPath, string fileName, string contents)
        {
            File.WriteAllText(Path.Combine(directoryPath, fileName), contents);
        }

        private static ExternalCompilerPaths CreateDummyCompilerPaths(
            string sharedDirectoryPath,
            string compilerDllPath)
        {
            return new ExternalCompilerPaths(
                "editor-contents",
                "scripting-root",
                "dotnet",
                compilerDllPath,
                "csc.runtimeconfig.json",
                "csc.deps.json",
                "Microsoft.CodeAnalysis.dll",
                "Microsoft.CodeAnalysis.CSharp.dll",
                sharedDirectoryPath,
                ExternalCompilerLayoutKind.Unknown);
        }
    }
}
