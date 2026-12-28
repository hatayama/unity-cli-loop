using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Service for retrieving Unity Hierarchy information
    /// Reusable logic separated from command implementation
    /// </summary>
    public class HierarchyService
    {
        /// <summary>
        /// Get all hierarchy nodes based on options
        /// </summary>
        /// <exception cref="UnityCliLoopToolParameterValidationException">The root path matches no object.</exception>
        public List<HierarchyNode> GetHierarchyNodes(HierarchyOptions options)
        {
            List<HierarchyNode> nodes = new();
            GameObject[] rootObjects = options.UseSelection
                ? GetSelectedRootGameObjects()
                : GetRootGameObjects(options);

            // An empty tree would read as "the object is there and has no children".
            if (!options.UseSelection && !string.IsNullOrEmpty(options.RootPath) && rootObjects.Length == 0)
            {
                throw CreateRootPathNotFound(options);
            }

            foreach (GameObject root in rootObjects)
            {
                if (!options.IncludeInactive && !IsActive(root, options))
                    continue;

                TraverseHierarchy(root, null, 0, options, nodes);
            }

            return nodes;
        }

        private static bool IsActive(GameObject root, HierarchyOptions options)
        {
            return options.PrefabAssetRoot == null
                ? root.activeInHierarchy
                : PrefabAssetReader.IsActiveWithParents(root);
        }

        private static UnityCliLoopToolParameterValidationException CreateRootPathNotFound(HierarchyOptions options)
        {
            string assetPath = GetPrefabAssetPath(options);
            string place = assetPath == null ? string.Empty : $" in '{assetPath}'";
            string prefabOption = assetPath == null ? string.Empty : $"--prefab-path '{assetPath}' ";
            return new UnityCliLoopToolParameterValidationException(
                $"--root-path '{options.RootPath}' matches no GameObject{place}. Paths are case-sensitive. "
                + $"Find the right path with `uloop find-game-objects {prefabOption}--search-mode regex --name-pattern '(?i)<name>' "
                + "--include-inactive`, which ignores letter case, and pass its Path.");
        }

        private static string GetPrefabAssetPath(HierarchyOptions options)
        {
            return options.PrefabAssetRoot == null ? null : AssetDatabase.GetAssetPath(options.PrefabAssetRoot);
        }

        /// <summary>
        /// Whether at least one GameObject is selected in the Editor.
        /// </summary>
        public bool HasSelectedGameObjects()
        {
            return Selection.gameObjects.Length > 0;
        }

        /// <summary>
        /// Get selected GameObjects as roots, filtering out descendants
        /// to avoid duplicate traversal when parent and child are both selected.
        /// </summary>
        private GameObject[] GetSelectedRootGameObjects()
        {
            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0)
            {
                return System.Array.Empty<GameObject>();
            }

            List<GameObject> roots = new();
            foreach (GameObject obj in selected)
            {
                if (obj == null)
                {
                    continue;
                }

                bool isDescendantOfAnotherSelected = false;
                foreach (GameObject other in selected)
                {
                    if (other == null || other == obj)
                    {
                        continue;
                    }

                    if (obj.transform.IsChildOf(other.transform))
                    {
                        isDescendantOfAnotherSelected = true;
                        break;
                    }
                }

                if (!isDescendantOfAnotherSelected)
                {
                    roots.Add(obj);
                }
            }

            return roots.ToArray();
        }
        
        /// <summary>
        /// Get information about what the options make the service read: a prefab asset, the open prefab, or the scenes
        /// </summary>
        public HierarchyContext GetContext(HierarchyOptions options)
        {
            string assetPath = GetPrefabAssetPath(options);
            if (assetPath != null)
            {
                return new HierarchyContext("prefabAsset", assetPath, 0, 0);
            }

            string sceneType = "editor";
            string sceneName = "Unknown";
            
            // Check if in Prefab Edit Mode
            PrefabStage prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefabStage != null)
            {
                sceneType = "prefab";
                sceneName = prefabStage.assetPath;
            }
            else if (UnityEngine.Application.isPlaying)
            {
                sceneType = "runtime";
                sceneName = BuildSceneNameSummary();
            }
            else
            {
                sceneType = "editor";
                sceneName = BuildSceneNameSummary();
            }
            
            return new HierarchyContext(sceneType, sceneName, 0, 0);
        }

        private string BuildSceneNameSummary()
        {
            int count = SceneManager.sceneCount;
            if (count <= 0)
            {
                return string.Empty;
            }

            System.Collections.Generic.List<string> names = new();
            for (int i = 0; i < count; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded)
                {
                    names.Add(scene.name);
                }
            }

            GameObject[] ddolRoots = GetDontDestroyOnLoadRootObjects();
            if (ddolRoots.Length > 0 && !names.Contains("DontDestroyOnLoad"))
            {
                names.Add("DontDestroyOnLoad");
            }

            if (names.Count <= 1)
            {
                return names.Count == 1 ? names[0] : string.Empty;
            }

            string joined = string.Join(", ", names.ToArray());
            return $"Multiple({names.Count}): {joined}";
        }
        
        private static GameObject[] GetRootGameObjects(HierarchyOptions options)
        {
            string rootPath = options.RootPath;
            if (options.PrefabAssetRoot != null)
            {
                return GetRootInPrefab(options.PrefabAssetRoot, rootPath);
            }

            // Check if in Prefab Edit Mode
            PrefabStage prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefabStage != null)
            {
                return GetRootInPrefab(prefabStage.prefabContentsRoot, rootPath);
            }
            
            // Normal scene mode: iterate all loaded scenes (additive included)
            List<GameObject> results = new();
            GameObject[] ddolRoots = GetDontDestroyOnLoadRootObjects();

            int sceneCount = SceneManager.sceneCount;
            if (!string.IsNullOrEmpty(rootPath))
            {
                for (int i = 0; i < sceneCount; i++)
                {
                    Scene scene = SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded)
                    {
                        continue;
                    }

                    GameObject[] roots = scene.GetRootGameObjects();
                    AppendMatchesForSceneRoot(results, roots, rootPath);
                }

                if (ddolRoots.Length > 0)
                {
                    AppendMatchesForSceneRoot(results, ddolRoots, rootPath);
                }

                return results.ToArray();
            }

            for (int i = 0; i < sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                {
                    continue;
                }

                GameObject[] roots = scene.GetRootGameObjects();
                results.AddRange(roots);
            }

            if (ddolRoots.Length > 0)
            {
                results.AddRange(ddolRoots);
            }

            return results.ToArray();
        }

        /// <summary>
        /// Resolves the root path inside one prefab: its root without a path, nothing when the path matches no object.
        /// </summary>
        private static GameObject[] GetRootInPrefab(GameObject prefabRoot, string rootPath)
        {
            string localPath = NormalizeRootRelativePath(rootPath, prefabRoot.name);
            if (string.IsNullOrEmpty(localPath) || prefabRoot.name == rootPath)
            {
                return new[] { prefabRoot };
            }

            Transform found = prefabRoot.transform.Find(localPath);
            return found == null ? System.Array.Empty<GameObject>() : new[] { found.gameObject };
        }

        private static string NormalizeRootRelativePath(string rootPath, string rootName)
        {
            if (string.IsNullOrEmpty(rootPath))
            {
                return string.Empty;
            }

            string trimmed = rootPath.TrimStart('/');
            if (string.IsNullOrEmpty(trimmed))
            {
                return string.Empty;
            }

            if (trimmed.StartsWith(rootName + "/"))
            {
                return trimmed.Substring(rootName.Length + 1);
            }

            if (trimmed == rootName)
            {
                return string.Empty;
            }

            return trimmed;
        }
        
        private static void AppendMatchesForSceneRoot(System.Collections.Generic.List<GameObject> results, GameObject[] roots, string rootPath)
        {
            if (roots == null)
            {
                return;
            }

            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null)
                {
                    continue;
                }

                if (root.name == rootPath)
                {
                    results.Add(root);
                    continue;
                }

                string localPath = NormalizeRootRelativePath(rootPath, root.name);
                if (string.IsNullOrEmpty(localPath))
                {
                    results.Add(root);
                    continue;
                }

                Transform found = root.transform.Find(localPath);
                if (found != null)
                {
                    results.Add(found.gameObject);
                }
            }
        }

        private static GameObject[] GetDontDestroyOnLoadRootObjects()
        {
            if (!UnityEngine.Application.isPlaying)
            {
                return System.Array.Empty<GameObject>();
            }

            GameObject probe = null;
            try
            {
                probe = new GameObject("__uloop_ddol_probe__");
                UnityEngine.Object.DontDestroyOnLoad(probe);

                Scene ddolScene = probe.scene;
                if (!ddolScene.IsValid())
                {
                    return System.Array.Empty<GameObject>();
                }

                GameObject[] roots = ddolScene.GetRootGameObjects();
                if (roots == null || roots.Length == 0)
                {
                    return System.Array.Empty<GameObject>();
                }

                System.Collections.Generic.List<GameObject> filtered = new();
                for (int i = 0; i < roots.Length; i++)
                {
                    GameObject root = roots[i];
                    if (root == null || root == probe)
                    {
                        continue;
                    }

                    filtered.Add(root);
                }

                return filtered.ToArray();
            }
            finally
            {
#if UNITY_EDITOR
                if (probe != null)
                {
                    if (UnityEngine.Application.isPlaying)
                    {
                        UnityEngine.Object.Destroy(probe);
                    }
                    else
                    {
                        UnityEngine.Object.DestroyImmediate(probe);
                    }
                }
#endif
            }
        }

        private void TraverseHierarchy(GameObject obj, string parentId, int depth, HierarchyOptions options, List<HierarchyNode> nodes)
        {
            // Check depth limit
            if (options.MaxDepth >= 0 && depth > options.MaxDepth)
                return;
                
            // Get components
            string[] componentNames = new string[0];
            if (options.IncludeComponents)
            {
                Component[] components = obj.GetComponents<Component>();
                componentNames = components
                    .Where(c => c != null)
                    .Select(c => c.GetType().Name)
                    .ToArray();
            }
            
            // Create node
            string currentId = GetObjectId(obj);
            HierarchyNode node = new(
                id: currentId,
                name: obj.name,
                parent: parentId,
                depth: depth,
                isActive: obj.activeSelf,
                components: componentNames,
                // An asset is in no scene, so its path takes the place of the scene name.
                sceneName: GetPrefabAssetPath(options) ?? obj.scene.name,
                siblingIndex: obj.transform.GetSiblingIndex(),
                // Unity's defaults are left out to save tokens; a missing tag means Untagged and a missing layer means 0.
                tag: obj.tag == "Untagged" ? null : obj.tag,
                layer: obj.layer == 0 ? (int?)null : obj.layer
            );
            
            nodes.Add(node);
            
            // Traverse children
            foreach (Transform child in obj.transform)
            {
                // The parents were checked on the way down, so the child's own switch decides.
                if (!options.IncludeInactive && !child.gameObject.activeSelf)
                    continue;
                    
                TraverseHierarchy(child.gameObject, currentId, depth + 1, options, nodes);
            }
        }

        private static string GetObjectId(UnityEngine.Object obj)
        {
            UnityEngine.Debug.Assert(obj != null, "Unity Object must exist before reading its identifier.");

#if UNITY_6000_4_OR_NEWER
            return obj.GetEntityId().ToString();
#else
            int instanceId = obj.GetInstanceID();
            return instanceId.ToString(CultureInfo.InvariantCulture);
#endif
        }
    }
}
