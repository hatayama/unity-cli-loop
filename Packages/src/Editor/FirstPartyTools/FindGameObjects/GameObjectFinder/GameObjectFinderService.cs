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
        
        public GameObjectSearchResult FindGameObjectsAdvanced(GameObjectSearchOptions options)
        {
            if (options.SearchMode == SearchMode.path && !string.IsNullOrEmpty(options.NamePattern))
            {
                return FindByPath(options);
            }

            List<GameObjectDetails> results = new();
            bool hasMore = false;
            List<GameObject> allGameObjects = GetAllGameObjects(options.IncludeInactive);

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

                results.Add(CreateDetails(gameObject));
            }

            return new GameObjectSearchResult(results.ToArray(), hasMore, PathLookupOutcome.NotPathSearch, null, false, new string[0]);
        }

        /// <summary>
        /// Resolves a hierarchy path, then applies the active-state, component, tag, and layer filters to the
        /// resolved object, keeping it in the result so the caller can explain why it was held back.
        /// </summary>
        private GameObjectSearchResult FindByPath(GameObjectSearchOptions options)
        {
            GameObject found = FindGameObjectByPath(options.NamePattern);
            if (found == null)
            {
                return new GameObjectSearchResult(new GameObjectDetails[0], false, PathLookupOutcome.Missing, null, false, new string[0]);
            }

            GameObjectDetails details = CreateDetails(found);
            bool heldBackAsInactive = !options.IncludeInactive && !found.activeInHierarchy;
            string[] mismatchedFilters = GetMismatchedFilters(found, options);
            if (heldBackAsInactive || mismatchedFilters.Length > 0)
            {
                return new GameObjectSearchResult(
                    new GameObjectDetails[0], false, PathLookupOutcome.HeldBack, details, heldBackAsInactive, mismatchedFilters);
            }

            return new GameObjectSearchResult(new[] { details }, false, PathLookupOutcome.Returned, details, false, new string[0]);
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

        private GameObjectDetails CreateDetails(GameObject gameObject)
        {
            return new GameObjectDetails
            {
                Found = true,
                GameObject = gameObject,
                Name = gameObject.name,
                Path = GetFullPath(gameObject),
                ActiveSelf = gameObject.activeSelf,
                ActiveInHierarchy = gameObject.activeInHierarchy
            };
        }

        private GameObject FindGameObjectByPath(string path)
        {
            // GameObject.Find() does not work in Prefab Stage; Transform.Find() intentionally
            // returns inactive children too — active/inactive filtering is handled by the caller.
            PrefabStage prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefabStage == null)
            {
                // GameObject.Find also reaches DontDestroyOnLoad objects, but it misses any path whose
                // first name is an inactive object, so the loaded scenes are walked when it finds nothing.
                GameObject foundByUnity = GameObject.Find(path);
                return foundByUnity != null ? foundByUnity : FindInLoadedScenesByPath(path);
            }

            GameObject prefabRoot = prefabStage.prefabContentsRoot;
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

            foreach (GameObject candidate in GetAllGameObjects(true))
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

        private List<GameObject> GetAllGameObjects(bool includeInactive)
        {
            List<GameObject> allGameObjects = new();

            // Prefab Stage has its own scene not visible via SceneManager
            PrefabStage prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefabStage != null)
            {
                GameObject prefabRoot = prefabStage.prefabContentsRoot;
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
            if (!includeInactive && !gameObject.activeInHierarchy)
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

            if (!MatchesNonNameCriteria(gameObject, options))
                return false;

            // Check active state
            if (!GameObjectSearchFilters.MatchesActiveState(gameObject, options.IncludeInactive))
                return false;

            return true;
        }

        private static bool MatchesNonNameCriteria(GameObject gameObject, GameObjectSearchOptions options)
        {
            return GameObjectSearchFilters.HasRequiredComponents(gameObject, options.RequiredComponents) &&
                   GameObjectSearchFilters.MatchesTag(gameObject, options.Tag) &&
                   GameObjectSearchFilters.MatchesLayer(gameObject, options.Layer);
        }

        /// <summary>
        /// Whether at least one GameObject, active or inactive, is selected in the Editor.
        /// </summary>
        public bool HasSelectedGameObjects()
        {
            return Selection.gameObjects.Length > 0;
        }

        /// <summary>
        /// Get currently selected GameObjects in Unity Editor
        /// </summary>
        /// <param name="includeInactive">Whether to include inactive GameObjects in results</param>
        /// <returns>Array of GameObjectDetails for selected objects</returns>
        public GameObjectDetails[] FindSelectedGameObjects(bool includeInactive)
        {
            GameObject[] selectedGameObjects = Selection.gameObjects;

            if (selectedGameObjects == null || selectedGameObjects.Length == 0)
            {
                return new GameObjectDetails[0];
            }

            List<GameObjectDetails> results = new();

            foreach (GameObject gameObject in selectedGameObjects)
            {
                if (gameObject == null)
                {
                    continue;
                }

                if (!includeInactive && !gameObject.activeInHierarchy)
                {
                    continue;
                }

                results.Add(CreateDetails(gameObject));
            }

            return results.ToArray();
        }
    }
}
