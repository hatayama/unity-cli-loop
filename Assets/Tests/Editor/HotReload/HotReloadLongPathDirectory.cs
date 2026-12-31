using System.IO;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Removes a temporary directory whose entries may have paths longer than Windows takes without
    /// the extended-length prefix.
    /// </summary>
    internal static class HotReloadLongPathDirectory
    {
        private const int LongEnoughForThePrefix = 260;

        internal static void DeleteIfExists(string directory)
        {
            string path = HotReloadFileSystemPath.GetFileSystemPathWithRoom(directory, LongEnoughForThePrefix);
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
    }
}
