using System;
using System.Collections.Generic;
using System.IO;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.DynamicCodeToolTests
{
    /// <summary>
    /// Files of dynamic compilation at paths of 260 characters and more, which the Editor on Windows only
    /// reaches with a prefix. Elsewhere these tests only show that such a path changes nothing.
    /// </summary>
    public sealed class DynamicCompilationLongPathTests
    {
        private string _temporaryRoot;
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _temporaryRoot = Path.Combine(Path.GetTempPath(), "uloop-test-" + Guid.NewGuid().ToString("N"));
            _directory = Path.Combine(_temporaryRoot, new string('d', 100), new string('e', 100), new string('f', 60));
            Directory.CreateDirectory(EditorFileSystemPath.GetNewDirectoryPath(_directory));
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(EditorFileSystemPath.GetFileSystemPathWithRoom(_temporaryRoot, 400), recursive: true);
        }

        /// <summary>
        /// What: the response file for a compiler process of its own is written to a long path, read again
        /// for the second source, and names both sources by the paths without a prefix.
        /// </summary>
        [Test]
        public void WriteMultipleSourcesCompilerResponseFile_LongPath_NamesEverySource()
        {
            string responseFilePath = Path.Combine(_directory, "request.rsp");
            string[] sourcePaths = { Path.Combine(_directory, "First.cs"), Path.Combine(_directory, "Second.cs") };

            RoslynCompilerRequestFileWriter.WriteMultipleSourcesCompilerResponseFile(
                responseFilePath,
                sourcePaths,
                Path.Combine(_directory, "output.dll"),
                Array.Empty<string>(),
                Array.Empty<string>(),
                allowUnsafeCode: false,
                emitDebugCode: false);

            string[] lines = File.ReadAllLines(EditorFileSystemPath.GetFileSystemPath(responseFilePath));
            Assert.That(
                new[] { lines[lines.Length - 2], lines[lines.Length - 1] },
                Is.EqualTo(new[] { "\"" + sourcePaths[0] + "\"", "\"" + sourcePaths[1] + "\"" }));
        }

        /// <summary>
        /// What: a dll at a long path that a caller adds is in the reference set, and one that does not
        /// exist is not.
        /// </summary>
        [Test]
        public void BuildReferenceSet_LongPath_KeepsTheReferenceThatExists()
        {
            string reference = Path.Combine(_directory, "LibraryOfAPackage.dll");
            string missingReference = Path.Combine(_directory, "MissingLibraryOfAPackage.dll");
            File.WriteAllText(EditorFileSystemPath.GetFileSystemPath(reference), "dll");

            List<string> references = DynamicReferenceSetBuilder.BuildReferenceSet(
                new List<string> { missingReference, reference },
                null,
                null);

            Assert.That(references, Does.Contain(reference));
            Assert.That(references, Does.Not.Contain(missingReference));
        }

        /// <summary>
        /// What: a dll at a long path stays among the references, as the path the compiler takes.
        /// </summary>
        [Test]
        public void MergeReferencesByAssemblyName_LongPath_KeepsTheReference()
        {
            string reference = Path.Combine(_directory, "LibraryOfAPackage.dll");
            File.WriteAllText(EditorFileSystemPath.GetFileSystemPath(reference), "dll");

            string[] references = DynamicReferenceSetBuilder.MergeReferencesByAssemblyName(
                Array.Empty<string>(),
                new List<string> { reference });

            Assert.That(references, Is.EqualTo(new[] { reference }));
        }
    }
}
