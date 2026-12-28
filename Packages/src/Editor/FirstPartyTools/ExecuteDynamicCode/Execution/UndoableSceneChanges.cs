using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Takes back what a failed command changed in the open scenes, and makes it one Undo step when the command succeeds.
    /// Unity's Undo follows only changes made through its own API, so the scenes are recorded before the command starts.
    /// </summary>
    internal sealed class UndoableSceneChanges : ISceneChangeWatch
    {
        internal const string StepName = "uloop execute-dynamic-code";
        internal const string TakenBackMessage = "The open scenes are back to their state before the run.";
        internal const string TakenBackToOpeningMessage =
            "The open scene is back to how it was when the run opened it. The scenes that were open before are closed.";
        internal const string NotTakenBackMessage =
            "Nothing was taken back, the changes are still in the open scenes: Unity's Undo history was cleared or used "
            + "during the run. Closing a scene that was open before the run clears it.";
        internal const string OneStepMessage = "One Undo takes back everything the run changed in the open scenes.";
        internal const string OneStepFromOpeningMessage =
            "One Undo takes back everything the run changed in the open scene after opening it. "
            + "The scenes that were open before are closed.";
        internal const string NotOneStepMessage =
            "One Undo does not take back the run: Unity's Undo history was cleared or used during it. "
            + "Closing a scene that was open before the run clears it.";
        internal const string PlayModeStartedMessage =
            "The changes in the scenes cannot be undone: Play Mode started during the run.";
        internal const string StillRunningMessage =
            "The cancelled snippet is still running, because it does not check ct, and can change the scenes again.";

        private readonly int _undoGroup;
        // Tells the records of this run from all others. The user sees the name of the group instead.
        private readonly string _recordName = $"{StepName} {GUID.Generate()}";
        private readonly List<Scene> _recordedScenes = new();
        private readonly HashSet<GameObject> _knownObjects = new();
        private int _recordCount;
        private bool _openScenesWereReplaced;

        private UndoableSceneChanges(int undoGroup)
        {
            _undoGroup = undoGroup;
        }

        /// <param name="undoGroup">The current Undo group. It must be new, because all of it is taken back.</param>
        internal static UndoableSceneChanges Begin(int undoGroup)
        {
            UndoableSceneChanges changes = new(undoGroup);
            changes.Record(FindOpenScenes());
            changes.Subscribe();
            return changes;
        }

        public string End(CommandOutcome outcome)
        {
            Dispose();
            string message = Settle(outcome);
            return outcome == CommandOutcome.CancelledButRunning ? message + " " + StillRunningMessage : message;
        }

        public void Dispose()
        {
            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorSceneManager.newSceneCreated -= OnNewSceneCreated;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
        }

        private string Settle(CommandOutcome outcome)
        {
            // Play Mode replaces every object, so what looks new now belongs to the running game.
            if (EditorApplication.isPlaying)
            {
                return PlayModeStartedMessage;
            }

            return outcome == CommandOutcome.Succeeded ? KeepAsOneStep() : TakeBack();
        }

        private string KeepAsOneStep()
        {
            if (!IsHistoryIntact())
            {
                return NotOneStepMessage;
            }

            foreach (GameObject created in FindNewObjects())
            {
                // Undo removes the children together with the object, so only the topmost new ones are registered.
                Transform parent = created.transform.parent;
                if (parent == null || _knownObjects.Contains(parent.gameObject))
                {
                    Undo.RegisterCreatedObjectUndo(created, StepName);
                }
            }

            Undo.SetCurrentGroupName(StepName);
            return Describe(_openScenesWereReplaced ? OneStepFromOpeningMessage : OneStepMessage);
        }

        private string TakeBack()
        {
            // Removing the new objects without a working Undo would also remove older objects moved below them.
            if (!IsHistoryIntact())
            {
                return NotTakenBackMessage;
            }

            Undo.RevertAllDownToGroup(_undoGroup);
            foreach (GameObject created in FindNewObjects())
            {
                // Gone already when it was below another new object.
                if (created != null)
                {
                    Object.DestroyImmediate(created);
                }
            }

            return Describe(_openScenesWereReplaced ? TakenBackToOpeningMessage : TakenBackMessage);
        }

        private string Describe(string outcome)
        {
            string[] scenesOpenedNextToThem = FindOpenScenes()
                .Where(scene => !_recordedScenes.Contains(scene))
                .Select(scene => string.IsNullOrEmpty(scene.name) ? "an untitled scene" : scene.name)
                .ToArray();
            string notCovered = scenesOpenedNextToThem.Length == 0
                ? "Files, assets, and project settings"
                : $"Files, assets, project settings, and scenes the run opened ({string.Join(", ", scenesOpenedNextToThem)})";
            return $"{outcome} {notCovered} are not covered.";
        }

        private bool IsHistoryIntact()
        {
            return CountRecords() == _recordCount;
        }

        private int CountRecords()
        {
            return UndoHistoryBridge.CountRecords(_recordName, _undoGroup);
        }

        private void Record(IReadOnlyCollection<Scene> scenes)
        {
            _recordedScenes.Clear();
            _recordedScenes.AddRange(scenes);
            foreach (GameObject root in scenes.SelectMany(scene => scene.GetRootGameObjects()))
            {
                Undo.RegisterFullObjectHierarchyUndo(root, _recordName);
            }

            // Fog, ambient light and the like belong to the scene, but to no GameObject in it.
            Object[] sceneSettings = Resources.FindObjectsOfTypeAll<RenderSettings>()
                .Concat<Object>(Resources.FindObjectsOfTypeAll<LightmapSettings>())
                .ToArray();
            Undo.RegisterCompleteObjectUndo(sceneSettings, _recordName);
            Undo.SetCurrentGroupName(StepName);
            _recordCount = CountRecords();

            _knownObjects.Clear();
            _knownObjects.UnionWith(FindObjects());
        }

        private GameObject[] FindNewObjects()
        {
            return FindObjects()
                .Where(candidate => !_knownObjects.Contains(candidate) && !CameWithAPrefabAsset(candidate))
                .ToArray();
        }

        // An edited prefab asset adds objects to its instances. The asset keeps the edit, and removing such an object
        // from the instance would leave an override there.
        private bool CameWithAPrefabAsset(GameObject candidate)
        {
            GameObject instanceRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(candidate);
            return instanceRoot != null && _knownObjects.Contains(instanceRoot);
        }

        private IEnumerable<GameObject> FindObjects()
        {
            return _recordedScenes
                .SelectMany(scene => scene.GetRootGameObjects())
                .SelectMany(root => root.GetComponentsInChildren<Transform>(includeInactive: true))
                .Select(transform => transform.gameObject);
        }

        private static List<Scene> FindOpenScenes()
        {
            List<Scene> scenes = new();
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (scene.isLoaded)
                {
                    scenes.Add(scene);
                }
            }

            PrefabStage prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefabStage != null)
            {
                scenes.Add(prefabStage.scene);
            }

            return scenes;
        }

        private void Subscribe()
        {
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorSceneManager.newSceneCreated += OnNewSceneCreated;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
        }

        private void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (mode == OpenSceneMode.Single)
            {
                RecordAgain();
            }
        }

        private void OnNewSceneCreated(Scene scene, NewSceneSetup setup, NewSceneMode mode)
        {
            if (mode == NewSceneMode.Single)
            {
                RecordAgain();
            }
        }

        // Opening one scene in place of the others clears the Undo history, so nothing from before can be taken back.
        // What the command does to the new scene from here on still can.
        private void RecordAgain()
        {
            _openScenesWereReplaced = true;
            Record(FindOpenScenes());
        }

        // The reload stops the command for good and no one is left to end the watch, but the changes would stay.
        private void OnBeforeAssemblyReload()
        {
            End(CommandOutcome.Failed);
        }
    }
}
