using System;
using System.IO;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// When the hash of the worker sources is remembered and when the sources are read again. A
    /// wrong answer runs a worker compiled from older sources.
    /// </summary>
    public class TransformWorkerSourceHashCacheTests
    {
        private static readonly DateTime SettledWriteTimeUtc = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        private string _directoryPath;

        [SetUp]
        public void SetUp()
        {
            string projectRootPath = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            _directoryPath = Path.Combine(
                projectRootPath, "Library", "UloopHotReloadTests", "TransformWorkerSourceHashCache", Path.GetRandomFileName());
            Directory.CreateDirectory(_directoryPath);
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_directoryPath, recursive: true);
        }

        /// <summary>
        /// What: sources with the same paths, sizes and write times are not read again. The content
        /// changes behind an unchanged stamp, because only that tells a remembered hash from a new one.
        /// </summary>
        [Test]
        public void GetHash_WhenNoStampChanged_DoesNotReadTheSourcesAgain()
        {
            string path = WriteSource("alpha.cs", "class A {}", SettledWriteTimeUtc);
            TransformWorkerSourceHashCache cache = new TransformWorkerSourceHashCache();
            byte[] first = cache.GetHash(new[] { path });

            WriteSource("alpha.cs", "class B {}", SettledWriteTimeUtc);

            Assert.That(cache.GetHash(new[] { path }), Is.EqualTo(first));
        }

        /// <summary>
        /// What: a new write time of a source that is not the first one gives a new hash, even when
        /// the size stays the same.
        /// </summary>
        [Test]
        public void GetHash_WhenAWriteTimeChanged_ReadsTheSourcesAgain()
        {
            string alpha = WriteSource("alpha.cs", "class A {}", SettledWriteTimeUtc);
            string zeta = WriteSource("zeta.cs", "class Y {}", SettledWriteTimeUtc);
            TransformWorkerSourceHashCache cache = new TransformWorkerSourceHashCache();
            byte[] first = cache.GetHash(new[] { alpha, zeta });

            WriteSource("zeta.cs", "class Z {}", SettledWriteTimeUtc.AddSeconds(10));

            Assert.That(cache.GetHash(new[] { alpha, zeta }), Is.Not.EqualTo(first));
        }

        /// <summary>
        /// What: a new size gives a new hash even when the write time stays the same, as after a copy
        /// that keeps write times.
        /// </summary>
        [Test]
        public void GetHash_WhenASizeChanged_ReadsTheSourcesAgain()
        {
            string path = WriteSource("alpha.cs", "class A {}", SettledWriteTimeUtc);
            TransformWorkerSourceHashCache cache = new TransformWorkerSourceHashCache();
            byte[] first = cache.GetHash(new[] { path });

            WriteSource("alpha.cs", "class Alpha {}", SettledWriteTimeUtc);

            Assert.That(cache.GetHash(new[] { path }), Is.Not.EqualTo(first));
        }

        /// <summary>
        /// What: a renamed source gives a new hash although its content, size and write time are the same.
        /// </summary>
        [Test]
        public void GetHash_WhenASourceWasRenamed_ReadsTheSourcesAgain()
        {
            string alpha = WriteSource("alpha.cs", "class A {}", SettledWriteTimeUtc);
            string beta = WriteSource("beta.cs", "class A {}", SettledWriteTimeUtc);
            TransformWorkerSourceHashCache cache = new TransformWorkerSourceHashCache();
            byte[] first = cache.GetHash(new[] { alpha });

            Assert.That(cache.GetHash(new[] { beta }), Is.Not.EqualTo(first));
        }

        /// <summary>
        /// What: a source added after the known ones gives a new hash, and so does removing it again.
        /// </summary>
        [Test]
        public void GetHash_WhenASourceWasAddedOrRemoved_ReadsTheSourcesAgain()
        {
            string alpha = WriteSource("alpha.cs", "class A {}", SettledWriteTimeUtc);
            string zeta = WriteSource("zeta.cs", "class Z {}", SettledWriteTimeUtc);
            TransformWorkerSourceHashCache cache = new TransformWorkerSourceHashCache();
            byte[] one = cache.GetHash(new[] { alpha });

            byte[] two = cache.GetHash(new[] { alpha, zeta });

            Assert.That(two, Is.Not.EqualTo(one));
            Assert.That(cache.GetHash(new[] { alpha }), Is.EqualTo(one));
        }

        /// <summary>
        /// What: a source written just now is read on every call, because a second write within the
        /// same tick of the file system would leave the same write time. The write time lies ahead of
        /// the clock, so a slow machine cannot make it old enough during the test.
        /// </summary>
        [Test]
        public void GetHash_WhenASourceWasJustWritten_ReadsTheSourcesAgain()
        {
            DateTime justWrittenUtc = DateTime.UtcNow.AddMinutes(10);
            string alpha = WriteSource("alpha.cs", "class A {}", SettledWriteTimeUtc);
            string zeta = WriteSource("zeta.cs", "class Y {}", justWrittenUtc);
            TransformWorkerSourceHashCache cache = new TransformWorkerSourceHashCache();
            byte[] first = cache.GetHash(new[] { alpha, zeta });

            WriteSource("zeta.cs", "class Z {}", justWrittenUtc);

            Assert.That(cache.GetHash(new[] { alpha, zeta }), Is.Not.EqualTo(first));
        }

        private string WriteSource(string fileName, string contents, DateTime writeTimeUtc)
        {
            string path = Path.Combine(_directoryPath, fileName);
            File.WriteAllText(path, contents);
            File.SetLastWriteTimeUtc(path, writeTimeUtc);
            return path;
        }
    }
}
