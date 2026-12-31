using System;
using System.IO;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Covers when a path gets the prefix that file IO beyond the legacy MAX_PATH needs on Windows.
    /// </summary>
    public class EditorFileSystemPathTests
    {
        /// <summary>
        /// What: a short absolute Windows path remains unchanged.
        /// </summary>
        [Test]
        public void GetFileSystemPath_ShortWindowsPath_ReturnsUnchangedPath()
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Assert.Pass("Windows extended-length path handling applies only on Windows.");
                return;
            }

            string path = Path.GetFullPath("short.cs");
            Assert.That(path.Length, Is.LessThan(260), "Test path must remain below legacy MAX_PATH.");

            Assert.That(EditorFileSystemPath.GetFileSystemPath(path), Is.EqualTo(path));
        }

        /// <summary>
        /// What: a Windows path at or beyond legacy MAX_PATH receives the extended-length prefix.
        /// </summary>
        [Test]
        public void GetFileSystemPath_LongWindowsPath_AddsExtendedLengthPrefix()
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Assert.Pass("Windows extended-length path handling applies only on Windows.");
                return;
            }

            string basePath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "uloop-path-test"));
            string path = basePath + Path.DirectorySeparatorChar +
                new string('a', Math.Max(1, 260 - basePath.Length));
            Assert.That(path.Length, Is.GreaterThanOrEqualTo(260));

            Assert.That(EditorFileSystemPath.GetFileSystemPath(path), Is.EqualTo(@"\\?\" + path));
        }

        /// <summary>
        /// What: a short Windows directory receives the extended-length prefix as soon as the longest path
        /// below it reaches legacy MAX_PATH, and not one character earlier.
        /// </summary>
        [TestCase(259, false)]
        [TestCase(260, true)]
        public void GetFileSystemPathWithRoom_WindowsDirectory_CountsWhatIsAppended(int longestPathLength, bool prefixed)
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Assert.Pass("Windows extended-length path handling applies only on Windows.");
                return;
            }

            const string directory = @"C:\project";

            string path = EditorFileSystemPath.GetFileSystemPathWithRoom(directory, longestPathLength - directory.Length);

            Assert.That(path, Is.EqualTo(prefixed ? @"\\?\" + directory : directory));
        }

        /// <summary>
        /// What: a path that needs no prefix is given back as it is, also when its drive is left out.
        /// </summary>
        [TestCase(@"\folder\file.cs")]
        [TestCase(@"folder\file.cs")]
        [TestCase(@"C:\folder\file.cs")]
        public void GetFileSystemPath_ShortWindowsPath_ReturnsUnchangedPath(string path)
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Assert.Pass("Windows extended-length path handling applies only on Windows.");
                return;
            }

            Assert.That(EditorFileSystemPath.GetFileSystemPath(path), Is.EqualTo(path));
        }

        /// <summary>
        /// What: a directory that is searched gets the prefix whatever its length, because the names below
        /// it are not known yet.
        /// </summary>
        [Test]
        public void GetSearchedDirectoryPath_ShortWindowsDirectory_ReturnsExtendedLengthPath()
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Assert.Pass("Windows extended-length path handling applies only on Windows.");
                return;
            }

            Assert.That(EditorFileSystemPath.GetSearchedDirectoryPath(@"C:\folder"), Is.EqualTo(@"\\?\C:\folder"));
        }

        /// <summary>
        /// What: a rooted Windows path that leaves its drive out is measured with the drive, which makes it
        /// two characters longer.
        /// </summary>
        [Test]
        public void GetFileSystemPath_WindowsPathWithoutDrive_IsMeasuredWithIt()
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Assert.Pass("Windows extended-length path handling applies only on Windows.");
                return;
            }

            string path = @"\" + new string('a', 128) + @"\" + new string('b', 129);
            Assert.That(path.Length, Is.EqualTo(259));

            Assert.That(EditorFileSystemPath.GetFileSystemPath(path), Is.EqualTo(@"\\?\" + Path.GetFullPath(path)));
        }

        /// <summary>
        /// What: the files of a directory whose own path is beyond legacy MAX_PATH are listed by the
        /// pattern, and their paths start with the directory as given.
        /// </summary>
        [Test]
        public void ListFiles_LongDirectory_GivesPathsBelowTheDirectoryAsGiven()
        {
            string root = Path.Combine(Path.GetTempPath(), "uloop-test-" + Guid.NewGuid().ToString("N"));
            string directory = Path.Combine(root, new string('d', 100), new string('e', 100), new string('f', 60));
            string createdDirectory = EditorFileSystemPath.GetNewDirectoryPath(directory);
            Directory.CreateDirectory(createdDirectory);
            try
            {
                File.WriteAllText(Path.Combine(createdDirectory, "listed.txt"), string.Empty);
                File.WriteAllText(Path.Combine(createdDirectory, "other.cs"), string.Empty);

                Assert.That(
                    EditorFileSystemPath.ListFiles(directory, "*.txt"),
                    Is.EqualTo(new[] { Path.Combine(directory, "listed.txt") }));
            }
            finally
            {
                Directory.Delete(EditorFileSystemPath.GetFileSystemPathWithRoom(root, 300), recursive: true);
            }
        }

        /// <summary>
        /// What: a listing of everything below a short directory also gives the files whose paths are
        /// beyond legacy MAX_PATH, and every path starts with the directory as given.
        /// </summary>
        [Test]
        public void ListFilesBelow_ShortDirectoryWithLongEntries_GivesEveryMatchBelowTheDirectoryAsGiven()
        {
            string root = Path.Combine(Path.GetTempPath(), "uloop-test-" + Guid.NewGuid().ToString("N"));
            string longDirectory = Path.Combine(root, new string('d', 100), new string('e', 100), new string('f', 60));
            string createdDirectory = EditorFileSystemPath.GetNewDirectoryPath(longDirectory);
            Directory.CreateDirectory(createdDirectory);
            try
            {
                File.WriteAllText(Path.Combine(root, "listed.txt"), string.Empty);
                File.WriteAllText(Path.Combine(createdDirectory, "listed.txt"), string.Empty);
                File.WriteAllText(Path.Combine(createdDirectory, "other.cs"), string.Empty);

                Assert.That(
                    EditorFileSystemPath.ListFilesBelow(root, "*.txt"),
                    Is.EquivalentTo(new[]
                    {
                        Path.Combine(root, "listed.txt"),
                        Path.Combine(longDirectory, "listed.txt")
                    }));
            }
            finally
            {
                Directory.Delete(EditorFileSystemPath.GetFileSystemPathWithRoom(root, 300), recursive: true);
            }
        }

        /// <summary>
        /// What: a long Windows UNC path is converted to the extended-length UNC form.
        /// </summary>
        [Test]
        public void GetFileSystemPath_LongWindowsUncPath_ConvertsToExtendedLengthUncPath()
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Assert.Pass("Windows extended-length path handling applies only on Windows.");
                return;
            }

            string path = @"\\server\share\" + new string('a', 260);
            string expected = @"\\?\UNC\" + path.Substring(2);

            Assert.That(EditorFileSystemPath.GetFileSystemPath(path), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: an already extended-length Windows path is not prefixed a second time.
        /// </summary>
        [Test]
        public void GetFileSystemPath_AlreadyExtendedWindowsPath_ReturnsUnchangedPath()
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Assert.Pass("Windows extended-length path handling applies only on Windows.");
                return;
            }

            string path = @"\\?\C:\" + new string('a', 260);

            Assert.That(EditorFileSystemPath.GetFileSystemPath(path), Is.EqualTo(path));
        }

        /// <summary>
        /// What: non-Windows paths remain unchanged regardless of length.
        /// </summary>
        [Test]
        public void GetFileSystemPath_LongNonWindowsPath_ReturnsUnchangedPath()
        {
            if (Path.DirectorySeparatorChar == '\\')
            {
                Assert.Pass("Non-Windows path behavior cannot be exercised on Windows.");
                return;
            }

            string path = "/" + new string('a', 300);

            Assert.That(EditorFileSystemPath.GetFileSystemPath(path), Is.EqualTo(path));
        }
    }
}
