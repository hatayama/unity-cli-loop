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
    /// When the resident worker reads a referenced assembly again. A reference that was readable in a
    /// first request is replaced by bytes that are no assembly; the worker reports it only when it
    /// reads the file again.
    /// </summary>
    public class TransformWorkerReferenceRereadTests
    {
        private static readonly DateTime SettledWriteTimeUtc = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        private string _directoryPath;
        private string _sourcePath;
        private string _targetPath;
        private string _targetMvid;
        private string _referencePath;
        private int _referenceLength;

        [SetUp]
        public void SetUp()
        {
            string projectRootPath = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            _directoryPath = Path.Combine(
                projectRootPath, "Library", "UloopHotReloadTests", "TransformWorkerReferenceReread", Path.GetRandomFileName());
            Directory.CreateDirectory(_directoryPath);
            _sourcePath = Path.Combine(_directoryPath, "Edited.cs");
            File.WriteAllText(_sourcePath, "namespace Example { public class Introduced { } }");
            _targetPath = Path.Combine(_directoryPath, "RereadTarget.dll");
            _targetMvid = TransformWorkerIntroducedTypeTestInputs.CreateAssemblyWithType(
                _targetPath, "RereadTarget", "Example", "Compiled");
            _referencePath = Path.Combine(_directoryPath, "RereadReference.dll");
            TransformWorkerIntroducedTypeTestInputs.CreateAssemblyWithType(
                _referencePath, "RereadReference", "Example", "Referenced");
            _referenceLength = (int)new FileInfo(_referencePath).Length;
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_directoryPath, recursive: true);
        }

        /// <summary>
        /// What: a reference with the same size and write time is not read again. The content changes
        /// behind an unchanged stamp, because only that tells a remembered reference from a new one.
        /// </summary>
        [Test]
        public async Task Prepare_ReferenceWithTheSameStamp_IsNotReadAgain()
        {
            File.SetLastWriteTimeUtc(_referencePath, SettledWriteTimeUtc);
            Assert.That(await RunAndReadErrorsAsync(), Is.Empty);

            BreakReference(_referenceLength, SettledWriteTimeUtc);

            Assert.That(await RunAndReadErrorsAsync(), Is.Empty);
        }

        /// <summary>
        /// What: a reference of which only the write time changed is read again.
        /// </summary>
        [Test]
        public async Task Prepare_ReferenceWithANewWriteTime_IsReadAgain()
        {
            File.SetLastWriteTimeUtc(_referencePath, SettledWriteTimeUtc);
            Assert.That(await RunAndReadErrorsAsync(), Is.Empty);

            BreakReference(_referenceLength, SettledWriteTimeUtc.AddSeconds(10));

            Assert.That(await RunAndReadErrorsAsync(), Has.Some.Contains("could not be read: " + _referencePath));
        }

        /// <summary>
        /// What: a reference of which only the size changed is read again, as after a copy that keeps
        /// write times.
        /// </summary>
        [Test]
        public async Task Prepare_ReferenceWithANewSize_IsReadAgain()
        {
            File.SetLastWriteTimeUtc(_referencePath, SettledWriteTimeUtc);
            Assert.That(await RunAndReadErrorsAsync(), Is.Empty);

            BreakReference(_referenceLength + 1, SettledWriteTimeUtc);

            Assert.That(await RunAndReadErrorsAsync(), Has.Some.Contains("could not be read: " + _referencePath));
        }

        /// <summary>
        /// What: a reference written just now is read on every request, because a second write within
        /// the same tick of the file system would leave the same write time. The write time lies ahead
        /// of the clock, so a slow machine cannot make it old enough during the test.
        /// </summary>
        [Test]
        public async Task Prepare_ReferenceWrittenJustNow_IsReadAgain()
        {
            DateTime justWrittenUtc = DateTime.UtcNow.AddMinutes(10);
            File.SetLastWriteTimeUtc(_referencePath, justWrittenUtc);
            Assert.That(await RunAndReadErrorsAsync(), Is.Empty);

            BreakReference(_referenceLength, justWrittenUtc);

            Assert.That(await RunAndReadErrorsAsync(), Has.Some.Contains("could not be read: " + _referencePath));
        }

        /// <summary>
        /// What: a reference that was deleted after a first request is reported as missing instead of
        /// being served from memory.
        /// </summary>
        [Test]
        public async Task Prepare_ReferenceDeletedAfterAFirstRequest_IsReportedAsMissing()
        {
            File.SetLastWriteTimeUtc(_referencePath, SettledWriteTimeUtc);
            Assert.That(await RunAndReadErrorsAsync(), Is.Empty);

            File.Delete(_referencePath);

            Assert.That(await RunAndReadErrorsAsync(), Has.Some.Contains("not found: " + _referencePath));
        }

        private void BreakReference(int length, DateTime writeTimeUtc)
        {
            File.WriteAllBytes(_referencePath, new byte[length]);
            File.SetLastWriteTimeUtc(_referencePath, writeTimeUtc);
        }

        private async Task<string[]> RunAndReadErrorsAsync()
        {
            TransformWorkerInputDto input = TransformWorkerIntroducedTypeTestInputs.CreatePreparationInput(
                _sourcePath,
                _targetPath,
                "RereadTarget",
                _targetMvid,
                new[] { _referencePath },
                Array.Empty<string>());

            TransformWorkerClientResult result =
                await HotReloadCompositionRoot.Services.TransformWorkerClient.RunAsync(input, CancellationToken.None);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            return result.Output.files[0].parseErrors;
        }
    }
}
