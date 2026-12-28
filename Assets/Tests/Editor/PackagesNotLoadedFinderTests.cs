using System.Collections.Generic;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests what is reported when Unity did not load what the package files ask for.
    /// </summary>
    [TestFixture]
    public sealed class PackagesNotLoadedFinderTests
    {
        /// <summary>
        /// Verifies a missing package, one from another version or source, and one that is still loaded are each
        /// named, while a package that is loaded as asked is not.
        /// </summary>
        [Test]
        public void Find_WhenTheLoadedPackagesDiffer_NamesEachDifference()
        {
            Dictionary<string, LoadedPackage> wanted = new()
            {
                ["com.example.kept"] = FakePackageManager.Package("1.0.0"),
                ["com.example.missing"] = FakePackageManager.Package("2.0.0"),
                ["com.example.moved"] = new LoadedPackage { Version = "1.0.0", Source = "local" },
                ["com.example.upgraded"] = FakePackageManager.Package("1.1.0")
            };
            Dictionary<string, LoadedPackage> loaded = new()
            {
                ["com.example.kept"] = FakePackageManager.Package("1.0.0"),
                ["com.example.moved"] = FakePackageManager.Package("1.0.0"),
                ["com.example.removed"] = FakePackageManager.Package("3.0.0"),
                ["com.example.upgraded"] = FakePackageManager.Package("1.0.0")
            };

            string[] errors = PackagesNotLoadedFinder.Find(wanted, loaded);

            Assert.That(errors, Is.EqualTo(new[]
            {
                "com.example.missing: Unity found version 2.0.0 but did not load it",
                "com.example.moved: Unity found version 1.0.0 but did not load it",
                "com.example.removed: no longer needed, but Unity did not unload it",
                "com.example.upgraded: Unity found version 1.1.0 but did not load it"
            }));
        }
    }
}
