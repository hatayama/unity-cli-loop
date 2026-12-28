using System;
using System.IO;
using System.Linq;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Maps asset paths to files on disk.
    /// </summary>
    internal static class PrefabAssetFile
    {
        private const string PackagesFolder = "Packages";

        public static string GetFilePath(string assetPath)
        {
            // GetPhysicalPath finds packages outside the project folder, and returns Assets paths as they are.
            return Path.Combine(UnityCliLoopPathResolver.GetProjectRoot(), FileUtil.GetPhysicalPath(assetPath));
        }

        /// <summary>
        /// Returns the asset path with every folder and the file name spelled as on disk. A case-insensitive file
        /// system finds an existing file under any spelling, but Unity's asset paths have only this one.
        /// </summary>
        public static string SpellAsOnDisk(string assetPath)
        {
            string[] parts = assetPath.Split('/');
            // The folder of a package can have another name than the package, so the comparison starts below it.
            int rootLength = parts[0] == PackagesFolder ? 2 : 1;
            string spelledPath = string.Join("/", parts.Take(rootLength));
            foreach (string part in parts.Skip(rootLength))
            {
                spelledPath += "/" + FindNameOnDisk(GetFilePath(spelledPath), part);
            }

            return spelledPath;
        }

        private static string FindNameOnDisk(string folder, string name)
        {
            string[] matches = Directory.GetFileSystemEntries(folder)
                .Select(Path.GetFileName)
                .Where(entry => string.Equals(entry, name, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            // No match means the disk stores the same letters in another Unicode form, which is not a spelling mistake.
            return matches.Length == 0 || matches.Contains(name) ? name : matches[0];
        }
    }
}
