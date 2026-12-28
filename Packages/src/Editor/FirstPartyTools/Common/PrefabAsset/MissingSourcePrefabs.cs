using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Finds the places in a loaded prefab where Unity could not load a nested prefab. Unity puts one empty object
    /// there and marks it only by its name; the public checks for a missing prefab do not see it inside an asset.
    /// </summary>
    internal static class MissingSourcePrefabs
    {
        private const string PlaceholderPattern = @"\(Missing Prefab with guid: ([0-9a-f]{32})\)";

        /// <summary>
        /// Says which objects stand for a nested prefab that could not be loaded and what to do, or returns null when
        /// there are none.
        /// </summary>
        public static string Describe(GameObject root)
        {
            string[] places = FindPlaceholders(root)
                .Select(placeholder => $"'{GetPath(placeholder)}'{DescribeFile(placeholder)}")
                .ToArray();
            return places.Length == 0
                ? null
                : $"The content of nested prefabs is missing here because Unity could not load them: {string.Join(", ", places)}. "
                  + "If their files are new, `uloop compile` imports them; otherwise restore or repair the files. Then retry.";
        }

        /// <summary>
        /// Returns the paths of the prefabs that could not be loaded although Unity knows them and their files exist,
        /// because a file repaired in the meantime can be loaded after an import.
        /// </summary>
        public static IEnumerable<string> GetExistingPaths(GameObject root)
        {
            return FindPlaceholders(root).Select(GetKnownPath).Where(IsExistingAsset);
        }

        private static IEnumerable<Transform> FindPlaceholders(GameObject root)
        {
            return root.GetComponentsInChildren<Transform>(true)
                .Where(transform => Regex.IsMatch(transform.name, PlaceholderPattern));
        }

        private static string DescribeFile(Transform placeholder)
        {
            string path = GetKnownPath(placeholder);
            return string.IsNullOrEmpty(path) ? string.Empty : $" (from '{path}'{(IsExistingAsset(path) ? "" : ", which no longer exists")})";
        }

        // Unity still answers with the path of an asset whose deletion it has registered.
        private static string GetKnownPath(Transform placeholder)
        {
            return AssetDatabase.GUIDToAssetPath(Regex.Match(placeholder.name, PlaceholderPattern).Groups[1].Value);
        }

        private static bool IsExistingAsset(string path)
        {
            return !string.IsNullOrEmpty(path) && File.Exists(PrefabAssetFile.GetFilePath(path));
        }

        private static string GetPath(Transform transform)
        {
            return transform.parent == null ? transform.name : GetPath(transform.parent) + "/" + transform.name;
        }
    }
}
