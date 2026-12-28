using System.Collections.Generic;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests when the packages of a manifest count as loaded.
    /// </summary>
    [TestFixture]
    public sealed class ManifestDependenciesTests
    {
        /// <summary>
        /// Verifies only a manifest whose packages are all loaded counts as loaded, and that one Unity cannot
        /// have read does not.
        /// </summary>
        [TestCase("{\"dependencies\":{\"com.example.loaded\":\"1.0.0\"}}", true)]
        [TestCase("{\"dependencies\":{\"com.example.loaded\":\"1.0.0\",\"com.example.nope\":\"1.0.0\"}}", false)]
        [TestCase("{\"scopedRegistries\":[]}", true)]
        [TestCase("{\"dependencies\":{", false)]
        public void AreAllLoaded_ComparesTheNamedPackagesWithTheLoadedOnes(string manifestJson, bool expected)
        {
            HashSet<string> loaded = new() { "com.example.loaded", "com.example.dependency" };

            Assert.That(ManifestDependencies.AreAllLoaded(manifestJson, loaded), Is.EqualTo(expected));
        }
    }
}
