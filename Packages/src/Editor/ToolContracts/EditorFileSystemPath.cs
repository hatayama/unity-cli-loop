using System;
using System.IO;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.ToolContracts
{
    /// <summary>
    /// Gives the path to use for file IO in the Editor: on Windows a path that reaches the legacy
    /// MAX_PATH gets the extended-length prefix, which Unity's Mono needs even when long paths are
    /// enabled in the system. Give the plain path to other programs and to anything that compares it.
    /// </summary>
    internal static class EditorFileSystemPath
    {
        private const int WindowsLegacyMaxPathLength = 260;
        private const string WindowsExtendedLengthPathPrefix = @"\\?\";
        private const string WindowsExtendedLengthUncPathPrefix = @"\\?\UNC\";
        private const string WindowsUncPathPrefix = @"\\";

        // Windows takes a new directory only when a file with an 8.3 name still fits below it.
        private const int RoomForShortFileName = 12;

        /// <summary>
        /// Returns the path to use for a file, or for a directory that is only read or listed: the
        /// path as given when it needs no prefix.
        /// </summary>
        internal static string GetFileSystemPath(string path)
        {
            return GetFileSystemPathWithRoom(path, 0);
        }

        /// <summary>
        /// Returns the path to use for a directory that is created.
        /// </summary>
        internal static string GetNewDirectoryPath(string path)
        {
            return GetFileSystemPathWithRoom(path, RoomForShortFileName);
        }

        /// <summary>
        /// Returns the path to use for a directory that is listed or searched, so that every entry below
        /// it can be reached by appending to it, however long its name is.
        /// </summary>
        internal static string GetSearchedDirectoryPath(string path)
        {
            // Why room for a whole path: how long the entries are is only known after the search.
            return GetFileSystemPathWithRoom(path, WindowsLegacyMaxPathLength);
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

            // Why before the full path: a scan asks for thousands of sources, and nearly every one is
            // a short path with its drive, which resolving cannot make longer.
            if (Path.DirectorySeparatorChar != '\\' ||
                (NamesDriveOrShare(path) && path.Length + appendedLength < WindowsLegacyMaxPathLength))
            {
                return path;
            }

            string fullPath = Path.GetFullPath(path);
            if (fullPath.Length + appendedLength < WindowsLegacyMaxPathLength ||
                fullPath.StartsWith(WindowsExtendedLengthPathPrefix, StringComparison.Ordinal))
            {
                return path;
            }

            // Windows Mono still needs the extended-length prefix for file IO beyond legacy MAX_PATH.
            if (fullPath.StartsWith(WindowsUncPathPrefix, StringComparison.Ordinal))
            {
                return WindowsExtendedLengthUncPathPrefix +
                    fullPath.Substring(WindowsUncPathPrefix.Length);
            }

            return WindowsExtendedLengthPathPrefix + fullPath;
        }

        /// <summary>
        /// Lists the files of a directory that match the pattern. The paths given back start with the
        /// directory as given, without a prefix.
        /// </summary>
        internal static string[] ListFiles(string directory, string searchPattern)
        {
            Debug.Assert(!string.IsNullOrEmpty(searchPattern), "searchPattern must not be null or empty");

            string[] paths = Directory.GetFiles(
                GetSearchedDirectoryPath(directory),
                searchPattern,
                SearchOption.TopDirectoryOnly);
            for (int index = 0; index < paths.Length; index++)
            {
                paths[index] = Path.Combine(directory, Path.GetFileName(paths[index]));
            }

            return paths;
        }

        /// <summary>
        /// Lists the files that match the pattern in a directory and in every directory below it. The
        /// paths given back start with the directory as given, without a prefix.
        /// </summary>
        internal static string[] ListFilesBelow(string directory, string searchPattern)
        {
            Debug.Assert(!string.IsNullOrEmpty(searchPattern), "searchPattern must not be null or empty");

            string listedDirectory = GetSearchedDirectoryPath(directory);
            string[] paths = Directory.GetFiles(listedDirectory, searchPattern, SearchOption.AllDirectories);
            for (int index = 0; index < paths.Length; index++)
            {
                paths[index] = directory + paths[index].Substring(listedDirectory.Length);
            }

            return paths;
        }

        // Why not Path.IsPathRooted: it also accepts "\\folder" and "C:folder", which get longer when the
        // current drive or directory is filled in.
        private static bool NamesDriveOrShare(string path)
        {
            bool namesDrive = path.Length > 2 && path[1] == ':' && IsSeparator(path[2]);
            return namesDrive || (path.Length > 1 && IsSeparator(path[0]) && IsSeparator(path[1]));
        }

        private static bool IsSeparator(char character)
        {
            return character == '\\' || character == '/';
        }
    }
}
