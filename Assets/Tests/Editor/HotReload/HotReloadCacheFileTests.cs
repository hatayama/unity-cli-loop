using System;
using System.IO;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Covers what a cache file holds after a write that succeeds and after one that throws.
    /// </summary>
    public class HotReloadCacheFileTests
    {
        private string _directory;
        private string _path;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "uloop-cache-file-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _path = Path.Combine(_directory, "cache.txt");
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_directory, recursive: true);
        }

        /// <summary>
        /// What: the content is written to a file beside the target whose name is only a few characters
        /// longer, and it replaces the file that was there. A temporary file an interrupted write left
        /// is no obstacle.
        /// </summary>
        [Test]
        public void Write_ReplacesTheFileThroughAShortTemporaryName()
        {
            File.WriteAllText(_path, "old");
            File.WriteAllText(_path + ".tmp", "left behind, and longer than the new content");
            string writtenPath = null;

            HotReloadCacheFile.Write(_path, temporaryPath =>
            {
                writtenPath = temporaryPath;
                File.WriteAllText(temporaryPath, "new");
            });

            Assert.That(writtenPath, Is.EqualTo(_path + ".tmp"));
            Assert.That(File.ReadAllText(_path), Is.EqualTo("new"));
            Assert.That(Directory.GetFiles(_directory), Is.EqualTo(new[] { _path }));
        }

        /// <summary>
        /// What: when the write throws half-way, the caller sees the exception, the earlier file still
        /// has its content, and no temporary file is left.
        /// </summary>
        [Test]
        public void Write_WhenTheWriteThrows_KeepsTheEarlierFile()
        {
            File.WriteAllText(_path, "old");

            TestDelegate write = () => HotReloadCacheFile.Write(_path, temporaryPath =>
            {
                File.WriteAllText(temporaryPath, "half");
                throw new InvalidOperationException("The write stops here.");
            });

            Assert.That(write, Throws.InvalidOperationException);
            Assert.That(File.ReadAllText(_path), Is.EqualTo("old"));
            Assert.That(Directory.GetFiles(_directory), Is.EqualTo(new[] { _path }));
        }
    }
}
