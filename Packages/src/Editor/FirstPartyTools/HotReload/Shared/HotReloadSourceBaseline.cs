using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

using Mono.Cecil.Cil;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Loads a PDB-checksum-verified source snapshot for edited-method detection.
    /// </summary>
    internal static class HotReloadSourceBaseline
    {
        /// <summary>
        /// Returns the verified snapshot text for <paramref name="projectRelativeSourcePath"/>,
        /// or null when no snapshot passes the portable-PDB document checksum check.
        /// </summary>
        public static string LoadVerifiedSnapshotSource(string projectRelativeSourcePath, string targetDllPath)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRelativeSourcePath), "projectRelativeSourcePath must not be null or empty.");
            Debug.Assert(!string.IsNullOrEmpty(targetDllPath), "targetDllPath must not be null or empty.");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return LoadVerifiedSnapshotSourceAt(
                projectRoot,
                projectRelativeSourcePath,
                targetDllPath,
                HotReloadPdbDocumentIndex.Shared);
        }

        // projectRoot is injectable so EditMode tests can point at a tampered snapshot tree
        // without expanding the public API surface, and documentIndex so they can count how
        // often the PDB is read.
        internal static string LoadVerifiedSnapshotSourceAt(
            string projectRoot,
            string projectRelativeSourcePath,
            string targetDllPath,
            HotReloadPdbDocumentIndex documentIndex)
        {
            TryLoadVerifiedSnapshotSource(
                projectRoot,
                projectRelativeSourcePath,
                targetDllPath,
                documentIndex,
                out string source);
            return source;
        }

        /// <summary>
        /// Says why <see cref="LoadVerifiedSnapshotSource"/> returned null for the same arguments.
        /// </summary>
        /// <remarks>
        /// Why a second lookup rather than a richer load result: the loader has several callers
        /// that only need the text, and only the missing-baseline warning needs the reason. The
        /// second lookup reuses the document list the first one kept, so it does not read the PDB
        /// again.
        /// </remarks>
        /// <param name="newSourceMembershipEvidence">
        /// The evidence that placed a file Unity's compilation assemblies do not list in the
        /// assembly, or null for a file they list. Null does not mean the last compile built the
        /// file: the list also changes on an import that compiles nothing yet, so a file moved,
        /// renamed or split off into a partial since the compile is listed too.
        /// </param>
        internal static HotReloadSnapshotMissReason DescribeSnapshotMiss(
            string projectRelativeSourcePath,
            string targetDllPath,
            HotReloadNewSourceMembershipEvidence newSourceMembershipEvidence)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return DescribeSnapshotMissAt(
                projectRoot,
                projectRelativeSourcePath,
                targetDllPath,
                HotReloadPdbDocumentIndex.Shared,
                newSourceMembershipEvidence);
        }

        internal static HotReloadSnapshotMissReason DescribeSnapshotMissAt(
            string projectRoot,
            string projectRelativeSourcePath,
            string targetDllPath,
            HotReloadPdbDocumentIndex documentIndex,
            HotReloadNewSourceMembershipEvidence newSourceMembershipEvidence)
        {
            HotReloadSnapshotMissReason reason = TryLoadVerifiedSnapshotSource(
                projectRoot,
                projectRelativeSourcePath,
                targetDllPath,
                documentIndex,
                out string _);
            // Why a listed file without a snapshot still asks the PDB: an IL post-processor that
            // rewrites the PDB drops the documents no sequence point refers to, so the capture, which
            // names the sources from the PDB, writes no snapshot for a file without a method body.
            // Such a file must read as one no compile gives a baseline, as it does where the snapshot
            // was written. Why only when the PDB dropped documents: elsewhere a listed file without a
            // snapshot is one the last compile did not build yet, and the next compile does give it
            // a baseline. A file with evidence is not in the list at all, so it is such a file too.
            if (reason != HotReloadSnapshotMissReason.NoSnapshotFile || newSourceMembershipEvidence != null)
            {
                return reason;
            }

            string pdbPath = Path.ChangeExtension(targetDllPath, ".pdb");
            string mvid = HotReloadAssemblyMvid.Read(targetDllPath);
            if (!documentIndex.DropsDocuments(targetDllPath, pdbPath, mvid))
            {
                return reason;
            }

            return documentIndex.TryFindDocument(
                    targetDllPath,
                    pdbPath,
                    mvid,
                    ToCompiledLookupPath(projectRoot, projectRelativeSourcePath.Replace('\\', '/')),
                    out HotReloadPdbDocument _)
                ? HotReloadSnapshotMissReason.NoSnapshotFile
                : HotReloadSnapshotMissReason.NoDocumentInPdb;
        }

        private static HotReloadSnapshotMissReason TryLoadVerifiedSnapshotSource(
            string projectRoot,
            string projectRelativeSourcePath,
            string targetDllPath,
            HotReloadPdbDocumentIndex documentIndex,
            out string source)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRoot), "projectRoot must not be null or empty.");
            Debug.Assert(!string.IsNullOrEmpty(projectRelativeSourcePath), "projectRelativeSourcePath must not be null or empty.");
            Debug.Assert(!string.IsNullOrEmpty(targetDllPath), "targetDllPath must not be null or empty.");
            Debug.Assert(documentIndex != null, "documentIndex must not be null.");

            source = null;
            string pdbPath = Path.ChangeExtension(targetDllPath, ".pdb");
            if (!File.Exists(targetDllPath) || !File.Exists(pdbPath))
            {
                return HotReloadSnapshotMissReason.NoCompiledAssembly;
            }

            string mvid = HotReloadAssemblyMvid.Read(targetDllPath);
            string assemblyName = Path.GetFileNameWithoutExtension(targetDllPath);
            string slashNormalizedRelativePath = projectRelativeSourcePath.Replace('\\', '/');
            string snapshotPath = HotReloadSourceSnapshotLayout.SourcePath(
                HotReloadSourceSnapshotLayout.AssemblyDirectory(projectRoot, assemblyName, mvid),
                projectRelativeSourcePath);
            if (!File.Exists(snapshotPath))
            {
                return HotReloadSnapshotMissReason.NoSnapshotFile;
            }

            // Why read once: the verified bytes must be the exact payload decoded for the worker —
            // a second read could race with another writer and diverge from the checksummed content.
            byte[] snapshotBytes = File.ReadAllBytes(snapshotPath);
            HotReloadSnapshotMissReason comparison = CompareWithCompiledDocument(
                projectRoot,
                slashNormalizedRelativePath,
                targetDllPath,
                pdbPath,
                mvid,
                snapshotBytes,
                documentIndex);
            if (comparison != HotReloadSnapshotMissReason.None)
            {
                return comparison;
            }

            source = DecodeVerifiedSource(snapshotBytes);
            return HotReloadSnapshotMissReason.None;
        }

        /// <summary>
        /// Returns the text of the file on disk when its bytes match the checksum the compiled
        /// assembly's PDB recorded for it, or null when the file is missing or unreadable, the PDB has
        /// no document for it, or the checksums differ. Matching bytes are the bytes the compiler read,
        /// so the text equals what the snapshot holds for the same assembly. Main thread only, because
        /// the checksum lookup asks the Package Manager for the source's physical path.
        /// </summary>
        public static string LoadVerifiedLiveSourceOrNull(string projectRelativeSourcePath, string targetDllPath)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRelativeSourcePath), "projectRelativeSourcePath must not be null or empty.");
            Debug.Assert(!string.IsNullOrEmpty(targetDllPath), "targetDllPath must not be null or empty.");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return LoadVerifiedLiveSourceAt(
                projectRoot,
                projectRelativeSourcePath,
                targetDllPath,
                HotReloadPdbDocumentIndex.Shared);
        }

        // projectRoot is injectable so EditMode tests can point at a copy of a source under a
        // temporary root, the same way they do for the snapshot.
        internal static string LoadVerifiedLiveSourceAt(
            string projectRoot,
            string projectRelativeSourcePath,
            string targetDllPath,
            HotReloadPdbDocumentIndex documentIndex)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRoot), "projectRoot must not be null or empty.");
            Debug.Assert(!string.IsNullOrEmpty(projectRelativeSourcePath), "projectRelativeSourcePath must not be null or empty.");
            Debug.Assert(!string.IsNullOrEmpty(targetDllPath), "targetDllPath must not be null or empty.");
            Debug.Assert(documentIndex != null, "documentIndex must not be null.");

            string pdbPath = Path.ChangeExtension(targetDllPath, ".pdb");
            if (!File.Exists(targetDllPath) || !File.Exists(pdbPath))
            {
                return null;
            }

            // Why the same path the snapshot capture reads: the live file must be the file the
            // capture would have copied, so a match here means the snapshot would hold these bytes.
            string slashNormalizedRelativePath = projectRelativeSourcePath.Replace('\\', '/');
            string absoluteSourcePath = Path.Combine(
                projectRoot,
                slashNormalizedRelativePath.Replace('/', Path.DirectorySeparatorChar));
            byte[] liveBytes = ReadAllBytesOrNull(EditorFileSystemPath.GetFileSystemPath(absoluteSourcePath));
            if (liveBytes == null)
            {
                return null;
            }

            HotReloadSnapshotMissReason comparison = CompareWithCompiledDocument(
                projectRoot,
                slashNormalizedRelativePath,
                targetDllPath,
                pdbPath,
                HotReloadAssemblyMvid.Read(targetDllPath),
                liveBytes,
                documentIndex);
            return comparison == HotReloadSnapshotMissReason.None ? DecodeVerifiedSource(liveBytes) : null;
        }

        // Why an unreadable file is a miss rather than an error: the caller falls back to waiting for
        // the snapshot, which answers for that file the same way it does today.
        private static byte[] ReadAllBytesOrNull(string fileSystemPath)
        {
            if (!File.Exists(fileSystemPath))
            {
                return null;
            }

            try
            {
                return File.ReadAllBytes(fileSystemPath);
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        // Why one decoder for the snapshot and the live file: a pause point maps lines in whichever
        // text it gets, so both must treat a byte order mark the same way.
        private static string DecodeVerifiedSource(byte[] verifiedBytes)
        {
            using MemoryStream memoryStream = new MemoryStream(verifiedBytes, writable: false);
            using StreamReader reader = new StreamReader(memoryStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }

        /// <summary>
        /// Answers whether the bytes match the checksum the compiled assembly's PDB recorded for the
        /// source: <see cref="HotReloadSnapshotMissReason.None"/>, or why they could not be confirmed
        /// (<see cref="HotReloadSnapshotMissReason.NoDocumentInPdb"/> or
        /// <see cref="HotReloadSnapshotMissReason.HashMismatch"/>). Main thread only, because it asks
        /// the Package Manager for the source's physical path.
        /// </summary>
        internal static HotReloadSnapshotMissReason CompareWithCompiledDocument(
            string projectRoot,
            string slashNormalizedRelativePath,
            string targetDllPath,
            string pdbPath,
            string moduleVersionId,
            byte[] sourceBytes,
            HotReloadPdbDocumentIndex documentIndex)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRoot), "projectRoot must not be null or empty.");
            Debug.Assert(!string.IsNullOrEmpty(slashNormalizedRelativePath), "slashNormalizedRelativePath must not be null or empty.");
            Debug.Assert(sourceBytes != null, "sourceBytes must not be null.");
            Debug.Assert(documentIndex != null, "documentIndex must not be null.");

            // Why the physical path here and the asset path for the snapshot file: the snapshot is keyed
            // by the asset path Unity reports for the file, but the PDB records the path the compiler was
            // given, which for an embedded or local package is the folder behind the virtual
            // Packages/<name> path. Why the Package Manager is asked rather than the package roots a
            // run captures: those live in the main hot-reload assembly, which this one cannot see, and
            // every caller already runs on the Unity main thread the Package Manager requires: a run's
            // group step, and the pause-point port, which the pause-point tools and a run's patch step
            // call. The snapshot capture names the source from package roots it was handed instead and
            // calls the second stage directly, so that it asks the Package Manager nothing.
            // Why the root that compiled the assembly rather than the snapshot owner's: the PDB spells a
            // source inside the compiling project as a path relative to that project's root (behind a
            // leading "./"), which the lookup matches as the end of the url. A Multiplayer Play Mode
            // Virtual Player reads the main project's assemblies from a root under the main project's
            // Library, so a package folder of the main project lies outside the player's root, and
            // relativizing against the player's root would hand the lookup an absolute path that no
            // document ends with. For an ordinary project the two roots are the same.
            return CompareWithCompiledDocumentAtLookupPath(
                ToCompiledLookupPath(projectRoot, slashNormalizedRelativePath),
                targetDllPath,
                pdbPath,
                moduleVersionId,
                sourceBytes,
                documentIndex);
        }

        // The path the compiled assembly's PDB records for the source; see CompareWithCompiledDocument.
        private static string ToCompiledLookupPath(string projectRoot, string slashNormalizedRelativePath)
        {
            string compiledProjectRoot = CompiledAssemblyLayout.Resolve(projectRoot).MainProjectRoot;
            return ScriptPackageRoots.ToPhysicalPath(compiledProjectRoot, slashNormalizedRelativePath);
        }

        /// <summary>
        /// Answers the same as <see cref="CompareWithCompiledDocument"/> for a source already named
        /// the way the PDB records it. Asks nothing of the Package Manager, so it can run off the
        /// main thread.
        /// </summary>
        internal static HotReloadSnapshotMissReason CompareWithCompiledDocumentAtLookupPath(
            string pdbLookupPath,
            string targetDllPath,
            string pdbPath,
            string moduleVersionId,
            byte[] sourceBytes,
            HotReloadPdbDocumentIndex documentIndex)
        {
            Debug.Assert(!string.IsNullOrEmpty(pdbLookupPath), "pdbLookupPath must not be null or empty.");
            Debug.Assert(sourceBytes != null, "sourceBytes must not be null.");
            Debug.Assert(documentIndex != null, "documentIndex must not be null.");

            if (!documentIndex.TryFindDocument(
                    targetDllPath,
                    pdbPath,
                    moduleVersionId,
                    pdbLookupPath,
                    out HotReloadPdbDocument document))
            {
                return HotReloadSnapshotMissReason.NoDocumentInPdb;
            }

            // A document without a checksum cannot verify the snapshot, which is the same outcome
            // for the caller as a checksum that disagrees.
            if (document.Hash == null || document.Hash.Length == 0)
            {
                return HotReloadSnapshotMissReason.HashMismatch;
            }

            byte[] actualHash = ComputeDocumentHash(document.HashAlgorithm, sourceBytes);
            if (actualHash == null || !actualHash.SequenceEqual(document.Hash))
            {
                return HotReloadSnapshotMissReason.HashMismatch;
            }

            return HotReloadSnapshotMissReason.None;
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
                    return null;
            }
        }
    }
}
