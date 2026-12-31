using System;
using System.IO;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    // Removes the snapshot directories of an assembly's earlier builds once the current build's
    // snapshot is complete.
    internal static partial class HotReloadSourceSnapshotter
    {
        private static void DeleteStaleSnapshotDirectories(
            string projectRoot,
            string assemblyName,
            string currentSnapshotDirectory)
        {
            // Why names and not whole paths: both directories sit in the snapshot root, and a listed
            // path can be spelled differently from the same directory's path in the layout.
            string currentDirectoryName = Path.GetFileName(currentSnapshotDirectory);
            string prefix = assemblyName + "-";
            string snapshotRoot = EditorFileSystemPath.GetFileSystemPathWithRoom(
                HotReloadSourceSnapshotLayout.Root(projectRoot),
                1 + currentDirectoryName.Length + HotReloadSourceSnapshotLayout.IncompleteDirectorySuffix.Length);
            foreach (string candidateDirectory in Directory.GetDirectories(snapshotRoot, assemblyName + "-*"))
            {
                string directoryName = Path.GetFileName(candidateDirectory);
                if (string.Equals(directoryName, currentDirectoryName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (directoryName.Length <= prefix.Length)
                {
                    continue;
                }

                // Why: the glob is a prefix match, so hyphenated sibling assembly names also match.
                // Only delete when the suffix after "<assemblyName>-" is exactly an Mvid in "N"
                // format, optionally followed by the capture-only .tmp suffix.
                string mvidCandidate = directoryName.Substring(prefix.Length);
                if (mvidCandidate.EndsWith(
                        HotReloadSourceSnapshotLayout.IncompleteDirectorySuffix,
                        StringComparison.Ordinal))
                {
                    mvidCandidate = mvidCandidate.Substring(
                        0,
                        mvidCandidate.Length - HotReloadSourceSnapshotLayout.IncompleteDirectorySuffix.Length);
                }

                if (!Guid.TryParseExact(mvidCandidate, "N", out Guid _))
                {
                    continue;
                }

                // Capture and cleanup run serially on the main thread, and cleanup starts only
                // after the current capture's Move succeeds, so no active .tmp can be removed here.
                Directory.Delete(
                    HotReloadSourceSnapshotLayout.DirectoryNamed(projectRoot, directoryName),
                    recursive: true);
            }
        }
    }
}
