using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Puts an empty scene in place of a scene that a fixture loaded with LoadSceneMode.Single, so the fixtures that
    /// run after it in the same Play Mode session do not build their objects inside it.
    /// </summary>
    // Why: a Single load replaces the test runner's scene, and the loaded scene's cameras, EventSystem, UI and
    // MonoBehaviours otherwise stay alive for every later test in the run.
    internal static class PlayModeTestSceneCleanup
    {
        private const string EMPTY_SCENE_NAME = "UnityCliLoopTestsEmptyScene";

        public static IEnumerator ReplaceWithEmptyScene(string scenePath)
        {
            Scene loadedScene = SceneManager.GetSceneByPath(scenePath);
            if (!loadedScene.IsValid() || !loadedScene.isLoaded)
            {
                yield break;
            }

            // Unity refuses to unload the last loaded scene, so an empty scene becomes the active one first.
            Scene emptyScene = SceneManager.GetSceneByName(EMPTY_SCENE_NAME);
            if (!emptyScene.IsValid())
            {
                emptyScene = SceneManager.CreateScene(EMPTY_SCENE_NAME);
            }

            SceneManager.SetActiveScene(emptyScene);
            AsyncOperation unloadOp = SceneManager.UnloadSceneAsync(loadedScene);
            Assert.IsNotNull(unloadOp, $"Scene '{scenePath}' must be unloadable once the test is done.");
            while (!unloadOp.isDone)
            {
                yield return null;
            }
        }
    }
}
