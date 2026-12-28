using System;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Gives read access to the objects inside a prefab or model asset without opening or instantiating it.
    /// </summary>
    public static class PrefabAssetReader
    {
        /// <summary>
        /// Returns the root object of the asset, with the content its file and the files of its nested prefabs have now.
        /// The object is the asset itself, so callers must only read it.
        /// </summary>
        /// <exception cref="ToolContracts.UnityCliLoopToolParameterValidationException">
        /// The path is not the exact path of a prefab or model asset, or its current content cannot be read.
        /// </exception>
        public static GameObject Load(string prefabPath)
        {
            if (string.IsNullOrEmpty(prefabPath))
            {
                throw new ArgumentException("A prefab path is required.", nameof(prefabPath));
            }

            PrefabAssetPathValidator.Validate(prefabPath);
            PrefabAssetImporter.ImportChangedFiles(prefabPath);

            // Checked after the import, because a changed file can turn a readable prefab into a broken one and back.
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (root == null)
            {
                throw PrefabAssetPathValidator.CreateNotReadable(prefabPath);
            }

            return root;
        }

        /// <summary>
        /// Says which nested prefabs of a loaded asset Unity could not load, so that their content is missing in every
        /// answer about it, and what to do. Null when the asset is complete.
        /// </summary>
        public static string DescribeMissingContent(GameObject root)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            return MissingSourcePrefabs.Describe(root);
        }

        /// <summary>
        /// Whether an object of an asset and all its parents are switched on. In a scene this is activeInHierarchy,
        /// which Unity always reports as false inside an asset.
        /// </summary>
        public static bool IsActiveWithParents(GameObject gameObject)
        {
            if (gameObject == null)
            {
                throw new ArgumentNullException(nameof(gameObject));
            }

            for (Transform current = gameObject.transform; current != null; current = current.parent)
            {
                if (!current.gameObject.activeSelf)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
