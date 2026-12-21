using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Finds the objects at --track paths in the loaded scenes, inactive objects included, with one walk
    /// shared by every path still unresolved. DontDestroyOnLoad and Prefab Stage objects are not searched.
    /// </summary>
    internal sealed class RecordingTrackObjectLocator
    {
        private readonly List<GameObject> _roots = new List<GameObject>();

        /// <summary>
        /// For each spec, stores the first matching object and how many matched (capped at 2: one or "several").
        /// Specs whose index is false in <paramref name="pending"/> are skipped.
        /// </summary>
        internal void Locate(
            IReadOnlyList<RecordingTrackSpec> specs,
            bool[] pending,
            GameObject[] firstMatch,
            int[] matchCount)
        {
            for (int i = 0; i < specs.Count; i++)
            {
                firstMatch[i] = null;
                matchCount[i] = 0;
            }

            for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                Scene scene = SceneManager.GetSceneAt(sceneIndex);
                if (!scene.isLoaded)
                {
                    continue;
                }

                _roots.Clear();
                scene.GetRootGameObjects(_roots);
                foreach (GameObject root in _roots)
                {
                    Visit(root.transform, specs, pending, firstMatch, matchCount);
                }
            }

            _roots.Clear();
        }

        private static void Visit(
            Transform transform,
            IReadOnlyList<RecordingTrackSpec> specs,
            bool[] pending,
            GameObject[] firstMatch,
            int[] matchCount)
        {
            // Read once per object: every name read allocates a managed string.
            string name = transform.name;
            for (int i = 0; i < specs.Count; i++)
            {
                if (!pending[i] || matchCount[i] >= 2)
                {
                    continue;
                }

                if (EndsPathAt(transform, name, specs[i]))
                {
                    matchCount[i]++;
                    if (firstMatch[i] == null)
                    {
                        firstMatch[i] = transform.gameObject;
                    }
                }
            }

            int childCount = transform.childCount;
            for (int child = 0; child < childCount; child++)
            {
                Visit(transform.GetChild(child), specs, pending, firstMatch, matchCount);
            }
        }

        // Matches the path backwards from this object through its parents.
        private static bool EndsPathAt(Transform transform, string name, RecordingTrackSpec spec)
        {
            IReadOnlyList<string> segments = spec.PathSegments;
            int last = segments.Count - 1;
            if (name != segments[last])
            {
                return false;
            }

            Transform current = transform.parent;
            for (int index = last - 1; index >= 0; index--)
            {
                if (current == null || current.name != segments[index])
                {
                    return false;
                }

                current = current.parent;
            }

            return !spec.IsPathAnchored || current == null;
        }
    }
}
