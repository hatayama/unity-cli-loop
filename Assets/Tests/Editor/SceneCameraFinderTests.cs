using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which cameras of the open scenes can be asked for, and in which order their numbers count.
    /// </summary>
    public sealed class SceneCameraFinderTests
    {
        private const string TempFolderName = "UloopSceneCameraFinderTemp";
        private const string TempFolder = "Assets/" + TempFolderName;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(TempFolder);
        }

        /// <summary>
        /// Verifies cameras are listed in hierarchy order, and that one is off when it, its GameObject or a parent is.
        /// </summary>
        [Test]
        public void FindAll_ListsCamerasInHierarchyOrderAndTellsWhichAreOff()
        {
            Transform rig = new GameObject("Rig").transform;
            CreateCamera("Eye", rig);
            CreateCamera("Disabled", rig).enabled = false;
            CreateCamera("Inactive", rig).gameObject.SetActive(false);
            Transform hidden = new GameObject("Hidden").transform;
            CreateCamera("Child", hidden);
            hidden.gameObject.SetActive(false);

            string[] found = SceneCameraFinder.FindAll()
                .Select(SceneCameraFinder.Describe)
                .Select(entry => $"{entry.Path} {entry.Name} {entry.IsOff}")
                .ToArray();

            Assert.That(
                found,
                Is.EqualTo(new[] { "Rig/Eye Eye False", "Rig/Disabled Disabled True", "Rig/Inactive Inactive True", "Hidden/Child Child True" }));
        }

        /// <summary>
        /// Verifies every open scene counts, in the order of the Hierarchy window, and an unloaded one does not.
        /// </summary>
        [Test]
        public void FindAll_WithSeveralScenes_ListsTheCamerasOfEveryLoadedOne()
        {
            AssetDatabase.CreateFolder("Assets", TempFolderName);
            CreateSceneWithCamera("First", NewSceneMode.Single);
            CreateSceneWithCamera("Second", NewSceneMode.Additive);
            Scene unloaded = CreateSceneWithCamera("Third", NewSceneMode.Additive);
            EditorSceneManager.CloseScene(unloaded, false);

            string[] found = SceneCameraFinder.FindAll()
                .Select(SceneCameraFinder.Describe)
                .Select(entry => $"{entry.SceneName}: {entry.Path}")
                .ToArray();

            Assert.That(found, Is.EqualTo(new[] { "First: Main Camera", "Second: Main Camera" }));
        }

        // Unity opens a scene next to another one only when that one is saved.
        private static Scene CreateSceneWithCamera(string name, NewSceneMode mode)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, mode);
            SceneManager.SetActiveScene(scene);
            CreateCamera("Main Camera", null);
            EditorSceneManager.SaveScene(scene, $"{TempFolder}/{name}.unity");
            return scene;
        }

        private static Camera CreateCamera(string name, Transform parent)
        {
            GameObject cameraObject = new(name);
            cameraObject.transform.SetParent(parent);
            return cameraObject.AddComponent<Camera>();
        }
    }
}
