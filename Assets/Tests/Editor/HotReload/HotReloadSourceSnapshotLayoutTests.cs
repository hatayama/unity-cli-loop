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
    }
}
