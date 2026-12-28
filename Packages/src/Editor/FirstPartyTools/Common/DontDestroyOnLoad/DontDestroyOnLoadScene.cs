using System;
using System.Linq;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads the scene that holds the objects kept across scene loads, which SceneManager does not list.
    /// </summary>
    internal static class DontDestroyOnLoadScene
    {
        private const string ProbeName = "__uloop_ddol_probe__";

        /// <summary>
        /// Returns the root objects of the DontDestroyOnLoad scene, or none outside Play Mode, where the scene
        /// does not exist.
        /// </summary>
        public static GameObject[] GetRootGameObjects()
        {
            if (!UnityEngine.Application.isPlaying)
            {
                return Array.Empty<GameObject>();
            }

            // Unity offers no way to ask for this scene, but an object moved into it knows it.
            GameObject probe = new GameObject(ProbeName);
            try
            {
                UnityEngine.Object.DontDestroyOnLoad(probe);
                return probe.scene.GetRootGameObjects().Where(root => root != probe).ToArray();
            }
            finally
            {
                // Destroy would keep the probe until the end of the frame, where the next read would return it.
                UnityEngine.Object.DestroyImmediate(probe);
            }
        }
    }
}
