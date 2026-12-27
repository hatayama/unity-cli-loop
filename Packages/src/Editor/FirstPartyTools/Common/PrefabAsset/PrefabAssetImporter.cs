using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Brings Unity's copy of a prefab up to date with its file and the files of the prefabs it is built from,
    /// importing only files whose content changed since Unity last imported them: an import replaces the loaded
    /// objects, which would undo edits a script or the running game made to them without saving.
    /// </summary>
    internal static class PrefabAssetImporter
    {
        public static void ImportChangedFiles(string prefabPath)
        {
            HashSet<string> visitedPaths = new();
            Queue<string> pendingPaths = new();
            pendingPaths.Enqueue(prefabPath);
            while (pendingPaths.Count > 0)
            {
                string path = pendingPaths.Dequeue();
                if (!visitedPaths.Add(path))
                {
                    continue;
                }

                ImportIfChanged(path);
                foreach (string sourcePath in GetSourcePrefabPaths(path))
                {
                    pendingPaths.Enqueue(sourcePath);
                }
            }
        }

        private static void ImportIfChanged(string path)
        {
            if (!HasChangedOnDisk(path))
            {
                return;
            }

            // Unity reloads an open prefab whose file it imports, and asks in a dialog when it has unsaved changes.
            PrefabStage prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefabStage != null && prefabStage.assetPath == path)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    $"'{path}' is open in Prefab Mode and its file changed on disk since Unity imported it. "
                    + "Reading the current file would reload the open prefab. Close Prefab Mode, then retry.");
            }

            AssetDatabase.ImportAsset(path);
        }

        private static bool HasChangedOnDisk(string path)
        {
            string filePath = PrefabAssetPathValidator.GetFilePath(path);
            if (!File.Exists(filePath))
            {
                return false;
            }

            string guid = AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets);
            return string.IsNullOrEmpty(guid) ||
                   !ImportedSourceHashBridge.IsImportedContent(guid, File.ReadAllBytes(filePath));
        }

        /// <summary>
        /// Returns the prefabs and models the asset takes objects from directly: nested ones and the base of a variant.
        /// </summary>
        private static string[] GetSourcePrefabPaths(string path)
        {
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (root == null)
            {
                return new string[0];
            }

            return root.GetComponentsInChildren<Transform>(true)
                .Select(PrefabUtility.GetCorrespondingObjectFromSource)
                .Where(source => source != null)
                .Select(source => AssetDatabase.GetAssetPath(source))
                .Distinct()
                .ToArray();
        }
    }
}
