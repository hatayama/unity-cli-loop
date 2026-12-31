using System;
using System.Collections.Generic;
using System.IO;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    // Completes the snapshot of a build that is still the current one: earlier versions could leave
    // sources out of it on Windows, because the paths of their copies were too long.
    internal static partial class HotReloadSourceSnapshotCopier
    {
        /// <summary>
        /// Copies the sources a published snapshot of this same build has no copy of. Returns false when
        /// it has all of them, and then changes nothing.
        /// </summary>
        /// <remarks>
        /// Why the copies it has stay, with their lines: a source may have been edited since the compile,
        /// and then only the copy still holds what was compiled.
        /// </remarks>
        internal static bool CopyMissingSources(
            string projectRoot,
            string assemblySnapshotDirectory,
            IReadOnlyList<string> sourceFiles,
            string assemblyName,
            HotReloadSnapshotSourceCheck check,
            HotReloadSnapshotCaptureStats stats)
        {
            Debug.Assert(stats != null, "stats must not be null.");

            // Why the files and not the manifest: a copy whose source changed while it was read has no line.
            HashSet<string> copyNames = new HashSet<string>(
                Array.ConvertAll(Directory.GetFiles(assemblySnapshotDirectory), Path.GetFileName),
                StringComparer.Ordinal);
            List<string> missingSources = new List<string>();
            foreach (string projectRelativeSourcePath in sourceFiles)
            {
                if (!copyNames.Contains(SnapshotFileName(projectRelativeSourcePath)))
                {
                    missingSources.Add(projectRelativeSourcePath);
                }
            }

            if (missingSources.Count == 0)
            {
                return false;
            }

            HotReloadSourceStampManifest manifest = HotReloadSourceStampManifest.Load(assemblySnapshotDirectory);
            List<string> manifestLines = KeptLines(copyNames, manifest);

            string temporaryDirectory = assemblySnapshotDirectory + HotReloadSourceSnapshotLayout.IncompleteDirectorySuffix;
            if (Directory.Exists(temporaryDirectory))
            {
                Directory.Delete(temporaryDirectory, recursive: true);
            }

            Directory.CreateDirectory(temporaryDirectory);
            SourceCopyTally tally = new SourceCopyTally();
            foreach (string projectRelativeSourcePath in missingSources)
            {
                // Why the mark of a line without a copy counts: it is left by a run of this method that was
                // interrupted, and that run may have known when the compile started.
                SourceCopyOutcome outcome = CopySourceFileByteExact(
                    projectRoot,
                    temporaryDirectory,
                    projectRelativeSourcePath,
                    check,
                    markedBefore: manifest.IsEditedAfterCompile(SnapshotFileName(projectRelativeSourcePath)),
                    manifestLines,
                    stats);
                tally.Count(outcome, projectRelativeSourcePath);
            }

            PublishMissingCopies(temporaryDirectory, assemblySnapshotDirectory, manifestLines, stats);
            tally.LogAndWarn(assemblyName);
            return true;
        }

        private static string SnapshotFileName(string projectRelativeSourcePath)
        {
            return HotReloadSourceSnapshotLayout.SourceFileName(projectRelativeSourcePath.Replace('\\', '/'));
        }

        // Why every copy and not only those of the listed sources: the list comes from the PDB, which can
        // leave a source out, and readers still compare that source with its copy.
        private static List<string> KeptLines(HashSet<string> copyNames, HotReloadSourceStampManifest manifest)
        {
            List<string> lines = new List<string>(copyNames.Count);
            foreach (string copyName in copyNames)
            {
                if (manifest.TryGetStamp(copyName, out long length, out long lastWriteTimeUtcTicks))
                {
                    lines.Add(HotReloadSourceStampManifest.FormatLine(
                        copyName,
                        length,
                        lastWriteTimeUtcTicks,
                        manifest.IsEditedAfterCompile(copyName)));
                }
            }

            return lines;
        }

        // Why the manifest goes first: when this is interrupted, a line without its copy has the source
        // copied again by the next capture, while a copy without its line would lose the mark of a source
        // that was edited after the compile.
        private static void PublishMissingCopies(
            string temporaryDirectory,
            string assemblySnapshotDirectory,
            List<string> manifestLines,
            HotReloadSnapshotCaptureStats stats)
        {
            System.Diagnostics.Stopwatch publishWatch = System.Diagnostics.Stopwatch.StartNew();
            string[] copyPaths = Directory.GetFiles(temporaryDirectory);
            HotReloadSourceStampManifest.Write(temporaryDirectory, manifestLines);
            ReplaceManifest(
                Path.Combine(temporaryDirectory, HotReloadConstants.SourceStampManifestFileName),
                Path.Combine(assemblySnapshotDirectory, HotReloadConstants.SourceStampManifestFileName));
            foreach (string copyPath in copyPaths)
            {
                File.Move(copyPath, Path.Combine(assemblySnapshotDirectory, Path.GetFileName(copyPath)));
            }

            Directory.Delete(temporaryDirectory, recursive: true);
            stats.PublishTicks += publishWatch.Elapsed.Ticks;
        }

        // Why in one step: without a manifest every mark of the copies that stay would be lost.
        private static void ReplaceManifest(string newManifestPath, string manifestPath)
        {
            if (File.Exists(manifestPath))
            {
                File.Replace(newManifestPath, manifestPath, destinationBackupFileName: null);
                return;
            }

            File.Move(newManifestPath, manifestPath);
        }
    }
}
