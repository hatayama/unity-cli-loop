using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Lists the cameras of everything that is loaded: the open scenes and the objects kept across scene loads.
    /// </summary>
    internal static class SceneCameraFinder
    {
        /// <summary>
        /// Every camera, those that are off included, in the order of the scenes and their hierarchies, so that a second
        /// look numbers them alike.
        /// </summary>
        internal static Camera[] FindAll()
        {
            return Enumerable.Range(0, SceneManager.sceneCount)
                .Select(SceneManager.GetSceneAt)
                .Where(scene => scene.isLoaded)
                .SelectMany(scene => scene.GetRootGameObjects())
                .Concat(DontDestroyOnLoadScene.GetRootGameObjects())
                .SelectMany(root => root.GetComponentsInChildren<Camera>(true))
                .ToArray();
        }

        internal static SceneCameraEntry Describe(Camera camera)
        {
            GameObject owner = camera.gameObject;
            return new SceneCameraEntry(
                owner.name,
                GameObjectPathUtility.GetFullPath(owner),
                owner.scene.name,
                !camera.isActiveAndEnabled);
        }
    }
}
