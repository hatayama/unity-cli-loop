using System;
using System.IO;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests which edits in a Packages/ folder count as edited packages.
    /// </summary>
    [TestFixture]
    public sealed class PackageFilesFingerprintTests
    {
        private string _packagesDirectory;

        [SetUp]
        public void SetUp()
        {
            _packagesDirectory = Path.Combine(Path.GetTempPath(), "uloop-package-files-" + Guid.NewGuid().ToString("N"));
            WriteFile("manifest.json", "{\"dependencies\":{}}");
            WriteFile("packages-lock.json", "{}");
            WriteFile("com.example.embedded/package.json", "{\"version\":\"1.0.0\"}");
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_packagesDirectory, recursive: true);
        }

        /// <summary>
        /// Verifies every edit that can change the packages of a project changes the fingerprint.
        /// </summary>
        [TestCase("manifest.json", "{\"dependencies\":{\"com.example.new\":\"1.0.0\"}}")]
        [TestCase("packages-lock.json", "{\"dependencies\":{}}")]
        [TestCase("com.example.embedded/package.json", "{\"version\":\"1.0.1\"}")]
        [TestCase("com.example.added/package.json", "{\"version\":\"1.0.0\"}")]
        public void Read_WhenAPackageFileChanged_Differs(string relativePath, string content)
        {
            string before = PackageFilesFingerprint.Read(_packagesDirectory);

            WriteFile(relativePath, content);

            Assert.That(PackageFilesFingerprint.Read(_packagesDirectory), Is.Not.EqualTo(before));
        }

        /// <summary>
        /// Verifies taking a package folder out of Packages/ or deleting the lock file changes the fingerprint.
        /// </summary>
        [Test]
        public void Read_WhenAPackageFileIsRemoved_Differs()
        {
            string before = PackageFilesFingerprint.Read(_packagesDirectory);
            Directory.Delete(Path.Combine(_packagesDirectory, "com.example.embedded"), recursive: true);
            string withoutFolder = PackageFilesFingerprint.Read(_packagesDirectory);
            File.Delete(Path.Combine(_packagesDirectory, "packages-lock.json"));
            string withoutLockFile = PackageFilesFingerprint.Read(_packagesDirectory);

            Assert.That(withoutFolder, Is.Not.EqualTo(before));
            Assert.That(withoutLockFile, Is.Not.EqualTo(withoutFolder));
        }

        /// <summary>
        /// Verifies a file written again with the same content, a script inside a package, and a folder that is no
        /// package do not count as edited packages: compile handles those without the Package Manager.
        /// </summary>
        [Test]
        public void Read_WhenNoPackageChanged_StaysEqual()
        {
            string before = PackageFilesFingerprint.Read(_packagesDirectory);

            WriteFile("manifest.json", "{\"dependencies\":{}}");
            WriteFile("com.example.embedded/Runtime/Script.cs", "class Script {}");
            WriteFile("notes/readme.txt", "no package");

            Assert.That(PackageFilesFingerprint.Read(_packagesDirectory), Is.EqualTo(before));
        }

        private void WriteFile(string relativePath, string content)
        {
            string path = Path.Combine(_packagesDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
        }
    }
}
