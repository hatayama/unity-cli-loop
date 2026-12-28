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

            string filePath = PrefabAssetFile.GetFilePath(prefabPath);
            if (Directory.Exists(filePath))
            {
                throw Refuse(prefabPath, "is a folder. Pass the path of a prefab or model asset.");
            }

            string knownPath = AssetDatabase.GUIDToAssetPath(AssetDatabase.AssetPathToGUID(prefabPath, AssetPathToGUIDOptions.OnlyExistingAssets));
            // Refused on every platform, because the same path would not exist on a case-sensitive file system.
            if (!string.IsNullOrEmpty(knownPath) && knownPath != prefabPath)
            {
                throw RefuseLetterCase(prefabPath, knownPath);
            }

            if (!File.Exists(filePath))
            {
                throw Refuse(prefabPath, $"does not exist.{DescribeSimilarPaths(prefabPath)}");
            }

            if (string.IsNullOrEmpty(knownPath))
            {
                ValidateNewFile(prefabPath);
                return;
            }

            // Also keeps the import that may follow away from scripts, which would start a compile.
            Type mainType = AssetDatabase.GetMainAssetTypeAtPath(prefabPath);
            if (mainType != typeof(GameObject) && !HasPrefabExtension(prefabPath))
            {
                throw Refuse(prefabPath, $"is not a prefab or model asset{DescribeType(mainType)}.");
            }
        }

        /// <summary>
        /// Explains why Unity has no object for a prefab file: the file itself is damaged, or it is a variant whose
        /// base Unity cannot load.
        /// </summary>
        public static UnityCliLoopToolParameterValidationException CreateNotReadable(string prefabPath)
        {
            // Every variant above a broken prefab is broken too, so the prefab to act on is the lowest one Unity can name.
            BrokenPrefabAsset cause = AssetDatabase.LoadMainAssetAtPath(prefabPath) as BrokenPrefabAsset;
            while (cause != null && cause.brokenPrefabParent != null)
            {
                cause = cause.brokenPrefabParent;
            }

            string causePath = cause == null ? prefabPath : AssetDatabase.GetAssetPath(cause);
            if (cause != null && cause.isVariant && cause.isPrefabFileValid)
            {
                return Refuse(prefabPath, $"cannot be read, because '{causePath}' is a variant and Unity could not load its base prefab. "
                    + "If the base is a new file, `uloop compile` imports it; otherwise restore the base. Then retry.");
            }

            return Refuse(prefabPath, $"cannot be read, because Unity could not import '{causePath}' as a prefab. Repair that file; `uloop get-logs` shows import errors.");
        }

        private static bool IsAssetPath(string prefabPath)
        {
            string[] parts = prefabPath.Split('/');
            return parts.Length > 1 &&
                   (parts[0] == "Assets" || parts[0] == "Packages") &&
                   !prefabPath.Contains("\\") &&
                   parts.All(part => part != "." && part != ".." && part.Length > 0);
        }

        private static void ValidateNewFile(string prefabPath)
        {
            if (!HasPrefabExtension(prefabPath))
            {
                throw Refuse(prefabPath, "is not an asset Unity has imported. Only a new .prefab file is imported on demand; run `uloop compile` to import other new files.");
            }

            string pathOnDisk = PrefabAssetFile.SpellAsOnDisk(prefabPath);
            if (pathOnDisk != prefabPath)
            {
                throw RefuseLetterCase(prefabPath, pathOnDisk);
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

        private static UnityCliLoopToolParameterValidationException RefuseLetterCase(string prefabPath, string rightPath)
        {
            return Refuse(prefabPath, $"does not exist with these upper and lower case letters. Pass '{rightPath}'.");
        }

        private static UnityCliLoopToolParameterValidationException Refuse(string prefabPath, string reason)
        {
            return new UnityCliLoopToolParameterValidationException($"--prefab-path '{prefabPath}' {reason}");
        }
    }
}
