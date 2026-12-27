using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Refuses a --prefab-path value that is not the exact path of a prefab or model asset, and says what is wrong with it.
    /// </summary>
    internal static class PrefabAssetPathValidator
    {
        private const string PrefabExtension = ".prefab";

        public static void Validate(string prefabPath)
        {
            if (!IsAssetPath(prefabPath))
            {
                throw Refuse(prefabPath, "is not an asset path. Pass a path that starts with Assets/ or Packages/, with forward slashes and without '.' or '..' parts.");
            }

            string filePath = GetFilePath(prefabPath);
            if (Directory.Exists(filePath))
            {
                throw Refuse(prefabPath, "is a folder. Pass the path of a prefab or model asset.");
            }

            string knownPath = AssetDatabase.GUIDToAssetPath(AssetDatabase.AssetPathToGUID(prefabPath, AssetPathToGUIDOptions.OnlyExistingAssets));
            // Refused on every platform, because the same path would not exist on a case-sensitive file system.
            if (!string.IsNullOrEmpty(knownPath) && knownPath != prefabPath)
            {
                throw Refuse(prefabPath, $"does not exist with these upper and lower case letters. Pass '{knownPath}'.");
            }

            if (!File.Exists(filePath))
            {
                throw Refuse(prefabPath, $"does not exist.{DescribeSimilarPaths(prefabPath)}");
            }

            if (string.IsNullOrEmpty(knownPath))
            {
                ValidateNewFile(prefabPath, filePath);
                return;
            }

            // Also keeps the import that may follow away from scripts, which would start a compile.
            Type mainType = AssetDatabase.GetMainAssetTypeAtPath(prefabPath);
            if (mainType != typeof(GameObject) && !HasPrefabExtension(prefabPath))
            {
                throw Refuse(prefabPath, $"is not a prefab or model asset{DescribeType(mainType)}.");
            }
        }

        public static UnityCliLoopToolParameterValidationException CreateNotReadable(string prefabPath)
        {
            return Refuse(prefabPath, "cannot be read, because Unity could not import the file as a prefab. Repair the file; `uloop get-logs` shows import errors.");
        }

        public static string GetFilePath(string assetPath)
        {
            // GetPhysicalPath finds packages outside the project folder, and returns Assets paths as they are.
            return Path.Combine(UnityCliLoopPathResolver.GetProjectRoot(), FileUtil.GetPhysicalPath(assetPath));
        }

        private static bool IsAssetPath(string prefabPath)
        {
            string[] parts = prefabPath.Split('/');
            return parts.Length > 1 &&
                   (parts[0] == "Assets" || parts[0] == "Packages") &&
                   !prefabPath.Contains("\\") &&
                   parts.All(part => part != "." && part != ".." && part.Length > 0);
        }

        private static void ValidateNewFile(string prefabPath, string filePath)
        {
            if (!HasPrefabExtension(prefabPath))
            {
                throw Refuse(prefabPath, "is not an asset Unity has imported. Only a new .prefab file is imported on demand; run `uloop compile` to import other new files.");
            }

            // A case-insensitive file system finds the file under any spelling, and an import would register the wrong one.
            string nameOnDisk = Directory.GetFiles(Path.GetDirectoryName(filePath)).Select(Path.GetFileName)
                .First(name => string.Equals(name, Path.GetFileName(filePath), StringComparison.OrdinalIgnoreCase));
            if (nameOnDisk != Path.GetFileName(filePath))
            {
                throw Refuse(prefabPath, $"does not exist with these upper and lower case letters. The file is named '{nameOnDisk}'.");
            }
        }

        private static bool HasPrefabExtension(string path)
        {
            return path.EndsWith(PrefabExtension, StringComparison.OrdinalIgnoreCase);
        }

        private static string DescribeType(Type mainType)
        {
            return mainType == null ? string.Empty : $" but a {mainType.Name}";
        }

        private static string DescribeSimilarPaths(string prefabPath)
        {
            string[] similarPaths = SimilarPrefabPathFinder.Find(prefabPath);
            return similarPaths.Length == 0
                ? " Pass the path of a prefab or model asset."
                : $" Did you mean {string.Join(" or ", similarPaths.Select(path => $"'{path}'"))}?";
        }

        private static UnityCliLoopToolParameterValidationException Refuse(string prefabPath, string reason)
        {
            return new UnityCliLoopToolParameterValidationException($"--prefab-path '{prefabPath}' {reason}");
        }
    }
}
