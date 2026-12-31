// Intentionally duplicated from
// Packages/src/Editor/Infrastructure/ThirdPartyToolMigration/ThirdPartyToolMigrationFileWriter.cs.
// The source method is private in another assembly; duplicating these few lines is less coupling
// than adding an asmdef reference and InternalsVisibleTo. A follow-up PR can centralize the helper.
using System;
using System.IO;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Routes hot-reload file IO through Windows extended-length paths when needed.
    /// </summary>
    internal static class HotReloadFileSystemPath
    {
        private const int WindowsLegacyMaxPathLength = 260;
        private const string WindowsExtendedLengthPathPrefix = @"\\?\";
        private const string WindowsExtendedLengthUncPathPrefix = @"\\?\UNC\";
        private const string WindowsUncPathPrefix = @"\\";

        internal static string GetFileSystemPath(string path)
        {
            return GetFileSystemPathWithRoom(path, 0);
        }

        /// <summary>
        /// Returns the path to use for a directory whose entries are reached by appending to it, so
        /// that every path made by appending up to <paramref name="appendedLength"/> characters works.
        /// </summary>
        /// <remarks>
        /// Why the directory decides for its entries: the prefix has to be at the start of the path,
        /// and a caller that lists, moves or deletes the directory reaches the entries through it.
        /// </remarks>
        internal static string GetFileSystemPathWithRoom(string path, int appendedLength)
        {
            Debug.Assert(!string.IsNullOrEmpty(path), "path must not be null or empty");
            Debug.Assert(appendedLength >= 0, "appendedLength must not be negative");

            string fullPath = Path.GetFullPath(path);
            if (Path.DirectorySeparatorChar != '\\' ||
                fullPath.Length + appendedLength < WindowsLegacyMaxPathLength ||
                fullPath.StartsWith(WindowsExtendedLengthPathPrefix, StringComparison.Ordinal))
            {
                return fullPath;
            }

            // Windows Mono still needs the extended-length prefix for file IO beyond legacy MAX_PATH.
            if (fullPath.StartsWith(WindowsUncPathPrefix, StringComparison.Ordinal))
            {
                return WindowsExtendedLengthUncPathPrefix +
                    fullPath.Substring(WindowsUncPathPrefix.Length);
            }

            return WindowsExtendedLengthPathPrefix + fullPath;
        }
    }
}
