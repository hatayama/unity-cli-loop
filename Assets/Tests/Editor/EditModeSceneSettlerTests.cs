using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that a capture outside Play Mode finds the open scenes up to date. The tests edit a CanvasScaler, which hands
    /// its values to the canvas in an update of the scenes and does not tell Unity that one is due.
    /// </summary>
    public sealed class EditModeSceneSettlerTests
    {
        private const int TimeoutMilliseconds = 10000;

        private Canvas _canvas;
        private CanvasScaler _scaler;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject canvasObject = new GameObject("CanvasWithScaler", typeof(Canvas), typeof(CanvasScaler));
            _canvas = canvasObject.GetComponent<Canvas>();
            // Why: the scaler has no effect on a canvas that stands in the world, as a new one does.
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _scaler = canvasObject.GetComponent<CanvasScaler>();
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>
        /// Verifies an earlier edit has reached the scene before the wait for Editor ticks begins, so that scripts can react to
        /// it in these ticks.
        /// </summary>
        [UnityTest]
        public IEnumerator SettleAsync_AppliesAnEarlierEditBeforeItWaits()
        {
            _scaler.scaleFactor = 3f;

            Task<bool> settling = EditModeSceneSettler.SettleAsync(TimeoutMilliseconds, CancellationToken.None);
            float scaleAtTheStart = _canvas.scaleFactor;
            yield return WaitFor(settling);

            Assert.That(settling.Result, Is.True);
            Assert.That(scaleAtTheStart, Is.EqualTo(3f));
        }

        /// <summary>
        /// Verifies an edit that was made while the Editor ticks passed has reached the scene when the wait is over.
        /// </summary>
        [UnityTest]
        public IEnumerator SettleAsync_AppliesAnEditMadeWhileItWaits()
        {
            Task<bool> settling = EditModeSceneSettler.SettleAsync(TimeoutMilliseconds, CancellationToken.None);
            // Why a tick later: Unity's own update, which the wait asks for, has passed by then, so it cannot hand over the edit.
            yield return null;
            _scaler.scaleFactor = 3f;
            yield return WaitFor(settling);

            Assert.That(settling.Result, Is.True);
            Assert.That(_canvas.scaleFactor, Is.EqualTo(3f));
        }

        /// <summary>
        /// Verifies a request that was cancelled before it began updates nothing.
        /// </summary>
        [Test]
        public void SettleAsync_WhenAlreadyCancelled_LeavesTheSceneAlone()
        {
            _scaler.scaleFactor = 3f;

            Task<bool> settling = EditModeSceneSettler.SettleAsync(TimeoutMilliseconds, new CancellationToken(true));

            Assert.That(settling.IsCanceled, Is.True);
            Assert.That(_canvas.scaleFactor, Is.EqualTo(1f));
        }

        private static IEnumerator WaitFor(Task task)
        {
            while (!task.IsCompleted)
            {
                yield return null;
            }
        }
    }
}
