using System;
using System.IO;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Pins the on-disk names of captured sources, which snapshots written by one version must keep
    /// for every reader.
    /// </summary>
    public class HotReloadSourceSnapshotLayoutTests
    {
        /// <summary>
        /// What: a captured source is named by the lowercase hex SHA-256 of its slash-separated
        /// project-relative path, plus ".cs". The path is lowercase so that Windows, which hashes the
        /// lowercased path, gives the same name.
        /// </summary>
        [Test]
        public void SourceFileName_IsTheLowercaseHexSha256OfThePath()
        {
            string fileName = HotReloadSourceSnapshotLayout.SourceFileName("assets/scripts/player.cs");

            Assert.That(
                fileName,
                Is.EqualTo("cf098f3f00c92a8e8802d07af9924c1fa17a5225d9bd838933b39416a6b60f82.cs"));
        }

        /// <summary>
        /// What: the length an assembly directory keeps free for what is appended to its path is the
        /// length of a captured source's path below the directory while it is still being written.
        /// </summary>
        [Test]
        public void LongestPathBelowAssemblyDirectory_CoversASourceInAnIncompleteDirectory()
        {
            string directory = HotReloadSourceSnapshotLayout.AssemblyDirectory(
                "/project",
                "Fixture",
                Guid.NewGuid().ToString("N"));

            string longestPath = HotReloadSourceSnapshotLayout.SourcePath(
                directory + HotReloadSourceSnapshotLayout.IncompleteDirectorySuffix,
                "Assets/Fixture.cs");

            Assert.That(
                longestPath.Length - directory.Length,
                Is.EqualTo(HotReloadSourceSnapshotLayout.LongestPathBelowAssemblyDirectory));
        }

        /// <summary>
        /// What: whatever the length of the project's path is, a source in a directory that is still being
        /// written has a path that Windows takes: a short one, or one with the extended-length prefix.
        /// </summary>
        [Test]
        public void AssemblyDirectory_AnyProjectPathLength_GivesSourcePathsWindowsTakes()
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Assert.Pass("Windows extended-length path handling applies only on Windows.");
                return;
            }

            for (int length = 1; length <= 200; length++)
            {
                string directory = HotReloadSourceSnapshotLayout.AssemblyDirectory(
                    @"C:\" + new string('p', length),
                    "Fixture",
                    Guid.NewGuid().ToString("N"));

                string longestPath = HotReloadSourceSnapshotLayout.SourcePath(
                    directory + HotReloadSourceSnapshotLayout.IncompleteDirectorySuffix,
                    "Assets/Fixture.cs");

                Assert.That(
                    longestPath.Length < 260 || longestPath.StartsWith(@"\\?\", StringComparison.Ordinal),
                    Is.True,
                    longestPath);
            }
        }
    }
}
