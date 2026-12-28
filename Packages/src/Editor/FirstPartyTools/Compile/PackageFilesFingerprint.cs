using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Condenses the files that decide which packages a project uses into one comparable value:
    /// the manifest, the lock file, and the package folders inside Packages/.
    /// </summary>
    internal static class PackageFilesFingerprint
    {
        private const string PackageJsonFileName = "package.json";
        private static readonly string[] RootFileNames = { "manifest.json", "packages-lock.json" };

        /// <summary>
        /// Reads the value for the given Packages/ folder. Two reads are equal exactly when the manifest,
        /// the lock file, the set of package folders and each folder's package.json have the same content.
        /// </summary>
        internal static string Read(string packagesDirectory)
        {
            Debug.Assert(!string.IsNullOrWhiteSpace(packagesDirectory), "packagesDirectory must not be null or whitespace");

            // Why the content and not the write time: switching branches rewrites files without changing them.
            StringBuilder parts = new();
            using SHA256 sha256 = SHA256.Create();
            foreach (string fileName in RootFileNames)
            {
                AppendFile(parts, sha256, fileName, Path.Combine(packagesDirectory, fileName));
            }

            foreach (string packageDirectory in ListPackageDirectories(packagesDirectory))
            {
                AppendFile(
                    parts,
                    sha256,
                    Path.GetFileName(packageDirectory),
                    Path.Combine(packageDirectory, PackageJsonFileName));
            }

            return parts.ToString();
        }

        private static List<string> ListPackageDirectories(string packagesDirectory)
        {
            List<string> packageDirectories = new();
            if (!Directory.Exists(packagesDirectory))
            {
                return packageDirectories;
            }

            foreach (string directory in Directory.GetDirectories(packagesDirectory))
            {
                if (File.Exists(Path.Combine(directory, PackageJsonFileName)))
                {
                    packageDirectories.Add(directory);
                }
            }

            packageDirectories.Sort(string.CompareOrdinal);
            return packageDirectories;
        }

        private static void AppendFile(StringBuilder parts, SHA256 sha256, string label, string path)
        {
            parts.Append(label).Append('=');
            if (File.Exists(path))
            {
                // Why the share mode: an editor or git may still hold the file open for writing on Windows.
                using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                parts.Append(System.BitConverter.ToString(sha256.ComputeHash(stream)));
            }

            parts.Append('\n');
        }
    }
}
