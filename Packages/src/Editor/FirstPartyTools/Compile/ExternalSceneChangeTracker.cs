using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Tracks open Scene file snapshots so compile and hot-reload refresh can resolve external disk changes
    /// without Unity's native reload dialog.
    /// </summary>
    internal static class ExternalSceneChangeTracker
    {
        private const string SceneSnapshotsSessionStateKey =
            "io.github.hatayama.UnityCliLoop.ExternalSceneChangeTracker.SceneSnapshots";
        private static readonly Dictionary<string, (bool Exists, DateTime LastWriteTimeUtc, long Length)> SceneSnapshots =
            new Dictionary<string, (bool Exists, DateTime LastWriteTimeUtc, long Length)>(StringComparer.Ordinal);
        private static bool _initialized;

        public static void Initialize()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess())
            {
                return;
            }

            if (_initialized)
            {
                return;
            }

            ExternalAssetSnapshotSessionStore.RestoreOrRecordBaseline(
                SceneSnapshots,
                SessionState.GetString(SceneSnapshotsSessionStateKey, ""),
                RecordOpenSceneSnapshots);

            _initialized = true;
            EditorSceneManager.sceneOpened -= HandleSceneOpened;
            EditorSceneManager.sceneOpened += HandleSceneOpened;
            EditorSceneManager.sceneSaved -= HandleSceneSaved;
            EditorSceneManager.sceneSaved += HandleSceneSaved;
            EditorSceneManager.sceneClosed -= HandleSceneClosed;
            EditorSceneManager.sceneClosed += HandleSceneClosed;
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
        }

        public static (bool CanProceed, string Message, string[] ScenePaths) ResolveForCompile(
            bool reloadExternalSceneChanges)
        {
            Initialize();
            ExternalSceneChangeResolver resolver = new ExternalSceneChangeResolver(
                SceneSnapshots,
                GetOpenSceneStates,
                ReadAssetFileFingerprint,
                SaveDirtyOpenScenesBeforeReload,
                ReloadOpenSceneSetup);
            (bool CanProceed, string Message, string[] ScenePaths) result =
                resolver.ResolveExternalSceneChanges(reloadExternalSceneChanges);
            SaveSceneSnapshotsToSessionState();
            return result;
        }

        private static void HandleSceneOpened(Scene scene, OpenSceneMode mode)
        {
            RecordSceneSnapshot(scene);
        }

        private static void HandleSceneSaved(Scene scene)
        {
            RecordSceneSnapshot(scene);
        }

        private static void HandleSceneClosed(Scene scene)
        {
            if (!IsTrackableScene(scene))
            {
                return;
            }

            SceneSnapshots.Remove(NormalizeAssetPath(scene.path));
            SaveSceneSnapshotsToSessionState();
        }

        private static void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode)
            {
                return;
            }

            // A compile during Play also records Scenes loaded only at runtime. Kept past Play, such a
            // fingerprint would make a later Play's compile compare that Scene against stale file state
            // and treat it as externally changed.
            (string AssetPath, bool IsDirty)[] openScenes = GetOpenSceneStates();
            string[] openScenePaths = new string[openScenes.Length];
            for (int i = 0; i < openScenes.Length; i++)
            {
                openScenePaths[i] = openScenes[i].AssetPath;
            }

            string[] prunedScenePaths =
                ExternalSceneSnapshotPruner.RemoveSnapshotsForScenesNotOpen(SceneSnapshots, openScenePaths);
            if (prunedScenePaths.Length > 0)
            {
                SaveSceneSnapshotsToSessionState();
            }
        }

        private static void RecordOpenSceneSnapshots()
        {
            SceneSnapshots.Clear();
            (string AssetPath, bool IsDirty)[] scenes = GetOpenSceneStates();
            for (int i = 0; i < scenes.Length; i++)
            {
                SceneSnapshots[scenes[i].AssetPath] = ReadAssetFileFingerprint(scenes[i].AssetPath);
            }

            SaveSceneSnapshotsToSessionState();
        }

        private static void RecordSceneSnapshot(Scene scene)
        {
            if (RecordSceneSnapshotIfTrackable(scene))
            {
                SaveSceneSnapshotsToSessionState();
            }
        }

        private static bool RecordSceneSnapshotIfTrackable(Scene scene)
        {
            if (!IsTrackableScene(scene))
            {
                return false;
            }

            string assetPath = NormalizeAssetPath(scene.path);
            SceneSnapshots[assetPath] = ReadAssetFileFingerprint(assetPath);
            return true;
        }

        private static (string AssetPath, bool IsDirty)[] GetOpenSceneStates()
        {
            List<(string AssetPath, bool IsDirty)> scenes = new List<(string AssetPath, bool IsDirty)>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!IsTrackableScene(scene))
                {
                    continue;
                }

                scenes.Add((NormalizeAssetPath(scene.path), scene.isDirty));
            }

            return scenes.ToArray();
        }

        private static bool IsTrackableScene(Scene scene)
        {
            return scene.IsValid() &&
                   scene.isLoaded &&
                   !string.IsNullOrEmpty(scene.path) &&
                   scene.path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase);
        }

        private static (bool Exists, DateTime LastWriteTimeUtc, long Length) ReadAssetFileFingerprint(
            string assetPath)
        {
            Debug.Assert(!string.IsNullOrEmpty(assetPath), "assetPath must not be empty");

            string projectRoot = UnityCliLoopPathResolver.GetProjectRoot();
            string fullPath = Path.GetFullPath(Path.Combine(projectRoot, assetPath));
            FileInfo fileInfo = new FileInfo(fullPath);
            if (!fileInfo.Exists)
            {
                return (false, DateTime.MinValue, 0);
            }

            return (true, fileInfo.LastWriteTimeUtc, fileInfo.Length);
        }

        private static string[] SaveDirtyOpenScenesBeforeReload()
        {
            List<string> failedScenePaths = new List<string>();
            bool hasRecordedSceneSnapshot = false;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid() || !scene.isLoaded || !scene.isDirty)
                {
                    continue;
                }

                if (string.IsNullOrEmpty(scene.path) || !EditorSceneManager.SaveScene(scene))
                {
                    failedScenePaths.Add(GetSceneDisplayPath(scene));
                    continue;
                }

                hasRecordedSceneSnapshot = RecordSceneSnapshotIfTrackable(scene) || hasRecordedSceneSnapshot;
            }

            if (hasRecordedSceneSnapshot)
            {
                SaveSceneSnapshotsToSessionState();
            }

            return failedScenePaths.ToArray();
        }

        private static bool ReloadOpenSceneSetup(string[] changedScenePaths)
        {
            // Reload before import leaves the loaded scene tied to the stale import, so the next
            // AssetDatabase.Refresh raises Unity's "modified externally" dialog.
            Debug.Assert(changedScenePaths != null, "changedScenePaths must not be null");

            for (int i = 0; i < changedScenePaths.Length; i++)
            {
                AssetDatabase.ImportAsset(changedScenePaths[i], ImportAssetOptions.ForceSynchronousImport);
            }

            SceneSetup[] sceneSetup = EditorSceneManager.GetSceneManagerSetup();
            if (sceneSetup == null || sceneSetup.Length == 0)
            {
                return true;
            }

            EditorSceneManager.RestoreSceneManagerSetup(sceneSetup);
            RecordOpenSceneSnapshots();
            return true;
        }

        private static void SaveSceneSnapshotsToSessionState()
        {
            SessionState.SetString(
                SceneSnapshotsSessionStateKey,
                ExternalAssetSnapshotSessionStore.SerializeSnapshots(SceneSnapshots));
        }

        private static string NormalizeAssetPath(string assetPath)
        {
            Debug.Assert(!string.IsNullOrEmpty(assetPath), "assetPath must not be empty");
            return assetPath.Replace('\\', '/');
        }

        private static string GetSceneDisplayPath(Scene scene)
        {
            if (!string.IsNullOrEmpty(scene.path))
            {
                return NormalizeAssetPath(scene.path);
            }

            if (!string.IsNullOrEmpty(scene.name))
            {
                return scene.name;
            }

            return "Untitled scene";
        }
    }
}
