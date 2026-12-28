using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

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
        private const string ScenePath = TempFolder + "/First.unity";
        private const string SecondScenePath = TempFolder + "/Second.unity";

        /// <summary>
        /// Ways a command can make Unity's Undo history useless for taking it back.
        /// </summary>
        public enum HistoryLoss
        {
            Cleared,
            Undone,
            MovedToAnEarlierGroup,
            OneObjectForgotten
        }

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
        /// What: a command that cleared, used or regrouped the Undo history itself keeps its changes under both outcomes, and
        /// the message says so. Own records of the command do not pass for the lost ones.
        /// </summary>
        [Test]
        public void End_WhenTheCommandSpoiledTheHistory_LeavesTheSceneAloneAndSaysSo(
            [Values] HistoryLoss loss,
            [Values] bool leavesOwnRecord,
            [Values] bool succeeded)
        {
            UndoableSceneChanges changes = Begin();
            LoseHistory(loss);
            GameObject holder = new("Holder");
            _parent.transform.SetParent(holder.transform);
            if (leavesOwnRecord)
            {
                Undo.RegisterCreatedObjectUndo(new GameObject("Own"), "own");
            }

            string left = DescribeScene();

            string message = changes.End(succeeded ? CommandOutcome.Succeeded : CommandOutcome.Failed);

            Assert.That(DescribeScene(), Is.EqualTo(left));
            Assert.That(
                message,
                Is.EqualTo(succeeded ? UndoableSceneChanges.NotOneStepMessage : UndoableSceneChanges.NotTakenBackMessage));
        }

        /// <summary>
        /// What: a command that closed or unloaded a scene from before keeps its changes, and the message says so.
        /// </summary>
        [Test]
        public void End_WhenTheCommandClosedAnOpenScene_LeavesTheSceneAloneAndSaysSo(
            [Values] bool removeScene,
            [Values] bool succeeded)
        {
            AssetDatabase.CreateFolder("Assets", TempFolderName);
            // Unity opens a scene next to another one only when that one is saved.
            EditorSceneManager.SaveScene(_parent.scene, ScenePath);
            Scene second = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            EditorSceneManager.SaveScene(second, SecondScenePath);
            UndoableSceneChanges changes = Begin();
            new GameObject("Created");
            Assert.That(EditorSceneManager.CloseScene(second, removeScene), Is.True);
            string left = DescribeScene();

            string message = changes.End(succeeded ? CommandOutcome.Succeeded : CommandOutcome.Failed);

            Assert.That(DescribeScene(), Is.EqualTo(left));
            Assert.That(
                message,
                Is.EqualTo(succeeded ? UndoableSceneChanges.NotOneStepMessage : UndoableSceneChanges.NotTakenBackMessage));
        }

        /// <summary>
        /// What: a scene the command opened in place of the others goes back to how it was when it opened, at once after
        /// a failure and with one Undo after a success. The message does not promise the scenes from before.
        /// </summary>
        [Test]
        public void End_WhenTheCommandReplacedTheScene_CoversTheNewSceneFromItsStart([Values] bool succeeded)
        {
            UndoableSceneChanges changes = Begin();
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            string opened = DescribeScene();
            new GameObject("Created");
            GameObject.Find("Main Camera").transform.position = Vector3.one * 50f;

            string message = changes.End(succeeded ? CommandOutcome.Succeeded : CommandOutcome.Failed);
            if (succeeded)
            {
                Undo.PerformUndo();
            }

            Assert.That(DescribeScene(), Is.EqualTo(opened));
            Assert.That(
                message,
                Does.StartWith(
                    succeeded
                        ? UndoableSceneChanges.OneStepFromOpeningMessage
                        : UndoableSceneChanges.TakenBackToOpeningMessage));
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
        /// What: a watch that is dropped without an outcome changes nothing in the scene, and records no scene opened later.
        /// </summary>
        [Test]
        public void Dispose_WithoutAnOutcome_LeavesTheSceneAlone()
        {
            UndoableSceneChanges changes = Begin();
            GameObject created = new("Created");

            changes.Dispose();

            Assert.That(created != null, Is.True);

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Assert.That(UndoHistoryBridge.CountRecords(UndoableSceneChanges.StepName, 0), Is.Zero);
        }

        private void LoseHistory(HistoryLoss loss)
        {
            switch (loss)
            {
                case HistoryLoss.Cleared:
                    Undo.ClearAll();
                    break;
                case HistoryLoss.Undone:
                    Undo.PerformUndo();
                    break;
                case HistoryLoss.MovedToAnEarlierGroup:
                    Undo.CollapseUndoOperations(Undo.GetCurrentGroup() - 1);
                    break;
                case HistoryLoss.OneObjectForgotten:
                    Undo.ClearUndo(_parent);
                    break;
                default:
                    throw new System.ArgumentOutOfRangeException(nameof(loss), loss, null);
            }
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
