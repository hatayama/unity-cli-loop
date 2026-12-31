using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Source snapshots of a project whose own path is short enough for Windows while the paths of the
    /// captured sources are not. Elsewhere the same paths need no special spelling, so there these tests
    /// only show that a long project path changes nothing.
    /// </summary>
    public sealed class HotReloadLongProjectPathTests
    {
        private const string AssemblyName = "Fixture";
        private const string EditedRelativePath = "Assets/Edited.cs";
        private const string SourceRelativePath = "Assets/Source.cs";
        private const int ProjectRootLength = 150;
        private const int WindowsLegacyMaxPathLength = 260;

        // Older than any compiled assembly, so the capture trusts the sources without reading a PDB.
        private static readonly DateTime BeforeTheCompileUtc = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private string _temporaryRoot;
        private string _projectRoot;

        [SetUp]
        public void SetUp()
        {
            _temporaryRoot = Path.GetFullPath(
                Path.Combine(Path.GetTempPath(), "uloop-test-" + Guid.NewGuid().ToString("N")));
            _projectRoot = Path.Combine(
                _temporaryRoot,
                new string('p', ProjectRootLength - _temporaryRoot.Length - 1));
            Directory.CreateDirectory(Path.Combine(_projectRoot, "Assets"));
            Directory.CreateDirectory(Path.Combine(_projectRoot, HotReloadConstants.ScriptAssembliesRelativeDirectory));
            WriteSource(EditedRelativePath, "class Edited {}\n");
            WriteSource(SourceRelativePath, "class Source {}\n");
        }

        [TearDown]
        public void TearDown()
        {
            HotReloadLongPathDirectory.DeleteIfExists(_temporaryRoot);
        }

        /// <summary>
        /// Verifies a first capture writes a copy of every source, and that comparing the sources with
        /// those copies names exactly the source edited afterwards.
        /// </summary>
        [Test]
        public void CaptureAssemblies_FirstBuild_LetsAnEditedSourceBeTold()
        {
            string directoryName = PlantCompiledAssembly(typeof(HotReloadLongProjectPathTests));

            Capture();
            WriteSource(EditedRelativePath, "class Edited { int added; }\n");

            Assert.That(CopyPath(directoryName, SourceRelativePath).Length, Is.GreaterThanOrEqualTo(WindowsLegacyMaxPathLength));
            Assert.That(File.ReadAllText(CopyPath(directoryName, SourceRelativePath)), Is.EqualTo("class Source {}\n"));
            Assert.That(ChangedSources(directoryName), Is.EqualTo(new[] { EditedRelativePath }));
            Assert.That(MatchesSnapshot(directoryName, SourceRelativePath), Is.True);
            Assert.That(MatchesSnapshot(directoryName, EditedRelativePath), Is.False);
        }

        /// <summary>
        /// Verifies the capture of the next build takes over the copy of an unchanged source, writes the
        /// changed one again, and leaves only the new build's directory behind.
        /// </summary>
        [Test]
        public void CaptureAssemblies_NextBuild_ReplacesTheEarlierSnapshot()
        {
            string firstDirectoryName = PlantCompiledAssembly(typeof(HotReloadLongProjectPathTests));
            Capture();
            WriteSource(EditedRelativePath, "class Edited { int added; }\n");
            string secondDirectoryName = PlantCompiledAssembly(typeof(HotReloadSourceBaseline));

            HotReloadSnapshotCaptureStats stats = Capture();

            Assert.That(secondDirectoryName, Is.Not.EqualTo(firstDirectoryName), "Precondition: another build.");
            Assert.That(stats.FilesReused, Is.EqualTo(1));
            Assert.That(ChangedSources(secondDirectoryName), Is.Empty);
            Assert.That(
                File.ReadAllText(CopyPath(secondDirectoryName, EditedRelativePath)),
                Is.EqualTo("class Edited { int added; }\n"));
            Assert.That(SnapshotDirectoryNames(), Is.EqualTo(new[] { secondDirectoryName }));
        }

        /// <summary>
        /// Verifies the directories an earlier build and an interrupted capture left are deleted with the
        /// copies in them, while the snapshot just captured stays.
        /// </summary>
        [Test]
        public void CaptureAssemblies_LeftoverDirectoriesWithCopies_DeletesThemAndKeepsTheNewSnapshot()
        {
            string directoryName = PlantCompiledAssembly(typeof(HotReloadLongProjectPathTests));
            string staleName = HotReloadSourceSnapshotLayout.AssemblyDirectoryName(AssemblyName, Guid.NewGuid().ToString("N"));
            string interruptedName = HotReloadSourceSnapshotLayout.AssemblyDirectoryName(AssemblyName, Guid.NewGuid().ToString("N"))
                + HotReloadSourceSnapshotLayout.IncompleteDirectorySuffix;
            PlantCopy(staleName);
            PlantCopy(interruptedName);

            Capture();

            Assert.That(SnapshotDirectoryNames(), Is.EqualTo(new[] { directoryName }));
            Assert.That(File.Exists(CopyPath(directoryName, SourceRelativePath)), Is.True);
        }

        private HotReloadSnapshotCaptureStats Capture()
        {
            HotReloadSnapshotCaptureInputs inputs = new HotReloadSnapshotCaptureInputs(
                _projectRoot,
                HotReloadCompileStart.Unknown,
                Array.Empty<HotReloadSnapshotPackageRoot>(),
                StringComparison.Ordinal);
            // Why the sources are named here: the planted PDB is another assembly's, and none of its
            // sources lies in the temporary project.
            return HotReloadSourceSnapshotter.CaptureAssemblies(
                inputs,
                new HotReloadPdbDocumentIndex(Path.Combine(_temporaryRoot, "PdbDocuments")),
                (candidate, _) => new HotReloadCaptureAssembly(
                    candidate.Name,
                    new[] { EditedRelativePath, SourceRelativePath },
                    false,
                    hasEverySource: true,
                    sourcesFromCompilerOutput: false),
                CancellationToken.None);
        }

        // Puts the dll and the PDB of the assembly that holds the type in place as this project's build
        // and returns the name of the directory its snapshot gets.
        private string PlantCompiledAssembly(Type typeOfTheBuild)
        {
            string sourceDllPath = typeOfTheBuild.Assembly.Location;
            string dllPath = Path.Combine(
                _projectRoot,
                HotReloadConstants.ScriptAssembliesRelativeDirectory,
                AssemblyName + HotReloadConstants.CompiledAssemblyExtension);
            File.Copy(sourceDllPath, dllPath, overwrite: true);
            File.Copy(Path.ChangeExtension(sourceDllPath, ".pdb"), Path.ChangeExtension(dllPath, ".pdb"), overwrite: true);
            return HotReloadSourceSnapshotLayout.AssemblyDirectoryName(AssemblyName, HotReloadAssemblyMvid.Read(dllPath));
        }

        private void PlantCopy(string directoryName)
        {
            Directory.CreateDirectory(HotReloadSourceSnapshotLayout.DirectoryNamed(_projectRoot, directoryName));
            File.WriteAllText(CopyPath(directoryName, SourceRelativePath), "class Source {}\n");
        }

        private List<string> ChangedSources(string directoryName)
        {
            return HotReloadChangedSiblingSourceDetector.DetectAllChangedFromSnapshotDirectory(
                _projectRoot,
                directoryName,
                new[] { EditedRelativePath, SourceRelativePath }).ChangedProjectRelativePaths;
        }

        private bool MatchesSnapshot(string directoryName, string projectRelativePath)
        {
            return HotReloadChangedSiblingSourceDetector.SourceMatchesSnapshotDirectory(
                _projectRoot,
                directoryName,
                projectRelativePath,
                Path.Combine(_projectRoot, projectRelativePath));
        }

        private string CopyPath(string directoryName, string projectRelativePath)
        {
            return HotReloadSourceSnapshotLayout.SourcePath(
                HotReloadSourceSnapshotLayout.DirectoryNamed(_projectRoot, directoryName),
                projectRelativePath);
        }

        private string[] SnapshotDirectoryNames()
        {
            return Array.ConvertAll(
                Directory.GetDirectories(HotReloadSourceSnapshotLayout.Root(_projectRoot)),
                Path.GetFileName);
        }

        private void WriteSource(string projectRelativePath, string text)
        {
            string path = Path.Combine(_projectRoot, projectRelativePath);
            File.WriteAllText(path, text);
            File.SetLastWriteTimeUtc(path, BeforeTheCompileUtc);
        }
    }
}
