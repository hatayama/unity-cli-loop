using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Pdb;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using UnityEditor.Compilation;

using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

using UnityCompilationAssembly = UnityEditor.Compilation.Assembly;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// EditMode coverage for portable-PDB document checksums used by hot-reload source snapshots.
    /// </summary>
    public class HotReloadSourceSnapshotTests
    {
        private const string TestAssemblyName = "UnityCLILoop.Tests.Editor.HotReload";
        private const string FixtureProjectRelativePath =
            "Assets/Tests/Editor/HotReload/HotReloadE2EFixtures.cs";
        private const string CoreFixtureProjectRelativePath =
            "Assets/Tests/Editor/HotReload/HotReloadCoreFixtures.cs";
        private const string PredefinedEditorAssemblyName = "Assembly-CSharp-Editor";
        private const string PredefinedEditorFixtureProjectRelativePath =
            "Assets/RegressionHarness/AnnotatedScreenshotMismatch/Editor/AnnotatedScreenshotMismatchSceneBuilder.cs";
        private const string BodylessFixtureProjectRelativePath =
            "Assets/Tests/Editor/HotReload/HotReloadSnapshotBodylessFixture.cs";
        private const string PausePointsRuntimeAssemblyName = "UnityCLILoop.PausePoints.Runtime";
        // A file of this repository's embedded package, whose folder differs from its package name.
        private const string PackageSourceAssetPath =
            "Packages/io.github.hatayama.uloopmcp/Runtime/PausePoints/UloopPausePoint.cs";
        private const string PackageSourcePhysicalPath = "Packages/src/Runtime/PausePoints/UloopPausePoint.cs";

        /// <summary>
        /// What: the portable PDB next to a script assembly carries a per-document checksum that matches the hash of the source file bytes, which the snapshot baseline validation relies on.
        /// </summary>
        [Test]
        public void PortablePdb_DocumentChecksum_MatchesSourceFileBytes()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dllPath = Path.Combine(
                projectRoot,
                "Library",
                "ScriptAssemblies",
                TestAssemblyName + ".dll");
            string pdbPath = Path.ChangeExtension(dllPath, ".pdb");
            string fixtureAbsolutePath = Path.Combine(projectRoot, FixtureProjectRelativePath);

            Assert.That(File.Exists(dllPath), Is.True, "Test assembly DLL must exist at " + dllPath);
            Assert.That(File.Exists(pdbPath), Is.True, "Portable PDB must exist next to the test assembly DLL.");
            Assert.That(File.Exists(fixtureAbsolutePath), Is.True, "E2E fixture source must exist.");

            Document document = FindDocumentForProjectRelativePath(dllPath, pdbPath, FixtureProjectRelativePath);
            Assert.That(document, Is.Not.Null, "PDB must contain a document for " + FixtureProjectRelativePath);
            Assert.That(document.Hash, Is.Not.Null.And.Not.Empty, "Document.Hash must be non-empty for baseline validation.");

            byte[] sourceBytes = File.ReadAllBytes(fixtureAbsolutePath);
            byte[] expectedHash = ComputeDocumentHash(document.HashAlgorithm, sourceBytes);
            Assert.That(
                expectedHash.SequenceEqual(document.Hash),
                Is.True,
                "Document.Hash must equal the hash of the on-disk source bytes (algorithm="
                + document.HashAlgorithm + ").");
        }

        /// <summary>
        /// What: the PDB document index finds, for files of two assemblies, the same document a walk that stops at the first matching sequence point returns.
        /// </summary>
        [Test]
        public void TryFindDocument_ReturnsTheSameDocumentAsTheWalk()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string persistenceDirectory = Path.Combine(Path.GetTempPath(), "uloop-pdb-documents-" + Guid.NewGuid().ToString("N"));
            HotReloadPdbDocumentIndex index = new HotReloadPdbDocumentIndex(persistenceDirectory);
            try
            {
                AssertIndexFindsTheWalkedDocument(index, TestAssemblyDllPath(projectRoot), FixtureProjectRelativePath);
                AssertIndexFindsTheWalkedDocument(index, TestAssemblyDllPath(projectRoot), CoreFixtureProjectRelativePath);
                AssertIndexFindsTheWalkedDocument(
                    index,
                    Path.Combine(
                        projectRoot,
                        HotReloadConstants.ScriptAssembliesRelativeDirectory,
                        PredefinedEditorAssemblyName + HotReloadConstants.CompiledAssemblyExtension),
                    PredefinedEditorFixtureProjectRelativePath);
            }
            finally
            {
                if (Directory.Exists(persistenceDirectory))
                {
                    Directory.Delete(persistenceDirectory, recursive: true);
                }
            }
        }

        private static void AssertIndexFindsTheWalkedDocument(
            HotReloadPdbDocumentIndex index,
            string dllPath,
            string projectRelativePath)
        {
            string pdbPath = Path.ChangeExtension(dllPath, ".pdb");
            Document walked = FindDocumentForProjectRelativePath(dllPath, pdbPath, projectRelativePath);
            Assert.That(walked, Is.Not.Null, "Precondition: the walk must find a document for " + projectRelativePath);

            bool found = index.TryFindDocument(
                dllPath,
                pdbPath,
                HotReloadAssemblyMvid.Read(dllPath),
                projectRelativePath,
                out HotReloadPdbDocument indexed);

            Assert.That(found, Is.True, projectRelativePath);
            Assert.That(indexed.Url, Is.EqualTo(walked.Url), projectRelativePath);
            Assert.That(indexed.HashAlgorithm, Is.EqualTo(walked.HashAlgorithm), projectRelativePath);
            Assert.That(indexed.Hash.SequenceEqual(walked.Hash), Is.True, projectRelativePath);
        }

        /// <summary>
        /// What: LoadVerifiedSnapshotSource returns the on-disk fixture text when a PDB-validated snapshot exists for the test assembly.
        /// </summary>
        [Test]
        public void LoadVerifiedSnapshotSource_ForCapturedFixture_ReturnsOnDiskText()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dllPath = Path.Combine(
                projectRoot,
                HotReloadConstants.ScriptAssembliesRelativeDirectory,
                TestAssemblyName + HotReloadConstants.CompiledAssemblyExtension);
            string fixtureAbsolutePath = Path.Combine(projectRoot, FixtureProjectRelativePath);

            string loaded = HotReloadSourceBaseline.LoadVerifiedSnapshotSource(
                FixtureProjectRelativePath,
                dllPath);
            Assert.That(loaded, Is.Not.Null, "Verified snapshot must resolve after domain-reload capture.");
            Assert.That(loaded, Is.EqualTo(File.ReadAllText(fixtureAbsolutePath)));
        }

        /// <summary>
        /// What: predefined editor assemblies receive compile snapshots so bare hot reload can detect their changed sources.
        /// </summary>
        [Test]
        public void LoadVerifiedSnapshotSource_ForPredefinedEditorAssembly_ReturnsOnDiskText()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dllPath = Path.Combine(
                projectRoot,
                HotReloadConstants.ScriptAssembliesRelativeDirectory,
                PredefinedEditorAssemblyName + HotReloadConstants.CompiledAssemblyExtension);
            string fixtureAbsolutePath = Path.Combine(
                projectRoot,
                PredefinedEditorFixtureProjectRelativePath);

            string loaded = HotReloadSourceBaseline.LoadVerifiedSnapshotSource(
                PredefinedEditorFixtureProjectRelativePath,
                dllPath);

            Assert.That(loaded, Is.Not.Null, "Predefined editor assembly snapshot must exist after compile.");
            Assert.That(loaded, Is.EqualTo(File.ReadAllText(fixtureAbsolutePath)));
        }

        /// <summary>
        /// What: a source of an embedded package, given by the asset path Unity reports for it, loads
        /// its verified snapshot, and the miss description agrees that nothing is missing.
        /// </summary>
        [Test]
        public void LoadVerifiedSnapshotSource_PackageSourceGivenByItsAssetPath_ReturnsTheVerifiedSource()
        {
            HotReloadSourceSnapshotter.CaptureAfterDomainReload(HotReloadSnapshotCaptureInputs.ReadOnMainThread(), CancellationToken.None);
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dllPath = Path.Combine(
                projectRoot,
                HotReloadConstants.ScriptAssembliesRelativeDirectory,
                PausePointsRuntimeAssemblyName + HotReloadConstants.CompiledAssemblyExtension);

            string loaded = HotReloadSourceBaseline.LoadVerifiedSnapshotSource(PackageSourceAssetPath, dllPath);
            HotReloadSnapshotMissReason reason = HotReloadSourceBaseline.DescribeSnapshotMiss(PackageSourceAssetPath, dllPath, null);

            Assert.That(reason, Is.EqualTo(HotReloadSnapshotMissReason.None));
            Assert.That(loaded, Is.EqualTo(File.ReadAllText(Path.Combine(projectRoot, PackageSourcePhysicalPath))));
        }

        /// <summary>
        /// What: a capture after a domain reload writes one breakdown entry over a non-empty assembly
        /// list, carrying every phase time and count, none of them negative.
        /// </summary>
        [Test]
        public void CaptureAfterDomainReload_LogsOneBreakdownWithEveryPhase()
        {
            VibeLogger.ClearMemoryLogs();

            HotReloadSourceSnapshotter.CaptureAfterDomainReload(HotReloadSnapshotCaptureInputs.ReadOnMainThread(), CancellationToken.None);

            JObject context = HotReloadWarmUpTestDoubles.ReadSingleVibeContext(HotReloadConstants.VibeLogSourceSnapshotBreakdown);
            string[] fields =
            {
                "listingMs", "pdbSourcesMs", "packageLookupMs", "stampMs", "mvidMs", "statMs", "readWriteMs",
                "pdbCheckMs", "publishMs", "cleanupMs", "totalMs", "assemblies", "assembliesImmutable",
                "assembliesUnchanged", "assembliesCaptured", "assembliesSkippedPdbMismatch", "assembliesFromCompilerPdb", "filesCopied", "bytesCopied", "filesChecked"
            };
            foreach (string field in fields)
            {
                Assert.That(context[field], Is.Not.Null, field);
                Assert.That(context[field].Type, Is.EqualTo(JTokenType.Integer), field + " type");
                Assert.That((long)context[field], Is.GreaterThanOrEqualTo(0), field);
            }

            Assert.That((long)context["assemblies"], Is.GreaterThan(0));
        }

        /// <summary>
        /// What: in a Multiplayer Play Mode Virtual Player, whose root lies under the main project's
        /// Library, a package source's PDB document is found by the path the main project's compile
        /// recorded, so the verified snapshot loads instead of reporting NoDocumentInPdb.
        /// </summary>
        [Test]
        public void LoadVerifiedSnapshotSourceAt_VirtualPlayerRootAndPackageSource_FindsTheDocumentTheMainProjectCompiled()
        {
            string mainRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dllPath = Path.Combine(
                mainRoot,
                HotReloadConstants.ScriptAssembliesRelativeDirectory,
                PausePointsRuntimeAssemblyName + HotReloadConstants.CompiledAssemblyExtension);
            string physicalSourcePath = Path.Combine(mainRoot, PackageSourcePhysicalPath);
            Assert.That(File.Exists(dllPath), Is.True, "Precondition: the package assembly must be compiled.");
            Assert.That(File.Exists(physicalSourcePath), Is.True, "Precondition: the package source must exist.");

            string virtualPlayersDirectory = Path.Combine(mainRoot, "Library", "VP");
            bool createdVirtualPlayersDirectory = !Directory.Exists(virtualPlayersDirectory);
            string playerRoot = Path.Combine(virtualPlayersDirectory, "uloop-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                // The player's snapshot is planted by hand: a root under Library is not a project the
                // Editor resolves package asset paths for, so the capture would skip the source.
                string mvid = HotReloadAssemblyMvid.Read(dllPath);
                string snapshotDirectory = HotReloadSourceSnapshotLayout.AssemblyDirectory(
                    playerRoot,
                    PausePointsRuntimeAssemblyName,
                    mvid);
                Directory.CreateDirectory(snapshotDirectory);
                File.Copy(
                    physicalSourcePath,
                    HotReloadSourceSnapshotLayout.SourcePath(snapshotDirectory, PackageSourceAssetPath));
                HotReloadPdbDocumentIndex documentIndex = new HotReloadPdbDocumentIndex(
                    Path.Combine(playerRoot, HotReloadConstants.PdbDocumentsRelativeDirectory));

                HotReloadSnapshotMissReason reason = HotReloadSourceBaseline.DescribeSnapshotMissAt(
                    playerRoot,
                    PackageSourceAssetPath,
                    dllPath,
                    documentIndex,
                    null);
                string loaded = HotReloadSourceBaseline.LoadVerifiedSnapshotSourceAt(
                    playerRoot,
                    PackageSourceAssetPath,
                    dllPath,
                    documentIndex);

                Assert.That(reason, Is.EqualTo(HotReloadSnapshotMissReason.None));
                Assert.That(loaded, Is.EqualTo(File.ReadAllText(physicalSourcePath)));
            }
            finally
            {
                HotReloadLongPathDirectory.DeleteIfExists(playerRoot);

                if (createdVirtualPlayersDirectory
                    && Directory.Exists(virtualPlayersDirectory)
                    && Directory.GetFileSystemEntries(virtualPlayersDirectory).Length == 0)
                {
                    Directory.Delete(virtualPlayersDirectory);
                }
            }
        }

        /// <summary>
        /// What: a one-byte tamper of the snapshot bytes fails PDB checksum validation and yields null.
        /// </summary>
        [Test]
        public void LoadVerifiedSnapshotSource_WhenSnapshotBytesTampered_ReturnsNull()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dllPath = Path.Combine(
                projectRoot,
                HotReloadConstants.ScriptAssembliesRelativeDirectory,
                TestAssemblyName + HotReloadConstants.CompiledAssemblyExtension);

            string verified = HotReloadSourceBaseline.LoadVerifiedSnapshotSource(
                FixtureProjectRelativePath,
                dllPath);
            Assert.That(verified, Is.Not.Null, "Precondition: a verified snapshot must exist.");

            string mvid;
            using (Mono.Cecil.AssemblyDefinition assemblyDefinition =
                   Mono.Cecil.AssemblyDefinition.ReadAssembly(
                       dllPath,
                       new Mono.Cecil.ReaderParameters { InMemory = true }))
            {
                mvid = assemblyDefinition.MainModule.Mvid.ToString("N");
            }

            string realSnapshotPath = HotReloadSourceSnapshotLayout.SourcePath(
                HotReloadSourceSnapshotLayout.AssemblyDirectory(projectRoot, TestAssemblyName, mvid),
                FixtureProjectRelativePath);
            Assert.That(File.Exists(realSnapshotPath), Is.True);

            string fakeRoot = Path.Combine(Path.GetTempPath(), "uloop-hot-reload-snapshot-tamper-" + Guid.NewGuid().ToString("N"));
            string fakeSnapshotDir = HotReloadSourceSnapshotLayout.AssemblyDirectory(fakeRoot, TestAssemblyName, mvid);
            Directory.CreateDirectory(fakeSnapshotDir);
            string fakeSnapshotPath = HotReloadSourceSnapshotLayout.SourcePath(fakeSnapshotDir, FixtureProjectRelativePath);
            byte[] tampered = File.ReadAllBytes(realSnapshotPath);
            tampered[0] = (byte)(tampered[0] ^ 0xFF);
            File.WriteAllBytes(fakeSnapshotPath, tampered);

            try
            {
                string loaded = HotReloadSourceBaseline.LoadVerifiedSnapshotSourceAt(
                    fakeRoot,
                    FixtureProjectRelativePath,
                    dllPath,
                    HotReloadPdbDocumentIndex.Shared);
                Assert.That(loaded, Is.Null);
            }
            finally
            {
                HotReloadLongPathDirectory.DeleteIfExists(fakeRoot);
            }
        }

        /// <summary>
        /// What: a file whose compiled form has no method body has no PDB document, and the miss is
        /// reported as that rather than as a snapshot a compile has yet to write.
        /// </summary>
        [Test]
        public void DescribeSnapshotMiss_ForAFileWithoutMethodBodies_ReportsNoDocumentInPdb()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

            HotReloadSnapshotMissReason reason = HotReloadSourceBaseline.DescribeSnapshotMissAt(
                projectRoot,
                BodylessFixtureProjectRelativePath,
                TestAssemblyDllPath(projectRoot),
                HotReloadPdbDocumentIndex.Shared,
                null);

            Assert.That(reason, Is.EqualTo(HotReloadSnapshotMissReason.NoDocumentInPdb));
        }

        /// <summary>
        /// What: a project root with no snapshot tree reports the missing snapshot file.
        /// </summary>
        [Test]
        public void DescribeSnapshotMiss_WithoutASnapshotFile_ReportsNoSnapshotFile()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string emptyRoot = Path.Combine(Path.GetTempPath(), "uloop-hot-reload-snapshot-empty-" + Guid.NewGuid().ToString("N"));

            HotReloadSnapshotMissReason reason = HotReloadSourceBaseline.DescribeSnapshotMissAt(
                emptyRoot,
                FixtureProjectRelativePath,
                TestAssemblyDllPath(projectRoot),
                HotReloadPdbDocumentIndex.Shared,
                null);

            Assert.That(reason, Is.EqualTo(HotReloadSnapshotMissReason.NoSnapshotFile));
        }

        /// <summary>
        /// What: a listed file without a snapshot in an assembly whose PDB dropped nothing reports
        /// the missing snapshot a compile will write, even when no sequence point refers to it: such
        /// a file is one the last compile did not build yet, as after a rename the compile has not
        /// caught up with.
        /// </summary>
        [Test]
        public void DescribeSnapshotMiss_ListedFileWithoutASnapshotInAPdbThatDroppedNothing_ReportsNoSnapshotFile()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string emptyRoot = Path.Combine(Path.GetTempPath(), "uloop-hot-reload-snapshot-empty-" + Guid.NewGuid().ToString("N"));
            string dllPath = TestAssemblyDllPath(projectRoot);
            HotReloadPdbCompilationInfo compiled = HotReloadPdbCompilationInfo.Read(Path.ChangeExtension(dllPath, ".pdb"));
            Assert.That(compiled.SourceFileCount, Is.Not.Null, "Precondition: the compiler's PDB must record its source count.");
            Assert.That(compiled.DocumentCount, Is.GreaterThanOrEqualTo(compiled.SourceFileCount.Value), "Precondition: the compiler's PDB must drop nothing.");

            try
            {
                // Why a new index: the shared one answers from a list persisted by an earlier domain,
                // which would hide a change to how the drop is worked out.
                HotReloadSnapshotMissReason reason = HotReloadSourceBaseline.DescribeSnapshotMissAt(
                    emptyRoot,
                    BodylessFixtureProjectRelativePath,
                    dllPath,
                    new HotReloadPdbDocumentIndex(Path.Combine(emptyRoot, "PdbDocuments")),
                    null);

                Assert.That(reason, Is.EqualTo(HotReloadSnapshotMissReason.NoSnapshotFile));
            }
            finally
            {
                if (Directory.Exists(emptyRoot))
                {
                    Directory.Delete(emptyRoot, recursive: true);
                }
            }
        }

        /// <summary>
        /// What: in an assembly whose PDB an IL post-processor rewrote and dropped documents from, a
        /// listed file without a snapshot that no sequence point refers to, which the capture could
        /// not name from that PDB, reports that no compile gives it a baseline.
        /// </summary>
        [Test]
        public void DescribeSnapshotMiss_ListedBodylessFileWithoutASnapshotInAPdbThatDroppedDocuments_ReportsNoDocumentInPdb()
        {
            HotReloadSnapshotMissReason reason = DescribeMissInARewrittenTestAssembly(
                BodylessFixtureProjectRelativePath,
                withNewSourceEvidence: false);

            Assert.That(reason, Is.EqualTo(HotReloadSnapshotMissReason.NoDocumentInPdb));
        }

        /// <summary>
        /// What: in an assembly whose PDB dropped documents, a listed file with method bodies and no
        /// snapshot still reports the missing snapshot a compile will write.
        /// </summary>
        [Test]
        public void DescribeSnapshotMiss_ListedFileWithBodiesWithoutASnapshotInAPdbThatDroppedDocuments_ReportsNoSnapshotFile()
        {
            HotReloadSnapshotMissReason reason = DescribeMissInARewrittenTestAssembly(
                FixtureProjectRelativePath,
                withNewSourceEvidence: false);

            Assert.That(reason, Is.EqualTo(HotReloadSnapshotMissReason.NoSnapshotFile));
        }

        /// <summary>
        /// What: a file the compilation assemblies do not list yet, placed in the assembly by new
        /// source evidence, reports the missing snapshot a compile will write even in an assembly
        /// whose PDB dropped documents, whether or not it has method bodies.
        /// </summary>
        [TestCase(BodylessFixtureProjectRelativePath)]
        [TestCase("Assets/Tests/Editor/HotReload/HotReloadAddedSinceTheCompile.cs")]
        public void DescribeSnapshotMiss_FileWithNewSourceEvidenceInAPdbThatDroppedDocuments_ReportsNoSnapshotFile(
            string projectRelativePath)
        {
            HotReloadSnapshotMissReason reason = DescribeMissInARewrittenTestAssembly(
                projectRelativePath,
                withNewSourceEvidence: true);

            Assert.That(reason, Is.EqualTo(HotReloadSnapshotMissReason.NoSnapshotFile));
        }

        // Asks why a file has no snapshot in a copy of this test assembly whose PDB a Cecil round
        // trip rewrote and dropped documents from, under a root with no snapshot tree.
        private static HotReloadSnapshotMissReason DescribeMissInARewrittenTestAssembly(
            string projectRelativePath,
            bool withNewSourceEvidence)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dllPath = CecilPdbRewrite.RewriteIntoNewDirectoryLosingDocuments(projectRoot, TestAssemblyName);
            string rewriteRoot = CecilPdbRewrite.RootOf(dllPath);
            try
            {
                return HotReloadSourceBaseline.DescribeSnapshotMissAt(
                    rewriteRoot,
                    projectRelativePath,
                    dllPath,
                    new HotReloadPdbDocumentIndex(Path.Combine(rewriteRoot, "PdbDocuments")),
                    withNewSourceEvidence ? NewSourceEvidence(projectRelativePath, dllPath) : null);
            }
            finally
            {
                Directory.Delete(rewriteRoot, recursive: true);
            }
        }

        /// <summary>
        /// What: a PDB of another build beside the dll is rejected the same way for a listed file
        /// without a snapshot as for one with a snapshot.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void DescribeSnapshotMiss_PdbOfAnotherBuild_ThrowsWithOrWithoutASnapshot(bool withSnapshot)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string realDllPath = TestAssemblyDllPath(projectRoot);
            string fakeRoot = Path.Combine(Path.GetTempPath(), "uloop-hot-reload-snapshot-other-build-" + Guid.NewGuid().ToString("N"));
            string dllPath = TestAssemblyDllPath(fakeRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(dllPath));
            File.Copy(realDllPath, dllPath);
            File.Copy(
                Path.ChangeExtension(typeof(HotReloadSourceBaseline).Assembly.Location, ".pdb"),
                Path.ChangeExtension(dllPath, ".pdb"));
            if (withSnapshot)
            {
                CopyRealSnapshot(projectRoot, fakeRoot, realDllPath, FixtureProjectRelativePath);
            }

            HotReloadPdbDocumentIndex index = new HotReloadPdbDocumentIndex(Path.Combine(fakeRoot, "PdbDocuments"));
            try
            {
                Assert.Throws<InvalidOperationException>(() => HotReloadSourceBaseline.DescribeSnapshotMissAt(
                    fakeRoot,
                    FixtureProjectRelativePath,
                    dllPath,
                    index,
                    null));
            }
            finally
            {
                HotReloadLongPathDirectory.DeleteIfExists(fakeRoot);
            }
        }

        /// <summary>
        /// What: snapshot bytes that fail the PDB checksum report a hash mismatch.
        /// </summary>
        [Test]
        public void DescribeSnapshotMiss_WhenSnapshotBytesTampered_ReportsHashMismatch()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dllPath = TestAssemblyDllPath(projectRoot);
            string fakeRoot = WriteTamperedSnapshotTree(projectRoot, dllPath);

            try
            {
                HotReloadSnapshotMissReason reason = HotReloadSourceBaseline.DescribeSnapshotMissAt(
                    fakeRoot,
                    FixtureProjectRelativePath,
                    dllPath,
                    HotReloadPdbDocumentIndex.Shared,
                    null);
                Assert.That(reason, Is.EqualTo(HotReloadSnapshotMissReason.HashMismatch));
            }
            finally
            {
                HotReloadLongPathDirectory.DeleteIfExists(fakeRoot);
            }
        }

        /// <summary>
        /// What: a verified snapshot is not a miss.
        /// </summary>
        [Test]
        public void DescribeSnapshotMiss_ForAVerifiedSnapshot_ReportsNone()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

            HotReloadSnapshotMissReason reason = HotReloadSourceBaseline.DescribeSnapshotMissAt(
                projectRoot,
                FixtureProjectRelativePath,
                TestAssemblyDllPath(projectRoot),
                HotReloadPdbDocumentIndex.Shared,
                null);

            Assert.That(reason, Is.EqualTo(HotReloadSnapshotMissReason.None));
        }

        /// <summary>
        /// What: loading the verified snapshots of two files of one assembly reads its dll and PDB once.
        /// </summary>
        [Test]
        public void LoadVerifiedSnapshotSourceAt_TwoFilesOfOneAssembly_ReadsThePdbOnce()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string persistenceDirectory = Path.Combine(Path.GetTempPath(), "uloop-pdb-documents-" + Guid.NewGuid().ToString("N"));
            HotReloadPdbDocumentIndex index = new HotReloadPdbDocumentIndex(persistenceDirectory);
            try
            {
                string first = HotReloadSourceBaseline.LoadVerifiedSnapshotSourceAt(
                    projectRoot,
                    FixtureProjectRelativePath,
                    TestAssemblyDllPath(projectRoot),
                    index);
                string second = HotReloadSourceBaseline.LoadVerifiedSnapshotSourceAt(
                    projectRoot,
                    CoreFixtureProjectRelativePath,
                    TestAssemblyDllPath(projectRoot),
                    index);

                Assert.That(first, Is.Not.Null);
                Assert.That(second, Is.Not.Null);
                Assert.That(index.LoadCount, Is.EqualTo(1));
            }
            finally
            {
                if (Directory.Exists(persistenceDirectory))
                {
                    Directory.Delete(persistenceDirectory, recursive: true);
                }
            }
        }

        /// <summary>
        /// What: asking why a load found no document reuses the list that load read, so the PDB is read once.
        /// </summary>
        [Test]
        public void DescribeSnapshotMissAt_AfterALoadThatFoundNoDocument_DoesNotReadThePdbAgain()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string persistenceDirectory = Path.Combine(Path.GetTempPath(), "uloop-pdb-documents-" + Guid.NewGuid().ToString("N"));
            HotReloadPdbDocumentIndex index = new HotReloadPdbDocumentIndex(persistenceDirectory);
            try
            {
                string loaded = HotReloadSourceBaseline.LoadVerifiedSnapshotSourceAt(
                    projectRoot,
                    BodylessFixtureProjectRelativePath,
                    TestAssemblyDllPath(projectRoot),
                    index);
                HotReloadSnapshotMissReason reason = HotReloadSourceBaseline.DescribeSnapshotMissAt(
                    projectRoot,
                    BodylessFixtureProjectRelativePath,
                    TestAssemblyDllPath(projectRoot),
                    index,
                    null);

                Assert.That(loaded, Is.Null);
                Assert.That(reason, Is.EqualTo(HotReloadSnapshotMissReason.NoDocumentInPdb));
                Assert.That(index.LoadCount, Is.EqualTo(1));
            }
            finally
            {
                if (Directory.Exists(persistenceDirectory))
                {
                    Directory.Delete(persistenceDirectory, recursive: true);
                }
            }
        }

        private static string TestAssemblyDllPath(string projectRoot)
        {
            return Path.Combine(
                projectRoot,
                HotReloadConstants.ScriptAssembliesRelativeDirectory,
                TestAssemblyName + HotReloadConstants.CompiledAssemblyExtension);
        }

        // Evidence of the kind a run carries for a file Unity's compilation assemblies do not list.
        private static HotReloadNewSourceMembershipEvidence NewSourceEvidence(string projectRelativePath, string dllPath)
        {
            return new HotReloadNewSourceMembershipEvidence(
                projectRelativePath,
                TestAssemblyName,
                dllPath,
                HotReloadAssemblyMvid.Read(dllPath),
                "Assets/Tests/Editor/HotReload/UnityCLILoop.Tests.Editor.HotReload.asmdef",
                Array.Empty<HotReloadNewSourceMembershipBoundary>());
        }

        // No source is written at or after the end of time, so the capture never reads a compiled assembly.
        private static HotReloadSnapshotSourceCheck SuspectsNothing(string root)
        {
            return new HotReloadSnapshotSourceCheck(
                DateTime.MaxValue.Ticks,
                "unused.dll",
                "unused.pdb",
                "unused",
                new HotReloadPdbDocumentIndex(Path.Combine(root, "PdbDocuments")),
                Array.Empty<HotReloadSnapshotPackageRoot>(),
                StringComparison.Ordinal);
        }

        // Copies the real snapshot of the file, unchanged, under another root for the same assembly build.
        private static void CopyRealSnapshot(string projectRoot, string targetRoot, string dllPath, string projectRelativePath)
        {
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            string realSnapshotPath = HotReloadSourceSnapshotLayout.SourcePath(
                HotReloadSourceSnapshotLayout.AssemblyDirectory(projectRoot, TestAssemblyName, mvid),
                projectRelativePath);
            Assert.That(File.Exists(realSnapshotPath), Is.True, "Precondition: the real snapshot must exist.");

            string targetPath = HotReloadSourceSnapshotLayout.SourcePath(
                HotReloadSourceSnapshotLayout.AssemblyDirectory(targetRoot, TestAssemblyName, mvid),
                projectRelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
            File.Copy(realSnapshotPath, targetPath);
        }

        // Copies the fixture's real snapshot under a temporary root with its first byte flipped.
        private static string WriteTamperedSnapshotTree(string projectRoot, string dllPath)
        {
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            string realSnapshotPath = HotReloadSourceSnapshotLayout.SourcePath(
                HotReloadSourceSnapshotLayout.AssemblyDirectory(projectRoot, TestAssemblyName, mvid),
                FixtureProjectRelativePath);
            Assert.That(File.Exists(realSnapshotPath), Is.True, "Precondition: the real snapshot must exist.");

            string fakeRoot = Path.Combine(Path.GetTempPath(), "uloop-hot-reload-snapshot-miss-" + Guid.NewGuid().ToString("N"));
            string fakeSnapshotDir = HotReloadSourceSnapshotLayout.AssemblyDirectory(fakeRoot, TestAssemblyName, mvid);
            Directory.CreateDirectory(fakeSnapshotDir);
            byte[] tampered = File.ReadAllBytes(realSnapshotPath);
            tampered[0] = (byte)(tampered[0] ^ 0xFF);
            File.WriteAllBytes(HotReloadSourceSnapshotLayout.SourcePath(fakeSnapshotDir, FixtureProjectRelativePath), tampered);
            return fakeRoot;
        }

        /// <summary>
        /// What: path matching tolerates separator differences and absolute-vs-relative document URLs, and on Windows ignores case.
        /// </summary>
        [Test]
        public void PathsReferToSameFile_MatchesRelativeAbsoluteAndSeparatorVariants()
        {
            const string relativePath = "Assets/Tests/Editor/HotReload/HotReloadE2EFixtures.cs";

            Assert.That(
                HotReloadSourcePathNormalizer.PathsReferToSameFile(relativePath, relativePath),
                Is.True);
            Assert.That(
                HotReloadSourcePathNormalizer.PathsReferToSameFile(
                    relativePath.Replace('/', '\\'),
                    relativePath),
                Is.True);
            Assert.That(
                HotReloadSourcePathNormalizer.PathsReferToSameFile(
                    "/Users/example/project/" + relativePath,
                    relativePath),
                Is.True);
            Assert.That(
                HotReloadSourcePathNormalizer.PathsReferToSameFile(
                    "C:/proj/" + relativePath.Replace('/', '\\'),
                    relativePath),
                Is.True);
            Assert.That(
                HotReloadSourcePathNormalizer.PathsReferToSameFile(
                    "Assets/Other/File.cs",
                    relativePath),
                Is.False);

            if (Path.DirectorySeparatorChar == '\\')
            {
                Assert.That(
                    HotReloadSourcePathNormalizer.PathsReferToSameFile(
                        relativePath.ToUpperInvariant(),
                        relativePath),
                    Is.True);
            }
        }

        /// <summary>
        /// What: on Windows, snapshot filename hashing lowercases the project-relative path so case-only path differences resolve to the same baseline file.
        /// </summary>
        [Test]
        public void SourceFileName_OnWindows_IgnoresCase()
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Assert.Pass("Case folding applies only on Windows path separators.");
                return;
            }

            Assert.That(
                HotReloadSourceSnapshotLayout.SourceFileName("Assets/Foo.cs"),
                Is.EqualTo(HotReloadSourceSnapshotLayout.SourceFileName("assets/foo.cs")));
        }

        /// <summary>
        /// What: on Windows, an extended-length source created beyond legacy MAX_PATH is captured byte-exactly from its unprefixed project-relative path.
        /// </summary>
        [Test]
        public void CaptureAtomically_LongWindowsSource_CapturesByteExactSnapshot()
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Assert.Pass("Windows extended-length path handling applies only on Windows.");
                return;
            }

            string root = Path.Combine(
                Path.GetTempPath(),
                "uloop-hot-reload-long-path-" + Guid.NewGuid().ToString("N"));
            string sourceRelativePath = Path.Combine(
                "Sources",
                new string('a', 80),
                new string('b', 80),
                new string('c', 80),
                "LongPath.cs");
            string absoluteSourcePath = Path.Combine(root, sourceRelativePath);
            string fileSystemSourcePath = HotReloadFileSystemPath.GetFileSystemPath(absoluteSourcePath);
            string snapshotDirectory = Path.Combine(root, "snapshot");
            const string sourceText = "internal static class LongPathFixture { }\n";

            try
            {
                Assert.That(absoluteSourcePath.Length, Is.GreaterThan(260));
                Directory.CreateDirectory(Path.GetDirectoryName(fileSystemSourcePath));
                File.WriteAllText(
                    fileSystemSourcePath,
                    sourceText,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                HotReloadSourceSnapshotCopier.CaptureAtomically(
                    root,
                    snapshotDirectory,
                    new[] { sourceRelativePath },
                    "LongPathAssembly",
                    SuspectsNothing(root),
                    new HotReloadSnapshotCaptureStats());

                string normalizedRelativePath = sourceRelativePath.Replace('\\', '/');
                string snapshotPath = Path.Combine(
                    snapshotDirectory,
                    HotReloadSourceSnapshotLayout.SourceFileName(normalizedRelativePath));
                Assert.That(File.Exists(snapshotPath), Is.True);
                Assert.That(
                    File.ReadAllBytes(snapshotPath).SequenceEqual(File.ReadAllBytes(fileSystemSourcePath)),
                    Is.True);
            }
            finally
            {
                string extendedRoot = @"\\?\" + Path.GetFullPath(root);
                if (Directory.Exists(extendedRoot))
                {
                    Directory.Delete(extendedRoot, recursive: true);
                }
            }
        }

        /// <summary>
        /// What: an unreadable source is skipped with one warning while readable siblings still complete the atomic snapshot.
        /// </summary>
        [Test]
        public void CaptureAtomically_OneLockedSource_CompletesWithReadableSnapshots()
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                // FileShare.None enforcement is only guaranteed by the Windows IO stack; POSIX
                // Mono may allow the second open, which would leave the expected warning unmet.
                Assert.Pass("Sharing-violation-driven skip can only be provoked reliably on Windows.");
                return;
            }

            string root = Path.Combine(
                Path.GetTempPath(),
                "uloop-hot-reload-snapshot-skip-" + Guid.NewGuid().ToString("N"));
            string sourceDirectory = Path.Combine(root, "Sources");
            string snapshotDirectory = Path.Combine(root, "snapshot");
            string[] sourceRelativePaths =
            {
                "Sources/First.cs",
                "Sources/Locked.cs",
                "Sources/Last.cs"
            };
            UTF8Encoding encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            Directory.CreateDirectory(sourceDirectory);
            foreach (string sourceRelativePath in sourceRelativePaths)
            {
                File.WriteAllText(
                    Path.Combine(root, sourceRelativePath.Replace('/', Path.DirectorySeparatorChar)),
                    "internal static class Fixture { }\n",
                    encoding);
            }

            try
            {
                string lockedSourcePath = Path.Combine(root, "Sources", "Locked.cs");
                using (new FileStream(
                           lockedSourcePath,
                           FileMode.Open,
                           FileAccess.Read,
                           FileShare.None))
                {
                    LogAssert.Expect(
                        LogType.Warning,
                        "[UnityCliLoop] Skipped 1 unreadable source(s) while snapshotting " +
                        "LockedSourceAssembly: Sources/Locked.cs");
                    HotReloadSourceSnapshotCopier.CaptureAtomically(
                        root,
                        snapshotDirectory,
                        sourceRelativePaths,
                        "LockedSourceAssembly",
                        SuspectsNothing(root),
                        new HotReloadSnapshotCaptureStats());
                }

                Assert.That(Directory.Exists(snapshotDirectory), Is.True);
                Assert.That(
                    File.Exists(Path.Combine(
                        snapshotDirectory,
                        HotReloadSourceSnapshotLayout.SourceFileName("Sources/First.cs"))),
                    Is.True);
                Assert.That(
                    File.Exists(Path.Combine(
                        snapshotDirectory,
                        HotReloadSourceSnapshotLayout.SourceFileName("Sources/Locked.cs"))),
                    Is.False);
                Assert.That(
                    File.Exists(Path.Combine(
                        snapshotDirectory,
                        HotReloadSourceSnapshotLayout.SourceFileName("Sources/Last.cs"))),
                    Is.True);
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, recursive: true);
                }
            }
        }

        /// <summary>
        /// What: immutable registry package sources are skipped while Assets and embedded package sources are captured.
        /// </summary>
        [Test]
        public void ShouldSkipImmutablePackageSources_SkipsRegistryKeepsAssetsAndEmbedded()
        {
            Assert.That(
                HotReloadSourceSnapshotter.ShouldSkipImmutablePackageSources(
                    new[] { FixtureProjectRelativePath }),
                Is.False,
                "Assets scripts must be captured.");

            string embeddedSourcePath = FindSourceFileForAssembly("UnityCLILoop.FirstPartyTools.HotReload.Editor");
            Assert.That(
                HotReloadSourceSnapshotter.ShouldSkipImmutablePackageSources(new[] { embeddedSourcePath }),
                Is.False,
                "Embedded package scripts must be captured.");

            string registrySourcePath = FindSourceFileForAssembly("Unity.InputSystem");
            Assert.That(
                HotReloadSourceSnapshotter.ShouldSkipImmutablePackageSources(new[] { registrySourcePath }),
                Is.True,
                "Registry package scripts must be skipped.");
        }

        private static string FindSourceFileForAssembly(string assemblyName)
        {
            foreach (UnityCompilationAssembly assembly in CompilationPipeline.GetAssemblies())
            {
                if (assembly.name != assemblyName)
                {
                    continue;
                }

                Assert.That(assembly.sourceFiles, Is.Not.Null.And.Not.Empty);
                return assembly.sourceFiles[0];
            }

            Assert.Fail("CompilationPipeline assembly not found: " + assemblyName);
            return null;
        }

        private static Document FindDocumentForProjectRelativePath(
            string dllPath,
            string pdbPath,
            string projectRelativePath)
        {
            using FileStream dllStream = File.Open(dllPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using FileStream pdbStream = File.Open(pdbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

            ReaderParameters readerParameters = new ReaderParameters
            {
                InMemory = true,
                ReadSymbols = true,
                SymbolReaderProvider = new PortablePdbReaderProvider(),
                SymbolStream = pdbStream
            };

            using AssemblyDefinition assemblyDefinition = AssemblyDefinition.ReadAssembly(dllStream, readerParameters);
            HashSet<Document> seenDocuments = new HashSet<Document>();

            foreach (TypeDefinition type in assemblyDefinition.MainModule.GetTypes())
            {
                foreach (MethodDefinition method in type.Methods)
                {
                    if (!method.HasBody)
                    {
                        continue;
                    }

                    MethodDebugInformation debugInformation = method.DebugInformation;
                    if (debugInformation == null || !debugInformation.HasSequencePoints)
                    {
                        continue;
                    }

                    foreach (SequencePoint sequencePoint in debugInformation.SequencePoints)
                    {
                        if (sequencePoint.IsHidden || sequencePoint.Document == null)
                        {
                            continue;
                        }

                        Document document = sequencePoint.Document;
                        if (!seenDocuments.Add(document))
                        {
                            continue;
                        }

                        if (PathsReferToSameFile(document.Url, projectRelativePath))
                        {
                            return document;
                        }
                    }
                }
            }

            return null;
        }

        // Same semantics as SourcePausePointPathNormalizer.PathsReferToSameFile; kept local so this
        // gate test does not depend on HotReload production helpers that land in later commits.
        private static bool PathsReferToSameFile(string documentUrl, string projectRelativePath)
        {
            string normalizedDocumentUrl = documentUrl.Replace('\\', '/');
            string normalizedRelativePath = projectRelativePath.Replace('\\', '/');
            StringComparison comparison = Path.DirectorySeparatorChar == '\\'
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            if (string.Equals(normalizedDocumentUrl, normalizedRelativePath, comparison))
            {
                return true;
            }

            return normalizedDocumentUrl.EndsWith("/" + normalizedRelativePath, comparison);
        }

        private static byte[] ComputeDocumentHash(DocumentHashAlgorithm algorithm, byte[] sourceBytes)
        {
            switch (algorithm)
            {
                case DocumentHashAlgorithm.SHA1:
                    using (SHA1 sha1 = SHA1.Create())
                    {
                        return sha1.ComputeHash(sourceBytes);
                    }
                case DocumentHashAlgorithm.SHA256:
                    using (SHA256 sha256 = SHA256.Create())
                    {
                        return sha256.ComputeHash(sourceBytes);
                    }
                default:
                    Assert.Fail("Unsupported Document.HashAlgorithm: " + algorithm);
                    return null;
            }
        }
    }
}
