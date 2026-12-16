#if ULOOP_HAS_INPUT_SYSTEM
using System.Collections;
using System.IO;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Runtime;
using io.github.hatayama.UnityCliLoop.Tests.Demo;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Test fixture that verifies Input Replay Verification 2 E behavior.
    /// </summary>
    public class InputReplayVerificationE2ETests
    {
        private const string SCENE_PATH = "Assets/Scenes/InputReplayVerificationScene.unity";
        private const string FIXTURE_DIR = "Assets/Tests/PlayMode/Fixtures/InputReplayVerificationScene";

        // Why far longer than the recording: the replay advances by frames, so on a machine that renders in software it
        // took three times the recorded time. The limit only has to end a replay that never completes.
        private const float REPLAY_TIMEOUT_SECONDS = 120f;

        private bool _replayCompleted;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _replayCompleted = false;
            CleanupOverlayCanvases();
            InputReplayer.AddReplayCompletedHandler(OnReplayCompleted);

            AsyncOperation loadOp = EditorSceneManager.LoadSceneAsyncInPlayMode(
                SCENE_PATH,
                new LoadSceneParameters(LoadSceneMode.Single));

            while (!loadOp.isDone)
            {
                yield return null;
            }

            // EditorBridge [InitializeOnLoad] subscribes on the first frame after load;
            // second yield ensures its event hooks are active before replay starts.
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputReplayer.RemoveReplayCompletedHandler(OnReplayCompleted);

            if (InputReplayer.IsReplaying)
            {
                InputReplayer.StopReplay();
            }

            CleanupLogFile(Path.Combine(
                ReplayVerificationControllerBase.LOG_OUTPUT_DIR,
                ReplayVerificationControllerBase.RECORDING_LOG_FILE));
            CleanupLogFile(Path.Combine(
                ReplayVerificationControllerBase.LOG_OUTPUT_DIR,
                ReplayVerificationControllerBase.REPLAY_LOG_FILE));
            CleanupOverlayCanvases();

            yield return PlayModeTestSceneCleanup.ReplaceWithEmptyScene(SCENE_PATH);
            yield return null;
        }

        [UnityTest]
        public IEnumerator StartReplay_WithShowOverlay_Should_CreateOverlayCanvas()
        {
            // Verifies direct input replay creates the shared overlay prefab when overlays are enabled.
            string fixtureRecordingJson = Path.Combine(FIXTURE_DIR, "recording.json");

            Assert.IsTrue(File.Exists(fixtureRecordingJson),
                $"Fixture recording JSON not found: {fixtureRecordingJson}");

            InputRecordingData recordingData = InputRecordingFileHelper.Load(fixtureRecordingJson);
            Debug.Assert(recordingData != null, $"Failed to load fixture: {fixtureRecordingJson}");

            InputReplayer.StartReplay(recordingData, loop: false, showOverlay: true);

            yield return null;
            yield return null;

            InputVisualizationCanvas canvas =
                Object.FindAnyObjectByType<InputVisualizationCanvas>();
            Assert.IsNotNull(canvas, "InputVisualizationCanvas must exist when replay overlay is enabled.");

            ReplayInputOverlay replayOverlay = canvas.ReplayInputOverlay;
            Assert.IsNotNull(replayOverlay, "ReplayInputOverlay must exist on the visualization canvas.");

            CanvasGroup replayCanvasGroup = replayOverlay.GetComponent<CanvasGroup>();
            Assert.IsNotNull(replayCanvasGroup, "ReplayInputOverlay must include a CanvasGroup.");
            Assert.Greater(replayCanvasGroup.alpha, 0f, "ReplayInputOverlay should be visible while replay is active.");
        }

        [UnityTest]
        public IEnumerator Replay_Should_ProduceIdenticalEventLog()
        {
            string fixtureRecordingJson = Path.Combine(FIXTURE_DIR, "recording.json");
            string fixtureExpectedLog = Path.Combine(FIXTURE_DIR, "expected-event-log.txt");

            Assert.IsTrue(File.Exists(fixtureRecordingJson),
                $"Fixture recording JSON not found: {fixtureRecordingJson}");
            Assert.IsTrue(File.Exists(fixtureExpectedLog),
                $"Fixture expected event log not found: {fixtureExpectedLog}");

            // OnCompareLogs() expects recording-event-log.txt to already exist as golden reference
            string targetRecordingLogPath = Path.Combine(
                ReplayVerificationControllerBase.LOG_OUTPUT_DIR,
                ReplayVerificationControllerBase.RECORDING_LOG_FILE);
            Directory.CreateDirectory(ReplayVerificationControllerBase.LOG_OUTPUT_DIR);
            File.Copy(fixtureExpectedLog, targetRecordingLogPath, true);

            InputRecordingData recordingData = InputRecordingFileHelper.Load(fixtureRecordingJson);
            Debug.Assert(recordingData != null, $"Failed to load fixture: {fixtureRecordingJson}");

            InputReplayer.StartReplay(recordingData, loop: false, showOverlay: false);

            float timeoutAt = Time.realtimeSinceStartup + REPLAY_TIMEOUT_SECONDS;
            yield return new WaitUntil(() =>
                _replayCompleted || Time.realtimeSinceStartup >= timeoutAt);

            Assert.IsTrue(_replayCompleted,
                $"Replay did not complete within {REPLAY_TIMEOUT_SECONDS}s");

            // OnCompareLogs runs synchronously inside ReplayCompleted but
            // LastComparisonDiffCount must be read after the event dispatch completes.
            yield return null;

            ReplayVerificationControllerBase controller =
                Object.FindAnyObjectByType<ReplayVerificationControllerBase>();
            Assert.IsNotNull(controller, "Scene must contain a ReplayVerificationControllerBase");
            Assert.AreEqual(0, controller.LastComparisonDiffCount,
                $"Replay event log should match expected. Diff count: {controller.LastComparisonDiffCount}");
        }

        private void OnReplayCompleted()
        {
            _replayCompleted = true;
        }

        private static void CleanupLogFile(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        private static void CleanupOverlayCanvases()
        {
            InputVisualizationCanvas[] canvases =
                Object.FindObjectsByType<InputVisualizationCanvas>(FindObjectsSortMode.None);
            for (int i = 0; i < canvases.Length; i++)
            {
                Object.DestroyImmediate(canvases[i].gameObject);
            }
        }
    }
}
#endif
