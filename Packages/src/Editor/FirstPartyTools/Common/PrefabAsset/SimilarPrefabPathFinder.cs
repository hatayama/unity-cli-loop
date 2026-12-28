using System;
using System.IO;
using System.Linq;
using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Finds the prefab and model assets a mistyped path most likely meant.
    /// </summary>
    internal static class SimilarPrefabPathFinder
    {
        private const int MaxSuggestions = 3;
        private const int NameLengthPerAllowedTypo = 4;

        /// <summary>
        /// Returns the assets whose file name is closest to that of the given path: the same name in another folder
        /// first, then names a few typed characters away. Empty when no name is close.
        /// </summary>
        public static string[] Find(string prefabPath)
        {
            string wantedName = GetComparableName(prefabPath);
            int allowedTypos = Math.Max(1, wantedName.Length / NameLengthPerAllowedTypo);
            return AssetDatabase.FindAssets("t:Prefab t:Model")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Distinct()
                .Select(path => (path, distance: CountTypos(wantedName, GetComparableName(path))))
                .Where(candidate => candidate.distance <= allowedTypos)
                .OrderBy(candidate => candidate.distance)
                .ThenBy(candidate => candidate.path, StringComparer.Ordinal)
                .Take(MaxSuggestions)
                .Select(candidate => candidate.path)
                .ToArray();
        }

        private static string GetComparableName(string path)
        {
            return Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        }

        /// <summary>
        /// Counts the characters to insert, delete or replace to turn one name into the other.
        /// </summary>
        private static int CountTypos(string from, string to)
        {
            int[] previous = Enumerable.Range(0, to.Length + 1).ToArray();
            for (int i = 1; i <= from.Length; i++)
            {
                int[] current = new int[to.Length + 1];
                current[0] = i;
                for (int j = 1; j <= to.Length; j++)
                {
                    int replaced = previous[j - 1] + (from[i - 1] == to[j - 1] ? 0 : 1);
                    current[j] = Math.Min(replaced, Math.Min(previous[j], current[j - 1]) + 1);
                }

                previous = current;
            }

            return previous[to.Length];
        }
    }
}
