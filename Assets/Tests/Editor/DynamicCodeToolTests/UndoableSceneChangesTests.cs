using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.DynamicCodeToolTests
{
    /// <summary>
    /// Changes a real scene without a word to Unity's Undo, the way an ordinary snippet does, and checks what
    /// UndoableSceneChanges makes of it.
    /// </summary>
    [TestFixture]
    public class UndoableSceneChangesTests
    {
        private const string TempFolderName = "UloopUndoableSceneChangesTemp";
        private const string TempFolder = "Assets/" + TempFolderName;
        private const string PrefabPath = TempFolder + "/Probe.prefab";

        private GameObject _parent;
        private GameObject _child;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _parent = new GameObject("Parent");
            _parent.AddComponent<BoxCollider>();
            _child = new GameObject("Child");
            _child.transform.SetParent(_parent.transform);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(TempFolder);
        }

        /// <summary>
        /// What: after a failed command, objects it created are gone and objects it changed or destroyed are back.
        /// </summary>
        [Test]
        public void End_WhenTheCommandFailed_PutsTheSceneBack()
        {
            string before = DescribeScene();
            UndoableSceneChanges changes = Begin();
            ChangeTheScene();
            Assume.That(DescribeScene(), Is.Not.EqualTo(before));

            string message = changes.End(CommandOutcome.Failed);

            Assert.That(DescribeScene(), Is.EqualTo(before));
            Assert.That(message, Does.StartWith(UndoableSceneChanges.TakenBackMessage));
        }

        /// <summary>
        /// What: after a successful command the changes stay, and one Undo takes back all of them.
        /// </summary>
        [Test]
        public void End_WhenTheCommandSucceeded_MakesTheChangesOneUndoStep()
        {
            string before = DescribeScene();
            UndoableSceneChanges changes = Begin();
            ChangeTheScene();
            string after = DescribeScene();

            string message = changes.End(CommandOutcome.Succeeded);
            Undo.IncrementCurrentGroup();
            string kept = DescribeScene();
            Undo.PerformUndo();

            Assert.That(message, Does.StartWith(UndoableSceneChanges.OneStepMessage));
            Assert.That(kept, Is.EqualTo(after));
            Assert.That(DescribeScene(), Is.EqualTo(before));
        }

        /// <summary>
        /// What: fog and ambient light belong to the scene too, although no GameObject holds them.
        /// </summary>
        [Test]
        public void End_WhenTheCommandFailed_PutsTheSceneSettingsBack()
        {
            bool fogBefore = RenderSettings.fog;
            Color ambientBefore = RenderSettings.ambientLight;
            UndoableSceneChanges changes = Begin();
            RenderSettings.fog = !fogBefore;
            RenderSettings.ambientLight = Color.magenta;

            changes.End(CommandOutcome.Failed);

            Assert.That(RenderSettings.fog, Is.EqualTo(fogBefore));
            Assert.That(RenderSettings.ambientLight, Is.EqualTo(ambientBefore));
        }

        /// <summary>
        /// What: without an Undo history nothing is touched, because an older object may sit below a new one by now.
        /// </summary>
        [Test]
        public void End_WhenTheHistoryWasCleared_LeavesTheSceneAloneAndSaysSo()
        {
            UndoableSceneChanges changes = Begin();
            GameObject holder = new("Holder");
            _parent.transform.SetParent(holder.transform);
            Undo.ClearAll();

            string message = changes.End(CommandOutcome.Failed);

            Assert.That(message, Is.EqualTo(UndoableSceneChanges.NotTakenBackMessage));
            Assert.That(holder != null && _parent != null, Is.True);
        }

        /// <summary>
        /// What: records made after the history was cleared do not pass for the ones that are gone.
        /// </summary>
        [Test]
        public void End_WhenTheHistoryWasClearedBeforeOwnUndoRecords_LeavesTheSceneAloneAndSaysSo()
        {
            UndoableSceneChanges changes = Begin();
            GameObject holder = new("Holder");
            _parent.transform.SetParent(holder.transform);
            Undo.ClearAll();
            Undo.RegisterCreatedObjectUndo(new GameObject("Own"), "own");

            string message = changes.End(CommandOutcome.Failed);

            Assert.That(message, Is.EqualTo(UndoableSceneChanges.NotTakenBackMessage));
            Assert.That(holder != null && _parent != null, Is.True);
        }

        /// <summary>
        /// What: a command that performed an Undo itself used up the records, so neither outcome claims anything,
        /// also when the command left records of its own.
        /// </summary>
        [TestCase(true, UndoableSceneChanges.NotOneStepMessage)]
        [TestCase(false, UndoableSceneChanges.NotTakenBackMessage)]
        public void End_WhenTheCommandPerformedAnUndo_SaysThatTheChangesStay(bool succeeded, string expected)
        {
            UndoableSceneChanges changes = Begin();
            Undo.PerformUndo();
            GameObject created = new("Created");
            Undo.RegisterCreatedObjectUndo(created, "own");

            string message = changes.End(succeeded ? CommandOutcome.Succeeded : CommandOutcome.Failed);

            Assert.That(message, Is.EqualTo(expected));
            Assert.That(created != null, Is.True);
        }

        /// <summary>
        /// What: a scene the command opened in place of the others goes back to how it was when it opened.
        /// </summary>
        [Test]
        public void End_WhenTheCommandReplacedTheScene_PutsTheNewSceneBackToItsStart()
        {
            UndoableSceneChanges changes = Begin();
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            string opened = DescribeScene();
            new GameObject("Created");
            GameObject.Find("Main Camera").transform.position = Vector3.one * 50f;

            string message = changes.End(CommandOutcome.Failed);

            Assert.That(DescribeScene(), Is.EqualTo(opened));
            Assert.That(message, Does.StartWith(UndoableSceneChanges.TakenBackToOpeningMessage));
        }

        /// <summary>
        /// What: an object that reached a prefab instance through its edited asset stays, as the asset keeps the edit.
        /// </summary>
        [Test]
        public void End_WhenTheCommandEditedAPrefabAsset_LeavesItsNewPartInTheInstance()
        {
            GameObject instance = CreatePrefabInstance();
            UndoableSceneChanges changes = Begin();
            using (PrefabUtility.EditPrefabContentsScope scope = new(PrefabPath))
            {
                new GameObject("Part").transform.SetParent(scope.prefabContentsRoot.transform);
            }

            Assume.That(instance.transform.childCount, Is.EqualTo(1));

            changes.End(CommandOutcome.Failed);

            Assert.That(instance.transform.childCount, Is.EqualTo(1));
            Assert.That(PrefabUtility.HasPrefabInstanceAnyOverrides(instance, false), Is.False);
        }

        /// <summary>
        /// What: a cancelled command that goes on running is named, because the scenes can change again.
        /// </summary>
        [Test]
        public void End_WhenTheCancelledCommandGoesOn_PutsTheSceneBackAndWarns()
        {
            UndoableSceneChanges changes = Begin();
            GameObject created = new("Created");

            string message = changes.End(CommandOutcome.CancelledButRunning);

            Assert.That(created == null, Is.True);
            Assert.That(message, Does.StartWith(UndoableSceneChanges.TakenBackMessage));
            Assert.That(message, Does.EndWith(UndoableSceneChanges.StillRunningMessage));
        }

        /// <summary>
        /// What: a watch that is dropped without an outcome changes nothing in the scene and leaves no probe in memory.
        /// </summary>
        [Test]
        public void Dispose_WithoutAnOutcome_LeavesTheSceneAlone()
        {
            int probesBefore = CountProbes();
            UndoableSceneChanges changes = Begin();
            GameObject created = new("Created");

            changes.Dispose();

            Assert.That(created != null, Is.True);
            Assert.That(CountProbes(), Is.EqualTo(probesBefore));
        }

        private static int CountProbes()
        {
            return Resources.FindObjectsOfTypeAll<UndoHistoryProbe>().Length;
        }

        private static UndoableSceneChanges Begin()
        {
            Undo.IncrementCurrentGroup();
            return UndoableSceneChanges.Begin(Undo.GetCurrentGroup());
        }

        private void ChangeTheScene()
        {
            GameObject created = new("Created");
            created.AddComponent<Light>();
            new GameObject("CreatedChild").transform.SetParent(_parent.transform);
            _parent.transform.position = Vector3.one;
            _parent.AddComponent<Rigidbody>();
            Object.DestroyImmediate(_parent.GetComponent<BoxCollider>());
            _parent.transform.SetParent(created.transform);
            Object.DestroyImmediate(_child);
        }

        private static GameObject CreatePrefabInstance()
        {
            AssetDatabase.CreateFolder("Assets", TempFolderName);
            GameObject template = new("Probe");
            GameObject asset = PrefabUtility.SaveAsPrefabAsset(template, PrefabPath);
            Object.DestroyImmediate(template);
            return (GameObject)PrefabUtility.InstantiatePrefab(asset);
        }

        private static string DescribeScene()
        {
            return string.Join("\n", EditorSceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(includeInactive: true))
                .Select(transform => DescribeObject(transform)));
        }

        private static string DescribeObject(Transform transform)
        {
            string parent = transform.parent == null ? string.Empty : transform.parent.name + "/";
            string components = string.Join(",", transform.GetComponents<Component>().Select(part => part.GetType().Name));
            return $"{parent}{transform.name} {transform.localPosition} {components}";
        }
    }
}
