using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests that the files of the package that Unity on Windows cannot import at a long path lie in short folders.
    /// </summary>
    public class PackagePathLengthTests
    {
        private const int LongestSupportedProjectRootLength = 150;
        private const int WindowsLegacyMaxPathLength = 260;

        // Only the kinds that Unity cannot import at a long path; images, prefabs, assembly definitions and
        // libraries work at any length.
        private static readonly string[] LimitedExtensions = { ".uxml", ".uss" };

        [Test]
        public void LimitedFiles_WhenThePackageIsInstalledInALongProject_StayBelowTheWindowsPathLimit()
        {
            // Tests that a new or moved file of these kinds does not get out of Unity's reach on Windows.
            string packageRoot = Path.Combine(UnityCliLoopPathResolver.GetProjectRoot(), "Packages", "src");
            string installedPackage = new string('r', LongestSupportedProjectRootLength) +
                "/Library/PackageCache/" + UnityCliLoopConstants.PACKAGE_NAME + "@123456789abc/";
            string[] limitedFiles = EditorFileSystemPath.ListFilesBelow(packageRoot, "*")
                .Where(path => LimitedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .Select(path => path.Substring(packageRoot.Length + 1).Replace('\\', '/'))
                .ToArray();

            string[] tooLong = limitedFiles
                .Where(path => (installedPackage + path).Length >= WindowsLegacyMaxPathLength)
                .ToArray();

            Assert.That(limitedFiles, Has.Some.EndsWith(".uxml").And.Some.EndsWith(".uss"));
            Assert.That(tooLong, Is.Empty);
        }
    }
}
