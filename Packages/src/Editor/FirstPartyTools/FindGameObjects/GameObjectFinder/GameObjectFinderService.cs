using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Core service for finding GameObjects and extracting component information
    /// Related classes:
    /// - ComponentSerializer: Serializes component properties to ComponentInfo
    /// - FindGameObjectsCommand: API command for advanced search
    /// - GameObjectSearchFilters: Filtering logic for search operations
    /// </summary>
    public class GameObjectFinderService
    {
        
        private string GetFullPath(GameObject gameObject)
        {
            if (gameObject.transform.parent == null)
            {
                return gameObject.name;
            }
            
            return GetFullPath(gameObject.transform.parent.gameObject) + "/" + gameObject.name;
        }
        
        /// <summary>
        /// Returns the first required component that is neither a compiled component type nor on any object, inactive ones
        /// included, so that no search can match it. Null when there is none.
        /// </summary>
        public RequiredComponent FindUnknownComponent(GameObjectSearchOptions options)
        {
            return options.RequiredComponents.FirstOrDefault(component =>
                !component.HasCompiledType && !GetAllGameObjects(options.PrefabAssetRoot, true).Any(component.IsOn));
        }

        public GameObjectSearchResult FindGameObjectsAdvanced(GameObjectSearchOptions options)
        {
            if (options.SearchMode == SearchMode.path && !string.IsNullOrEmpty(options.NamePattern))
            {
                return FindByPath(options);
            }

            List<GameObjectDetails> results = new();
            bool hasMore = false;
            List<GameObject> allGameObjects = GetAllGameObjects(options.PrefabAssetRoot, options.IncludeInactive);

            foreach (GameObject gameObject in allGameObjects)
            {
                if (!MatchesAllCriteria(gameObject, options))
                {
                    continue;
                }

                // One match past MaxCount is enough to tell the caller the list was clipped.
                if (results.Count >= options.MaxCount)
                {
                    hasMore = true;
                    break;
                }

                results.Add(CreateDetails(gameObject, options.PrefabAssetRoot));
            }

            int inactiveMatchCount = results.Count == 0 && !options.IncludeInactive ? CountMatchesWithInactive(options) : 0;
            return new GameObjectSearchResult(
                results.ToArray(), hasMore, PathLookupOutcome.NotPathSearch, null, false, new string[0], inactiveMatchCount);
        }

        private int CountMatchesWithInactive(GameObjectSearchOptions options)
        {
            return GetAllGameObjects(options.PrefabAssetRoot, true).Count(gameObject => MatchesAllCriteria(gameObject, options));
        }

        /// <summary>
        /// Resolves a hierarchy path, then applies the active-state, component, tag, and layer filters to the
        /// resolved object, keeping it in the result so the caller can explain why it was held back.
        /// </summary>
        private GameObjectSearchResult FindByPath(GameObjectSearchOptions options)
        {
            GameObject found = FindGameObjectByPath(options.PrefabAssetRoot, options.NamePattern);
            if (found == null)
            {
                return new GameObjectSearchResult(
                    new GameObjectDetails[0], false, PathLookupOutcome.Missing, null, false, new string[0], 0);
            }

            GameObjectDetails details = CreateDetails(found, options.PrefabAssetRoot);
            bool heldBackAsInactive = !options.IncludeInactive && !details.ActiveInHierarchy;
            string[] mismatchedFilters = GetMismatchedFilters(found, options);
            if (heldBackAsInactive || mismatchedFilters.Length > 0)
            {
                return new GameObjectSearchResult(
                    new GameObjectDetails[0], false, PathLookupOutcome.HeldBack, details, heldBackAsInactive, mismatchedFilters, 0);
            }

            return new GameObjectSearchResult(
                new[] { details }, false, PathLookupOutcome.Returned, details, false, new string[0], 0);
        }

        /// <summary>
        /// Names every component, tag, or layer filter the object fails, so a held-back path result can list
        /// all of them instead of suggesting a retry that would still exclude it.
        /// </summary>
        private static string[] GetMismatchedFilters(GameObject gameObject, GameObjectSearchOptions options)
        {
            List<string> mismatched = new();
            if (!GameObjectSearchFilters.HasRequiredComponents(gameObject, options.RequiredComponents))
            {
                mismatched.Add("--required-components");
            }

            if (!GameObjectSearchFilters.MatchesTag(gameObject, options.Tag))
            {
                mismatched.Add("--tag");
            }

            if (!GameObjectSearchFilters.MatchesLayer(gameObject, options.Layer))
            {
                mismatched.Add("--layer");
            }

            return mismatched.ToArray();
        }

        private GameObjectDetails CreateDetails(GameObject gameObject, GameObject prefabAssetRoot)
        {
            return new GameObjectDetails
            {
                Found = true,
                GameObject = gameObject,
                Name = gameObject.name,
                Path = GetFullPath(gameObject),
                ActiveSelf = gameObject.activeSelf,
                ActiveInHierarchy = prefabAssetRoot == null
                    ? gameObject.activeInHierarchy
                    : PrefabAssetReader.IsActiveWithParents(gameObject)
            };
        }

        /// <summary>
        /// Returns the root of the one prefab to search: the given asset, else the prefab open in Prefab Mode,
        /// whose scene SceneManager does not list. Null when the loaded scenes are to be searched.
        /// </summary>
        private static GameObject GetPrefabRoot(GameObject prefabAssetRoot)
        {
            if (prefabAssetRoot != null)
            {
                return prefabAssetRoot;
            }

            PrefabStage prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            return prefabStage == null ? null : prefabStage.prefabContentsRoot;
        }

        private GameObject FindGameObjectByPath(GameObject prefabAssetRoot, string path)
        {
            // GameObject.Find() does not work inside a prefab; Transform.Find() intentionally
            // returns inactive children too — active/inactive filtering is handled by the caller.
            GameObject prefabRoot = GetPrefabRoot(prefabAssetRoot);
            if (prefabRoot == null)
            {
                // GameObject.Find also reaches DontDestroyOnLoad objects, but it misses any path whose
                // first name is an inactive object, so the loaded scenes are walked when it finds nothing.
                GameObject foundByUnity = GameObject.Find(path);
                return foundByUnity != null ? foundByUnity : FindInLoadedScenesByPath(path);
            }

            string trimmedPath = path.TrimStart('/');

            if (trimmedPath == prefabRoot.name)
            {
                return prefabRoot;
            }

            if (trimmedPath.StartsWith(prefabRoot.name + "/"))
            {
                string relativePath = trimmedPath.Substring(prefabRoot.name.Length + 1);
                Transform found = prefabRoot.transform.Find(relativePath);
                return found != null ? found.gameObject : null;
            }

            Transform directFind = prefabRoot.transform.Find(trimmedPath);
            return directFind != null ? directFind.gameObject : null;
        }

        /// <summary>
        /// Resolves a path the way GameObject.Find does, inactive objects included: a leading slash anchors
        /// the first name at a scene root; otherwise the first name may be any object in the loaded scenes.
        /// </summary>
        private GameObject FindInLoadedScenesByPath(string path)
        {
            bool anchoredAtRoot = path.StartsWith("/");
            string trimmedPath = path.TrimStart('/');
            int separatorIndex = trimmedPath.IndexOf('/');
            string firstName = separatorIndex < 0 ? trimmedPath : trimmedPath.Substring(0, separatorIndex);
            string remainingPath = separatorIndex < 0 ? "" : trimmedPath.Substring(separatorIndex + 1);

            foreach (GameObject candidate in GetAllGameObjects(null, true))
            {
                if (candidate.name != firstName || (anchoredAtRoot && candidate.transform.parent != null))
                {
                    continue;
                }

                if (remainingPath.Length == 0)
                {
                    return candidate;
                }

                Transform descendant = candidate.transform.Find(remainingPath);
                if (descendant != null)
                {
                    return descendant.gameObject;
                }
            }

            return null;
        }

        private List<GameObject> GetAllGameObjects(GameObject prefabAssetRoot, bool includeInactive)
        {
            List<GameObject> allGameObjects = new();

            GameObject prefabRoot = GetPrefabRoot(prefabAssetRoot);
            if (prefabRoot != null)
            {
                AddGameObjectAndChildren(prefabRoot, allGameObjects, includeInactive);
                return allGameObjects;
            }

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded)
                {
                    GameObject[] rootObjects = scene.GetRootGameObjects();
                    foreach (GameObject root in rootObjects)
                    {
                        AddGameObjectAndChildren(root, allGameObjects, includeInactive);
                    }
                }
            }

            foreach (GameObject root in DontDestroyOnLoadScene.GetRootGameObjects())
            {
                AddGameObjectAndChildren(root, allGameObjects, includeInactive);
            }

            return allGameObjects;
        }
        
        private void AddGameObjectAndChildren(GameObject gameObject, List<GameObject> list, bool includeInactive)
        {
            // Called from the root down, so the parents are known to be active here.
            if (!includeInactive && !gameObject.activeSelf)
                return;
                
            list.Add(gameObject);
            
            foreach (Transform child in gameObject.transform)
            {
                AddGameObjectAndChildren(child.gameObject, list, includeInactive);
            }
        }
        
        private bool MatchesAllCriteria(GameObject gameObject, GameObjectSearchOptions options)
        {
            // Check name pattern
            if (!GameObjectSearchFilters.MatchesNamePattern(gameObject, options.NamePattern, options.SearchMode))
                return false;

            // Inactive objects are already left out while the objects are collected.
            return MatchesNonNameCriteria(gameObject, options);
        }

        private static bool MatchesNonNameCriteria(GameObject gameObject, GameObjectSearchOptions options)
        {
            return GameObjectSearchFilters.HasRequiredComponents(gameObject, options.RequiredComponents) &&
                   GameObjectSearchFilters.MatchesTag(gameObject, options.Tag) &&
                   GameObjectSearchFilters.MatchesLayer(gameObject, options.Layer);
        }

        /// <summary>
        /// Reads the GameObjects selected in the Editor, and counts the ones it leaves out because they are inactive.
        /// </summary>
        public SelectedGameObjects FindSelectedGameObjects(bool includeInactive)
        {
            GameObject[] selected = Selection.gameObjects;
            GameObjectDetails[] found = selected
                .Where(gameObject => includeInactive || gameObject.activeInHierarchy)
                .Select(gameObject => CreateDetails(gameObject, null))
                .ToArray();

            return new SelectedGameObjects(found, selected.Length - found.Length);
        }
    }
}
