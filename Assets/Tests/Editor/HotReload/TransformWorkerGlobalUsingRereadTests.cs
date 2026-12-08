using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// When the resident worker reads a source of the assembly again to look for a global using. The
    /// source is not part of the reload; its global using shows in the shim source.
    /// </summary>
    public class TransformWorkerGlobalUsingRereadTests
    {
        private const string AliasUsing = "using HotReloadRereadAlias = System.Text.StringBuilder";
        private const string WithGlobalUsing = "global " + AliasUsing + ";\n";

        // The same length as the text with the global using, so only the write time can tell them apart.
        private const string WithoutGlobalUsing = "//obal " + AliasUsing + ";\n";

        private static readonly DateTime SettledWriteTimeUtc = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        private string _directoryPath;
        private string _siblingPath;

        [SetUp]
        public void SetUp()
        {
            string projectRootPath = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            _directoryPath = Path.Combine(
                projectRootPath, "Library", "UloopHotReloadTests", "TransformWorkerGlobalUsingReread", Path.GetRandomFileName());
            Directory.CreateDirectory(_directoryPath);
            _siblingPath = Path.Combine(_directoryPath, "Sibling.cs");
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_directoryPath, recursive: true);
        }

        /// <summary>
        /// What: a source without a global using is not read again while its size and write time stay
        /// the same. The content changes behind an unchanged stamp, because only that tells a
        /// remembered source from one that was read again.
        /// </summary>
        [Test]
        public async Task Run_SiblingWithTheSameStamp_IsNotReadAgain()
        {
            WriteSibling(WithoutGlobalUsing, SettledWriteTimeUtc);
            Assert.That(await RunAndReadShimSourceAsync(), Does.Not.Contain(AliasUsing));

            WriteSibling(WithGlobalUsing, SettledWriteTimeUtc);

            Assert.That(await RunAndReadShimSourceAsync(), Does.Not.Contain(AliasUsing));
        }

        /// <summary>
        /// What: a global using added to a source after a first reload reaches the shim of the next one
        /// when only the write time of the source changed.
        /// </summary>
        [Test]
        public async Task Run_SiblingWithANewWriteTime_IsReadAgain()
        {
            WriteSibling(WithoutGlobalUsing, SettledWriteTimeUtc);
            Assert.That(await RunAndReadShimSourceAsync(), Does.Not.Contain(AliasUsing));

            WriteSibling(WithGlobalUsing, SettledWriteTimeUtc.AddSeconds(10));

            Assert.That(await RunAndReadShimSourceAsync(), Does.Contain(AliasUsing));
        }

        /// <summary>
        /// What: a global using added after a first reload is found when only the size of the source
        /// changed, as after a copy that keeps write times.
        /// </summary>
        [Test]
        public async Task Run_SiblingWithANewSize_IsReadAgain()
        {
            WriteSibling(WithoutGlobalUsing, SettledWriteTimeUtc);
            Assert.That(await RunAndReadShimSourceAsync(), Does.Not.Contain(AliasUsing));

            WriteSibling(WithGlobalUsing + "\n", SettledWriteTimeUtc);

            Assert.That(await RunAndReadShimSourceAsync(), Does.Contain(AliasUsing));
        }

        /// <summary>
        /// What: a source written just now is read on every reload, because a second write within the
        /// same tick of the file system would leave the same write time. The write time lies ahead of
        /// the clock, so a slow machine cannot make it old enough during the test.
        /// </summary>
        [Test]
        public async Task Run_SiblingWrittenJustNow_IsReadAgain()
        {
            DateTime justWrittenUtc = DateTime.UtcNow.AddMinutes(10);
            WriteSibling(WithoutGlobalUsing, justWrittenUtc);
            Assert.That(await RunAndReadShimSourceAsync(), Does.Not.Contain(AliasUsing));

            WriteSibling(WithGlobalUsing, justWrittenUtc);

            Assert.That(await RunAndReadShimSourceAsync(), Does.Contain(AliasUsing));
        }

        /// <summary>
        /// What: the global using of an unchanged source reaches the shim of every reload, not only of
        /// the first one that read the source.
        /// </summary>
        [Test]
        public async Task Run_UnchangedSiblingWithAGlobalUsing_ReachesEveryShim()
        {
            WriteSibling(WithGlobalUsing, SettledWriteTimeUtc);

            Assert.That(await RunAndReadShimSourceAsync(), Does.Contain(AliasUsing));
            Assert.That(await RunAndReadShimSourceAsync(), Does.Contain(AliasUsing));
        }

        private void WriteSibling(string contents, DateTime writeTimeUtc)
        {
            File.WriteAllText(_siblingPath, contents);
            File.SetLastWriteTimeUtc(_siblingPath, writeTimeUtc);
        }

        private async Task<string> RunAndReadShimSourceAsync()
        {
            TransformWorkerInputDto fixture = TransformWorkerClientTests.BuildE2EFixtureInput();
            TransformWorkerInputDto input = TransformWorkerClientTests.BuildInputForSource(
                fixture.sources[0].sourcePath,
                fixture.sources[0].projectRelativePath,
                additionalAssemblySourcePaths: new[] { _siblingPath });

            TransformWorkerClientResult result =
                await HotReloadCompositionRoot.Services.TransformWorkerClient.RunAsync(input, CancellationToken.None);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.entries, Is.Not.Empty);
            return result.Output.shimSource;
        }
    }
}
