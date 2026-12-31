using System;
using System.IO;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Writes a file of a cache under the project's Library so that a reader never sees a part of it.
    /// </summary>
    internal static class HotReloadCacheFile
    {
        // Why one fixed name and no GUID: every caller lets one writer in at a time and a file that was
        // left behind is written over, while a GUID would make the longest paths of the caches 32
        // characters longer on Windows, which refuses a path of 260 characters or more.
        internal const string TemporarySuffix = ".tmp";

        /// <summary>
        /// Has <paramref name="writeTo"/> write a temporary file beside <paramref name="path"/> and
        /// moves it there. When the write throws, a file already at the path stays as it was, and no
        /// temporary file is left. Two calls for one path must not overlap.
        /// </summary>
        internal static void Write(string path, Action<string> writeTo)
        {
            Debug.Assert(!string.IsNullOrEmpty(path), "path must not be null or empty.");
            Debug.Assert(writeTo != null, "writeTo must not be null.");

            string fileSystemPath = EditorFileSystemPath.GetFileSystemPathWithRoom(path, TemporarySuffix.Length);
            string temporaryPath = fileSystemPath + TemporarySuffix;
            try
            {
                writeTo(temporaryPath);
                if (File.Exists(fileSystemPath))
                {
                    File.Delete(fileSystemPath);
                }

                File.Move(temporaryPath, fileSystemPath);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }
    }
}
