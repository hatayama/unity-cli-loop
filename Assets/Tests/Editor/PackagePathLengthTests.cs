using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests that the files of the package that Unity on Windows cannot open at a long path lie in short folders.
    /// </summary>
    public class PackagePathLengthTests
    {
        private const int LongestSupportedProjectRootLength = 150;
        private const int WindowsLegacyMaxPathLength = 260;

        // Only the files that Unity opens itself without its support for long paths; it opens images, prefabs
        // and assembly definitions at any length.
        private static readonly string[] LimitedFileNameEndings = { ".uxml", ".uss", "UnityCliLoop.0Harmony.dll" };

        [Test]
        public void LimitedFiles_WhenThePackageIsInstalledInALongProject_StayBelowTheWindowsPathLimit()
        {
            // Tests that a new or moved file of these kinds does not get out of Unity's reach on Windows.
            string packageRoot = Path.Combine(UnityCliLoopPathResolver.GetProjectRoot(), "Packages", "src");
            string installedPackage = new string('r', LongestSupportedProjectRootLength) +
                "/Library/PackageCache/" + UnityCliLoopConstants.PACKAGE_NAME + "@123456789abc/";
            string[] limitedFiles = Directory.GetFiles(packageRoot, "*", SearchOption.AllDirectories)
                .Where(path => LimitedFileNameEndings.Any(ending => path.EndsWith(ending, StringComparison.Ordinal)))
                .Select(path => path.Substring(packageRoot.Length + 1).Replace('\\', '/'))
                .ToArray();

            string[] tooLong = limitedFiles
                .Where(path => (installedPackage + path).Length >= WindowsLegacyMaxPathLength)
                .ToArray();

            Assert.That(limitedFiles, Has.Some.EndsWith(".uxml").And.Some.EndsWith(".uss").And.Some.EndsWith(".dll"));
            Assert.That(tooLong, Is.Empty);
        }
    }
}
