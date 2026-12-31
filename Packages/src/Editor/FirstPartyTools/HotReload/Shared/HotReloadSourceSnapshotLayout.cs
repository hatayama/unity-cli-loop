using System.IO;
using System.Security.Cryptography;
using System.Text;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Where the source snapshot of a compiled assembly lives under the project, and what each
    /// captured source is called there. The writer and every reader of a snapshot take the paths
    /// from here; nothing here touches the file system.
    /// </summary>
    internal static class HotReloadSourceSnapshotLayout
    {
        // The suffix of an assembly directory that is still being written; only a Move makes it complete.
        internal const string IncompleteDirectorySuffix = ".tmp";

        // What is appended to an assembly directory's path at most: the suffix above, a separator, and
        // the name of a captured source, a SHA-256 in hex plus ".cs".
        internal const int LongestPathBelowAssemblyDirectory = 4 + 1 + 64 + 3;

        private const string ImmutableMarkerExtension = ".immutable";
        private const string LowercaseHexDigits = "0123456789abcdef";

        internal static string Root(string projectRoot)
        {
            return Path.Combine(projectRoot, HotReloadConstants.SourceSnapshotRelativeDirectory);
        }

        /// <summary>
        /// The file that records the compiled dll of a read-only package's assembly, in the stamp's
        /// form, so a later capture skips that dll without reading its PDB. A file rather than a
        /// directory, so the cleanup of earlier builds' directories leaves it alone.
        /// </summary>
        internal static string ImmutableMarkerPath(string projectRoot, string assemblyName)
        {
            return EditorFileSystemPath.GetFileSystemPath(
                Path.Combine(Root(projectRoot), assemblyName + ImmutableMarkerExtension));
        }

        internal static string AssemblyDirectoryName(string assemblyName, string mvid)
        {
            return assemblyName + "-" + mvid;
        }

        internal static string AssemblyDirectory(string projectRoot, string assemblyName, string mvid)
        {
            return DirectoryNamed(projectRoot, AssemblyDirectoryName(assemblyName, mvid));
        }

        /// <summary>
        /// The directory of a name that <see cref="AssemblyDirectoryName"/> gave, with or without the
        /// incomplete suffix. Take the path from here instead of combining it with <see cref="Root"/>:
        /// it is spelled so that the sources below it can be reached in a project with a long path.
        /// </summary>
        internal static string DirectoryNamed(string projectRoot, string assemblyDirectoryName)
        {
            return EditorFileSystemPath.GetFileSystemPathWithRoom(
                Path.Combine(Root(projectRoot), assemblyDirectoryName),
                LongestPathBelowAssemblyDirectory);
        }

        internal static string SourceFileName(string slashNormalizedProjectRelativePath)
        {
            return HashProjectRelativePath(slashNormalizedProjectRelativePath) + ".cs";
        }

        internal static string SourcePath(string assemblyDirectory, string projectRelativePath)
        {
            return Path.Combine(assemblyDirectory, SourceFileName(projectRelativePath.Replace('\\', '/')));
        }

        private static string HashProjectRelativePath(string slashNormalizedProjectRelativePath)
        {
            Debug.Assert(
                slashNormalizedProjectRelativePath != null,
                "slashNormalizedProjectRelativePath must not be null.");

            string hashInput = slashNormalizedProjectRelativePath;
            // Why lowercase only on Windows: PDB document matching is OrdinalIgnoreCase there, so
            // a case-only path difference must hash to the same snapshot filename. Unix filesystems
            // can be case-sensitive, so leave the path bytes unchanged on those platforms.
            if (Path.DirectorySeparatorChar == '\\')
            {
                hashInput = hashInput.ToLowerInvariant();
            }

            byte[] utf8 = Encoding.UTF8.GetBytes(hashInput);
            using SHA256 sha256 = SHA256.Create();
            byte[] hash = sha256.ComputeHash(utf8);
            // Why a digit table and not ToString("x2"): the scan for changed siblings names every
            // source of the assembly on each hot reload, and formatting each byte as its own string
            // cost about as much as the hash itself.
            char[] hex = new char[hash.Length * 2];
            for (int index = 0; index < hash.Length; index++)
            {
                hex[index * 2] = LowercaseHexDigits[hash[index] >> 4];
                hex[index * 2 + 1] = LowercaseHexDigits[hash[index] & 0xF];
            }

            return new string(hex);
        }
    }
}
