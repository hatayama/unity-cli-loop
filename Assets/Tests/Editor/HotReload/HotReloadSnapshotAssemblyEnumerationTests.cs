using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

using NUnit.Framework;

using UnityEditor.Compilation;

using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

using UnityCompilationAssembly = UnityEditor.Compilation.Assembly;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// EditMode coverage for the per-assembly decisions of snapshot capture and changed-file aggregation, run
    /// against compilation assemblies planted in a per-test temporary project root.
    /// </summary>
    public sealed class HotReloadSnapshotAssemblyEnumerationTests
    {
        private const string SourceRelativePath = "Assets/Fixture.cs";
        private static readonly DateTime CompileStartUtc = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private static readonly DateTime WriteTimeBeforeTheCompile = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // What this version ends a stamp with.
        private const string StampEnd = ",2";

        private string _projectRoot;
        private string _snapshotRoot;

        [SetUp]
        public void SetUp()
        {
            _projectRoot = Path.Combine(Path.GetTempPath(), "uloop-test-" + Guid.NewGuid().ToString("N"));
            _snapshotRoot = HotReloadSourceSnapshotLayout.Root(_projectRoot);
            Directory.CreateDirectory(Path.Combine(_projectRoot, "Assets"));
            Directory.CreateDirectory(Path.Combine(_projectRoot, HotReloadConstants.ScriptAssembliesRelativeDirectory));
            Directory.CreateDirectory(_snapshotRoot);
            string fixturePath = Path.Combine(_projectRoot, "Assets", "Fixture.cs");
            File.WriteAllText(fixturePath, "class Fixture {}\n");
            // A source the compile read is older than the compiled assembly; keeping it so leaves it
            // out of the capture's PDB check.
            File.SetLastWriteTimeUtc(fixturePath, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_projectRoot))
            {
                Directory.Delete(_projectRoot, true);
            }
        }

        /// <summary>
        /// Verifies a first capture copies the sources under the MVID-named directory, removes an older MVID's
        /// snapshot of the same assembly, and writes the stamp.
        /// </summary>
        [Test]
        public void CaptureAssemblies_WithoutStamp_CapturesSourcesRemovesStaleSnapshotAndWritesStamp()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            string staleDirectory = Path.Combine(_snapshotRoot, "Fixture-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staleDirectory);

            Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(SourceRelativePath));

            Assert.That(File.Exists(SnapshotSourcePath("Fixture", mvid)), Is.True);
            Assert.That(Directory.Exists(staleDirectory), Is.False);
            Assert.That(File.ReadAllText(StampPath("Fixture")), Is.EqualTo(ExpectedStamp(dllPath, mvid)));
        }

        /// <summary>
        /// Verifies a stamp matching the compiled assembly's mtime and length skips the capture entirely.
        /// </summary>
        [Test]
        public void CaptureAssemblies_WhenStampMatches_SkipsCapture()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            string stamp = ExpectedStamp(dllPath, mvid);
            File.WriteAllText(StampPath("Fixture"), stamp);

            Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(SourceRelativePath));

            Assert.That(Directory.Exists(Path.Combine(_snapshotRoot, "Fixture-" + mvid)), Is.False);
            Assert.That(File.ReadAllText(StampPath("Fixture")), Is.EqualTo(stamp));
        }

        /// <summary>
        /// Verifies a snapshot of the current MVID with a copy of every source is kept as is, older
        /// snapshots are left alone, and only the stamp is rewritten.
        /// </summary>
        [Test]
        public void CaptureAssemblies_WhenTheSnapshotIsComplete_KeepsSnapshotsAndWritesStamp()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            Directory.CreateDirectory(HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, "Fixture", mvid));
            File.WriteAllText(SnapshotSourcePath("Fixture", mvid), "the copy");
            string staleDirectory = Path.Combine(_snapshotRoot, "Fixture-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staleDirectory);

            HotReloadSnapshotCaptureStats stats =
                Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(SourceRelativePath));

            Assert.That(stats.AssembliesCaptured, Is.EqualTo(0));
            Assert.That(File.ReadAllText(SnapshotSourcePath("Fixture", mvid)), Is.EqualTo("the copy"));
            Assert.That(Directory.Exists(staleDirectory), Is.True);
            Assert.That(File.ReadAllText(StampPath("Fixture")), Is.EqualTo(ExpectedStamp(dllPath, mvid)));
        }

        /// <summary>
        /// Verifies a snapshot that lacks the copy of one source, behind the stamp an earlier version wrote
        /// for it, gets that copy although the assembly has not been compiled since, whether or not the
        /// manifest names the source. The other source has been edited since the compile: its copy, which
        /// alone still holds what was compiled, and its mark stay. An older snapshot goes, as after every
        /// capture, and the next capture does nothing.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void CaptureAssemblies_WhenAnEarlierVersionLeftASourceOut_CopiesOnlyThatOne(bool manifestNamesTheSource)
        {
            const string keptSource = "Assets/Kept.cs";
            const string leftOutSource = "Assets/LeftOut.cs";
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            string directory = HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, "Fixture", mvid);
            Directory.CreateDirectory(directory);
            WriteSourceWrittenBeforeTheCompile(keptSource, "edited since the compile");
            WriteSourceWrittenBeforeTheCompile(leftOutSource, "left out");
            File.WriteAllText(HotReloadSourceSnapshotLayout.SourcePath(directory, keptSource), "compiled");
            string keptName = HotReloadSourceSnapshotLayout.SourceFileName(keptSource);
            string leftOutName = HotReloadSourceSnapshotLayout.SourceFileName(leftOutSource);
            List<string> lines = new List<string> { HotReloadSourceStampManifest.FormatLine(keptName, 8, 1, true) };
            if (manifestNamesTheSource)
            {
                lines.Add(HotReloadSourceStampManifest.FormatLine(leftOutName, 8, 1, false));
            }

            HotReloadSourceStampManifest.Write(directory, lines);
            File.WriteAllText(StampPath("Fixture"), DllStampText(mvid, dllPath, 0).Replace(StampEnd, string.Empty));
            Directory.CreateDirectory(Path.Combine(_snapshotRoot, "Fixture-" + Guid.NewGuid().ToString("N")));

            HotReloadSnapshotCaptureStats first =
                Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(keptSource, leftOutSource));
            HotReloadSnapshotCaptureStats second =
                Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(keptSource, leftOutSource));

            HotReloadSourceStampManifest manifest = HotReloadSourceStampManifest.Load(directory);
            Assert.That(File.ReadAllText(HotReloadSourceSnapshotLayout.SourcePath(directory, keptSource)), Is.EqualTo("compiled"));
            Assert.That(manifest.IsEditedAfterCompile(keptName), Is.True, "the mark of the kept copy");
            Assert.That(
                File.ReadAllText(HotReloadSourceSnapshotLayout.SourcePath(directory, leftOutSource)),
                Is.EqualTo("left out"));
            Assert.That(manifest.TryGetStamp(leftOutName, out long length, out long writeTime), Is.True);
            Assert.That(length, Is.EqualTo("left out".Length));
            Assert.That(
                writeTime,
                Is.EqualTo(WriteTimeBeforeTheCompile.Ticks),
                "the write time of the source, not of an earlier line");
            Assert.That(manifest.IsEditedAfterCompile(leftOutName), Is.False);
            Assert.That(manifest.Count, Is.EqualTo(2));
            // Why by name: the test and the capture can spell the same directory differently on Windows.
            Assert.That(
                Array.ConvertAll(Directory.GetDirectories(_snapshotRoot), Path.GetFileName),
                Is.EqualTo(new[] { "Fixture-" + mvid }));
            Assert.That(first.FilesCopied, Is.EqualTo(1));
            Assert.That(first.AssembliesCaptured, Is.EqualTo(1));
            Assert.That(second.AssembliesCaptured, Is.EqualTo(0));
            Assert.That(second.AssembliesUnchanged, Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies what the capture before knew is kept when a missing copy is added: the mark of a source
        /// whose line was already written when that capture was interrupted, although its write time alone
        /// would not have it checked, and the mark of a copy whose source the PDB no longer lists. What the
        /// interrupted capture left in its temporary directory is not taken over.
        /// </summary>
        [Test]
        public void CaptureAssemblies_WhenAddingACopyWasInterrupted_KeepsEveryMark()
        {
            const string unlistedSource = "Assets/Unlisted.cs";
            const string interruptedSource = "Assets/Interrupted.cs";
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            string directory = HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, "Fixture", mvid);
            string temporaryDirectory = directory + HotReloadSourceSnapshotLayout.IncompleteDirectorySuffix;
            Directory.CreateDirectory(directory);
            Directory.CreateDirectory(temporaryDirectory);
            WriteSourceWrittenBeforeTheCompile(interruptedSource, "edited");
            File.WriteAllText(HotReloadSourceSnapshotLayout.SourcePath(directory, unlistedSource), "copy");
            File.WriteAllText(HotReloadSourceSnapshotLayout.SourcePath(temporaryDirectory, interruptedSource), "older");
            File.WriteAllText(HotReloadSourceSnapshotLayout.SourcePath(temporaryDirectory, unlistedSource), "older");
            string unlistedName = HotReloadSourceSnapshotLayout.SourceFileName(unlistedSource);
            string interruptedName = HotReloadSourceSnapshotLayout.SourceFileName(interruptedSource);
            HotReloadSourceStampManifest.Write(directory, new[]
            {
                HotReloadSourceStampManifest.FormatLine(unlistedName, 4, 1, true),
                HotReloadSourceStampManifest.FormatLine(interruptedName, 5, 1, true)
            });

            Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(interruptedSource));

            HotReloadSourceStampManifest manifest = HotReloadSourceStampManifest.Load(directory);
            Assert.That(manifest.IsEditedAfterCompile(interruptedName), Is.True, "the interrupted source");
            Assert.That(manifest.IsEditedAfterCompile(unlistedName), Is.True, "the source the PDB does not list");
            Assert.That(
                File.ReadAllText(HotReloadSourceSnapshotLayout.SourcePath(directory, interruptedSource)),
                Is.EqualTo("edited"));
            Assert.That(
                File.ReadAllText(HotReloadSourceSnapshotLayout.SourcePath(directory, unlistedSource)),
                Is.EqualTo("copy"));
            Assert.That(Directory.Exists(temporaryDirectory), Is.False);
        }

        /// <summary>
        /// Verifies a missing copy is also added to a snapshot without a manifest.
        /// </summary>
        [Test]
        public void CaptureAssemblies_WhenTheSnapshotHasNoManifest_AddsTheMissingCopy()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            string directory = HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, "Fixture", mvid);
            Directory.CreateDirectory(directory);
            WriteSourceWrittenBeforeTheCompile(SourceRelativePath, "left out");

            Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(SourceRelativePath));

            Assert.That(File.ReadAllText(SnapshotSourcePath("Fixture", mvid)), Is.EqualTo("left out"));
            Assert.That(HotReloadSourceStampManifest.Load(directory).Count, Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies a stamp that is malformed, has the form of an earlier version, or records another mtime
        /// or length (older or newer than the DLL's), does not short-circuit the capture: the sources are captured again and the stamp
        /// is rewritten.
        /// </summary>
        [TestCase("{mvid},{mtime}")]
        [TestCase("{mvid},{mtime},{length}")]
        [TestCase("{mvid},{mtime},{length},1")]
        [TestCase(",{mtime},{length},2")]
        [TestCase("{mvid},not-a-number,{length},2")]
        [TestCase("{mvid},{mtime},not-a-number,2")]
        [TestCase("{mvid},{mtime+1},{length},2")]
        [TestCase("{mvid},{mtime},{length+1},2")]
        [TestCase("{mvid},{mtime-1},{length},2")]
        [TestCase("{mvid},{mtime},{length-1},2")]
        public void CaptureAssemblies_WhenStampIsMalformedOrDiffers_CapturesAgain(string stampTemplate)
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            FileInfo dllInfo = new FileInfo(dllPath);
            long mtime = dllInfo.LastWriteTimeUtc.Ticks;
            long length = dllInfo.Length;
            // Why the "+1" / "-1" placeholders go first: replacing "{mtime}" first would break "{mtime+1}" apart.
            string stamp = stampTemplate
                .Replace("{mtime+1}", (mtime + 1).ToString(CultureInfo.InvariantCulture))
                .Replace("{length+1}", (length + 1).ToString(CultureInfo.InvariantCulture))
                .Replace("{mtime-1}", (mtime - 1).ToString(CultureInfo.InvariantCulture))
                .Replace("{length-1}", (length - 1).ToString(CultureInfo.InvariantCulture))
                .Replace("{mvid}", mvid)
                .Replace("{mtime}", mtime.ToString(CultureInfo.InvariantCulture))
                .Replace("{length}", length.ToString(CultureInfo.InvariantCulture));
            File.WriteAllText(StampPath("Fixture"), stamp);

            Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(SourceRelativePath));

            Assert.That(Directory.Exists(HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, "Fixture", mvid)), Is.True);
            Assert.That(File.ReadAllText(StampPath("Fixture")), Is.EqualTo(ExpectedStamp(dllPath, mvid)));
        }

        /// <summary>
        /// Verifies a capture removes only this assembly's older MVID directories and leftover temporary
        /// directories, and leaves a hyphenated sibling assembly's directory and a non-MVID directory alone.
        /// </summary>
        [Test]
        public void CaptureAssemblies_RemovesOnlyThisAssemblysStaleMvidDirectories()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            string orphanTemporary =
                HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, "Fixture", Guid.NewGuid().ToString("N"))
                + HotReloadSourceSnapshotLayout.IncompleteDirectorySuffix;
            string stale = HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, "Fixture", Guid.NewGuid().ToString("N"));
            string sibling = HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, "Fixture-Bar", Guid.NewGuid().ToString("N"));
            string nonMvid = Path.Combine(_snapshotRoot, "Fixture-notamvid");
            Directory.CreateDirectory(orphanTemporary);
            Directory.CreateDirectory(stale);
            Directory.CreateDirectory(sibling);
            Directory.CreateDirectory(nonMvid);

            Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(SourceRelativePath));

            Assert.That(Directory.Exists(orphanTemporary), Is.False);
            Assert.That(Directory.Exists(stale), Is.False);
            Assert.That(Directory.Exists(sibling), Is.True);
            Assert.That(Directory.Exists(nonMvid), Is.True);
            Assert.That(Directory.Exists(HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, "Fixture", mvid)), Is.True);
        }

        /// <summary>
        /// Verifies an assembly whose PDB names no source that maps to an asset path is skipped before
        /// anything is written: no snapshot directory, no stamp and no marker. The planted PDB is this
        /// test assembly's, whose sources live under the real project and so map to nothing here.
        /// </summary>
        [Test]
        public void CaptureAssemblies_WhenAssemblyHasNoSources_WritesNothing()
        {
            string dllPath = PlantCompiledAssembly("NoSources");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);

            Capture(_projectRoot, HotReloadCompileStart.Unknown, HotReloadCaptureAssemblyEnumerator.ReadSources);

            Assert.That(Directory.Exists(HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, "NoSources", mvid)), Is.False);
            Assert.That(File.Exists(StampPath("NoSources")), Is.False);
            Assert.That(File.Exists(MarkerPath("NoSources")), Is.False);
        }

        /// <summary>
        /// Verifies a read-only package's marker that matches the compiled dll skips the assembly
        /// without reading its PDB, and counts it as read-only.
        /// </summary>
        [Test]
        public void CaptureAssemblies_ImmutableMarkerMatchingTheDll_SkipsWithoutReadingThePdb()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            File.WriteAllText(MarkerPath("Fixture"), DllStampText("immutable", dllPath, 0));
            int reads = 0;

            HotReloadSnapshotCaptureStats stats = Capture(
                _projectRoot,
                HotReloadCompileStart.Unknown,
                CountingReads(() => reads++, false));

            Assert.That(reads, Is.EqualTo(0), "PDB reads");
            Assert.That(stats.AssembliesImmutable, Is.EqualTo(1), "immutable");
            Assert.That(File.Exists(StampPath("Fixture")), Is.False);
        }

        /// <summary>
        /// Verifies a stamp that matches the compiled dll skips the assembly without reading its PDB.
        /// </summary>
        [Test]
        public void CaptureAssemblies_UnchangedStamp_SkipsWithoutReadingThePdb()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            File.WriteAllText(StampPath("Fixture"), ExpectedStamp(dllPath, HotReloadAssemblyMvid.Read(dllPath)));
            int reads = 0;

            HotReloadSnapshotCaptureStats stats = Capture(
                _projectRoot,
                HotReloadCompileStart.Unknown,
                CountingReads(() => reads++, false));

            Assert.That(reads, Is.EqualTo(0), "PDB reads");
            Assert.That(stats.AssembliesUnchanged, Is.EqualTo(1), "unchanged");
        }

        /// <summary>
        /// Verifies an assembly whose PDB says it is a read-only package's gets a marker recording its
        /// dll and nothing else: no snapshot directory and no stamp. The next capture of the same dll
        /// does not read the PDB again.
        /// </summary>
        [Test]
        public void CaptureAssemblies_ImmutablePackageAssembly_WritesTheMarkerAndCopiesNothing()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            int reads = 0;

            HotReloadSnapshotCaptureStats first = Capture(
                _projectRoot,
                HotReloadCompileStart.Unknown,
                CountingReads(() => reads++, true));
            HotReloadSnapshotCaptureStats second = Capture(
                _projectRoot,
                HotReloadCompileStart.Unknown,
                CountingReads(() => reads++, true));

            Assert.That(File.ReadAllText(MarkerPath("Fixture")), Is.EqualTo(DllStampText("immutable", dllPath, 0)));
            Assert.That(Directory.GetDirectories(_snapshotRoot, "Fixture-*"), Is.Empty);
            Assert.That(File.Exists(StampPath("Fixture")), Is.False);
            Assert.That(first.AssembliesImmutable, Is.EqualTo(1), "first: immutable");
            Assert.That(second.AssembliesImmutable, Is.EqualTo(1), "second: immutable");
            Assert.That(reads, Is.EqualTo(1), "PDB reads over both captures");
        }

        /// <summary>
        /// Verifies a marker left from an earlier dll, as when a package was made editable and its
        /// assembly rebuilt, does not skip the assembly: its PDB is read and its sources are captured.
        /// </summary>
        [Test]
        public void CaptureAssemblies_StaleImmutableMarker_IsIgnoredWhenTheDllChanged()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            File.WriteAllText(MarkerPath("Fixture"), DllStampText("immutable", dllPath, -1));
            int reads = 0;

            HotReloadSnapshotCaptureStats stats = Capture(
                _projectRoot,
                HotReloadCompileStart.Unknown,
                CountingReads(() => reads++, false));

            Assert.That(reads, Is.EqualTo(1), "PDB reads");
            Assert.That(stats.AssembliesCaptured, Is.EqualTo(1), "captured");
            Assert.That(File.Exists(SnapshotSourcePath("Fixture", mvid)), Is.True);
        }

        /// <summary>
        /// Verifies an assembly whose PDB belongs to another build of its dll, as while a compile
        /// replaces them, is skipped and counted without a stamp, while the assembly after it is captured.
        /// </summary>
        [Test]
        public void CaptureAssemblies_PdbOfAnotherBuild_SkipsThatAssemblyAndCapturesTheRest()
        {
            string otherBuildDll = PlantCompiledAssembly("Another");
            string otherAssemblyPdb = Path.ChangeExtension(typeof(HotReloadSourceSnapshotter).Assembly.Location, ".pdb");
            File.Copy(otherAssemblyPdb, Path.ChangeExtension(otherBuildDll, ".pdb"), true);
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);

            // Why the real document table is read before the sources are named: it is what checks
            // that the PDB belongs to the dll.
            HotReloadSnapshotCaptureStats stats = Capture(
                _projectRoot,
                HotReloadCompileStart.Unknown,
                (candidate, inputs) =>
                {
                    HotReloadPdbDocumentTable.Read(candidate.DllPath, candidate.PdbPath, out int? _);
                    return new HotReloadCaptureAssembly(candidate.Name, new[] { SourceRelativePath }, false, hasEverySource: true, sourcesFromCompilerOutput: false);
                });

            Assert.That(stats.AssembliesSkippedPdbMismatch, Is.EqualTo(1), "skipped for another build's PDB");
            Assert.That(File.Exists(StampPath("Another")), Is.False);
            Assert.That(Directory.GetDirectories(_snapshotRoot, "Another-*"), Is.Empty);
            Assert.That(File.Exists(SnapshotSourcePath("Fixture", mvid)), Is.True);
            Assert.That(File.Exists(StampPath("Fixture")), Is.True);
        }

        /// <summary>
        /// Verifies an assembly whose PDB is missing is skipped without a warning: no snapshot directory and no stamp.
        /// </summary>
        [Test]
        public void CaptureAssemblies_WhenThePdbIsMissing_WritesNothingAndDoesNotWarn()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            File.Delete(Path.ChangeExtension(dllPath, ".pdb"));

            Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(SourceRelativePath));

            Assert.That(Directory.GetDirectories(_snapshotRoot, "Fixture-*"), Is.Empty);
            Assert.That(File.Exists(StampPath("Fixture")), Is.False);
            LogAssert.NoUnexpectedReceived();
        }

        /// <summary>
        /// Verifies a matching stamp returns before the compiled assembly is opened: a DLL whose bytes are no
        /// longer an assembly, behind a stamp that matches its current mtime and length, is neither read
        /// (no warning) nor captured.
        /// </summary>
        [Test]
        public void CaptureAssemblies_WhenStampMatches_DoesNotOpenTheCompiledAssembly()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            File.WriteAllBytes(dllPath, new byte[16]);
            // Why the stamp is taken after the overwrite: it must match the bytes now on disk.
            string stamp = ExpectedStamp(dllPath, mvid);
            File.WriteAllText(StampPath("Fixture"), stamp);

            Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(SourceRelativePath));

            Assert.That(Directory.Exists(HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, "Fixture", mvid)), Is.False);
            Assert.That(File.ReadAllText(StampPath("Fixture")), Is.EqualTo(stamp));
            LogAssert.NoUnexpectedReceived();
        }

        /// <summary>
        /// Verifies an assembly whose compiled image cannot be read is reported as a warning and does not stop
        /// the capture of the assemblies after it.
        /// </summary>
        [Test]
        public void CaptureAssemblies_WhenOneAssemblyCannotBeRead_WarnsAndCapturesTheRest()
        {
            string brokenDllPath = Path.Combine(
                _projectRoot,
                HotReloadConstants.ScriptAssembliesRelativeDirectory,
                "Broken" + HotReloadConstants.CompiledAssemblyExtension);
            File.WriteAllText(brokenDllPath, "not an assembly");
            File.WriteAllText(Path.ChangeExtension(brokenDllPath, ".pdb"), "not a pdb");
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            LogAssert.Expect(LogType.Warning, new Regex("Snapshot capture failed for assembly Broken"));

            Capture(_projectRoot, HotReloadCompileStart.Unknown, ReadsSources(SourceRelativePath));

            Assert.That(File.Exists(StampPath("Broken")), Is.False);
            Assert.That(File.Exists(SnapshotSourcePath("Fixture", mvid)), Is.True);
            Assert.That(File.Exists(StampPath("Fixture")), Is.True);
        }

        /// <summary>
        /// Verifies only assemblies with sources and an adjacent compiled DLL and PDB become snapshot candidates,
        /// each named by its current MVID.
        /// </summary>
        [Test]
        public void CollectSnapshotAssemblies_KeepsOnlyAssembliesWithSourcesAndCompiledOutput()
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            string mvid = HotReloadAssemblyMvid.Read(dllPath);
            PlantCompiledAssembly("NoSources");
            File.Delete(Path.ChangeExtension(PlantCompiledAssembly("NoPdb"), ".pdb"));

            List<HotReloadSnapshotAssembly> result = HotReloadChangedFileAggregator.CollectSnapshotAssemblies(
                _projectRoot,
                new[]
                {
                    CreateAssemblyWithSources("NoSources", Array.Empty<string>()),
                    CreateAssembly("NotCompiled"),
                    CreateAssembly("NoPdb"),
                    CreateAssembly("Fixture")
                });

            Assert.That(result.Count, Is.EqualTo(1));
            Assert.That(result[0].SnapshotDirectoryName, Is.EqualTo("Fixture-" + mvid));
            Assert.That(result[0].SourceFiles, Is.EqualTo(new[] { SourceRelativePath }));
        }

        /// <summary>
        /// Verifies a Virtual Player's capture reads the main project's compiled assembly and writes
        /// the snapshot under the player's own root, leaving no hot reload state under the main project.
        /// </summary>
        [Test]
        public void CaptureAssemblies_ForVirtualPlayerRoot_ReadsTheMainProjectsDllAndSnapshotsUnderThePlayer()
        {
            string mainRoot = Path.Combine(Path.GetTempPath(), "uloop-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                string scriptAssembliesDirectory = Path.Combine(mainRoot, "Library", "ScriptAssemblies");
                Directory.CreateDirectory(scriptAssembliesDirectory);
                string sourceDllPath = typeof(HotReloadSnapshotAssemblyEnumerationTests).Assembly.Location;
                string dllPath = Path.Combine(scriptAssembliesDirectory, "Fixture" + HotReloadConstants.CompiledAssemblyExtension);
                File.Copy(sourceDllPath, dllPath);
                File.Copy(Path.ChangeExtension(sourceDllPath, ".pdb"), Path.ChangeExtension(dllPath, ".pdb"));
                string playerRoot = Path.Combine(mainRoot, "Library", "VP", "mppm1");
                Directory.CreateDirectory(Path.Combine(playerRoot, "Assets"));
                string playerFixturePath = Path.Combine(playerRoot, "Assets", "Fixture.cs");
                File.WriteAllText(playerFixturePath, "class Fixture {}\n");
                // A source the compile read is older than the compiled assembly; keeping it so leaves
                // it out of the capture's PDB check.
                File.SetLastWriteTimeUtc(playerFixturePath, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
                string mvid = HotReloadAssemblyMvid.Read(dllPath);

                Capture(playerRoot, HotReloadCompileStart.Unknown, ReadsSources(SourceRelativePath));

                string playerSnapshotSource = HotReloadSourceSnapshotLayout.SourcePath(
                    HotReloadSourceSnapshotLayout.AssemblyDirectory(playerRoot, "Fixture", mvid),
                    SourceRelativePath);
                Assert.That(File.Exists(playerSnapshotSource), Is.True);
                Assert.That(Directory.Exists(Path.Combine(mainRoot, "Library", "UloopHotReload")), Is.False);
            }
            finally
            {
                if (Directory.Exists(mainRoot))
                {
                    Directory.Delete(mainRoot, true);
                }
            }
        }

        /// <summary>
        /// Verifies that the capture takes the recorded compile start as the start of the PDB check, so
        /// a source saved after the compile started but before the DLL was written is checked and, with
        /// no PDB document to confirm it, marked as edited after the compile. The capture counts that
        /// one file as checked.
        /// </summary>
        [Test]
        public void CaptureAssemblies_ASourceSavedAfterTheCompileStartedButBeforeTheDll_IsMarked()
        {
            string snapshotDirectory = CaptureWithSourceSavedBetweenStartAndDll(
                HotReloadCompileStart.At(CompileStartUtc.Ticks),
                out HotReloadSnapshotCaptureStats stats);

            HotReloadSourceStampManifest manifest = HotReloadSourceStampManifest.Load(snapshotDirectory);
            Assert.That(manifest.IsEditedAfterCompile(SnapshotFileName()), Is.True);
            Assert.That(stats.FilesChecked, Is.EqualTo(1), "files checked");
        }

        /// <summary>
        /// Verifies that without a recorded compile start the same source is not checked, because the
        /// check then starts at the DLL write; the mark in the case above comes from the compile start.
        /// The capture counts no file as checked, though it copied one.
        /// </summary>
        [Test]
        public void CaptureAssemblies_WithoutARecordedStart_LeavesASourceSavedBeforeTheDllUnmarked()
        {
            string snapshotDirectory = CaptureWithSourceSavedBetweenStartAndDll(
                HotReloadCompileStart.Unknown,
                out HotReloadSnapshotCaptureStats stats);

            HotReloadSourceStampManifest manifest = HotReloadSourceStampManifest.Load(snapshotDirectory);
            Assert.That(manifest.IsEditedAfterCompile(SnapshotFileName()), Is.False);
            Assert.That(manifest.TryGetStamp(SnapshotFileName(), out long _, out long _), Is.True);
            Assert.That(stats.FilesCopied, Is.EqualTo(1), "files copied");
            Assert.That(stats.FilesChecked, Is.EqualTo(0), "files checked");
        }

        /// <summary>
        /// Verifies a capture reports how many assemblies it captured or found unchanged and how many
        /// files and bytes it copied: the first capture copies the two sources that exist and skips the
        /// missing one, and a second capture of the same build copies nothing.
        /// </summary>
        [Test]
        public void CaptureAssemblies_ReturnsWhatItCopiedAndWhatItSkipped()
        {
            PlantCompiledAssembly("Fixture");
            WriteSourceWrittenBeforeTheCompile("Assets/Three.cs", "abc");
            WriteSourceWrittenBeforeTheCompile("Assets/Five.cs", "abcde");
            Func<HotReloadCaptureAssemblyCandidate, HotReloadSnapshotCaptureInputs, HotReloadCaptureAssembly> assemblies =
                ReadsSources("Assets/Three.cs", "Assets/Five.cs", "Assets/Missing.cs");

            HotReloadSnapshotCaptureStats first = Capture(_projectRoot, HotReloadCompileStart.Unknown, assemblies);
            HotReloadSnapshotCaptureStats second = Capture(_projectRoot, HotReloadCompileStart.Unknown, assemblies);

            Assert.That(first.Assemblies, Is.EqualTo(1), "first: assemblies");
            Assert.That(first.AssembliesCaptured, Is.EqualTo(1), "first: captured");
            Assert.That(first.AssembliesUnchanged, Is.EqualTo(0), "first: unchanged");
            Assert.That(first.FilesCopied, Is.EqualTo(2), "first: files copied");
            Assert.That(first.BytesCopied, Is.EqualTo(8), "first: bytes copied");
            Assert.That(second.AssembliesCaptured, Is.EqualTo(0), "second: captured");
            Assert.That(second.AssembliesUnchanged, Is.EqualTo(1), "second: unchanged");
            Assert.That(second.FilesCopied, Is.EqualTo(0), "second: files copied");
        }

        // Plants the compiled assembly and orders the write times as compile start < source < DLL.
        // The fixture source has no document in the planted PDB, so a check cannot confirm it.
        // Returns the snapshot directory and hands out what the capture reported.
        private string CaptureWithSourceSavedBetweenStartAndDll(
            HotReloadCompileStart compileStart,
            out HotReloadSnapshotCaptureStats stats)
        {
            string dllPath = PlantCompiledAssembly("Fixture");
            File.SetLastWriteTimeUtc(dllPath, new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(
                Path.Combine(_projectRoot, "Assets", "Fixture.cs"),
                new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            string mvid = HotReloadAssemblyMvid.Read(dllPath);

            stats = Capture(_projectRoot, compileStart, ReadsSources(SourceRelativePath));

            return Path.Combine(_snapshotRoot, "Fixture-" + mvid);
        }

        // Writes the source as ASCII with a write time before the planted compile, so the capture
        // copies it without a PDB check.
        private void WriteSourceWrittenBeforeTheCompile(string projectRelativePath, string text)
        {
            string path = Path.Combine(_projectRoot, projectRelativePath.Replace('/', Path.DirectorySeparatorChar));
            File.WriteAllBytes(path, System.Text.Encoding.ASCII.GetBytes(text));
            File.SetLastWriteTimeUtc(path, WriteTimeBeforeTheCompile);
        }

        private static string SnapshotFileName()
        {
            return HotReloadSourceSnapshotLayout.SourceFileName(SourceRelativePath);
        }

        // Persists the PDB document lists under the temporary root, so a test never writes the
        // Editor's shared index.
        private HotReloadPdbDocumentIndex CreateDocumentIndex()
        {
            return new HotReloadPdbDocumentIndex(Path.Combine(_projectRoot, "PdbDocuments"));
        }

        // Copies this test assembly's own DLL and PDB, so the fixture has a real image for Cecil to read.
        private string PlantCompiledAssembly(string assemblyName)
        {
            string sourceDllPath = typeof(HotReloadSnapshotAssemblyEnumerationTests).Assembly.Location;
            string dllPath = Path.Combine(
                _projectRoot,
                HotReloadConstants.ScriptAssembliesRelativeDirectory,
                assemblyName + HotReloadConstants.CompiledAssemblyExtension);
            File.Copy(sourceDllPath, dllPath);
            File.Copy(Path.ChangeExtension(sourceDllPath, ".pdb"), Path.ChangeExtension(dllPath, ".pdb"));
            return dllPath;
        }

        private static UnityCompilationAssembly CreateAssembly(string assemblyName)
        {
            return CreateAssemblyWithSources(assemblyName, new[] { SourceRelativePath });
        }

        private static UnityCompilationAssembly CreateAssemblyWithSources(string assemblyName, string[] sourceFiles)
        {
            return new UnityCompilationAssembly(
                assemblyName,
                HotReloadConstants.ScriptAssembliesRelativeDirectory + "/" + assemblyName + HotReloadConstants.CompiledAssemblyExtension,
                sourceFiles,
                Array.Empty<string>(),
                Array.Empty<UnityCompilationAssembly>(),
                Array.Empty<string>(),
                AssemblyFlags.EditorAssembly);
        }

        // Captures the compiled assemblies planted under the root, with a PDB source reader the test
        // chooses. No package is registered under a temporary root, so every path reads as editable.
        private HotReloadSnapshotCaptureStats Capture(
            string projectRoot,
            HotReloadCompileStart compileStart,
            Func<HotReloadCaptureAssemblyCandidate, HotReloadSnapshotCaptureInputs, HotReloadCaptureAssembly> readSources)
        {
            HotReloadSnapshotCaptureInputs inputs = new HotReloadSnapshotCaptureInputs(
                projectRoot,
                compileStart,
                Array.Empty<HotReloadSnapshotPackageRoot>(),
                StringComparison.Ordinal);
            return HotReloadSourceSnapshotter.CaptureAssemblies(inputs, CreateDocumentIndex(), readSources, CancellationToken.None);
        }

        // A PDB source reader that names the given sources for every assembly. Why not the real one:
        // the planted PDB is this test assembly's, whose sources live under the real project, so
        // none of them maps to an asset path under a temporary root.
        private static Func<HotReloadCaptureAssemblyCandidate, HotReloadSnapshotCaptureInputs, HotReloadCaptureAssembly> ReadsSources(
            params string[] sources)
        {
            return (candidate, inputs) => new HotReloadCaptureAssembly(candidate.Name, sources, false, hasEverySource: true, sourcesFromCompilerOutput: false);
        }

        // A PDB source reader that counts its calls and names the fixture source, with the read-only
        // classification the test chooses.
        private static Func<HotReloadCaptureAssemblyCandidate, HotReloadSnapshotCaptureInputs, HotReloadCaptureAssembly> CountingReads(
            Action onRead,
            bool isImmutablePackageAssembly)
        {
            return (candidate, inputs) =>
            {
                onRead();
                return new HotReloadCaptureAssembly(candidate.Name, new[] { SourceRelativePath }, isImmutablePackageAssembly, hasEverySource: true, sourcesFromCompilerOutput: false);
            };
        }

        private string MarkerPath(string assemblyName)
        {
            return HotReloadSourceSnapshotLayout.ImmutableMarkerPath(_projectRoot, assemblyName);
        }

        // The stamp form for the dll: the tag, then its write time shifted by the given ticks, then its length.
        private static string DllStampText(string tag, string dllPath, long mtimeOffsetTicks)
        {
            FileInfo dllInfo = new FileInfo(dllPath);
            return tag + "," + (dllInfo.LastWriteTimeUtc.Ticks + mtimeOffsetTicks) + "," + dllInfo.Length + StampEnd;
        }

        private string SnapshotSourcePath(string assemblyName, string mvid)
        {
            return HotReloadSourceSnapshotLayout.SourcePath(
                HotReloadSourceSnapshotLayout.AssemblyDirectory(_projectRoot, assemblyName, mvid),
                SourceRelativePath);
        }

        private string StampPath(string assemblyName)
        {
            return Path.Combine(_snapshotRoot, assemblyName + ".stamp");
        }

        private static string ExpectedStamp(string dllPath, string mvid)
        {
            return DllStampText(mvid, dllPath, 0);
        }
    }
}
