using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that the open scenes can be updated at once outside Play Mode.
    /// </summary>
    public sealed class SceneUpdateBridgeTests
    {
        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>
        /// Verifies the UI of a camera that was made just now is in the picture of the game after the call, without waiting for
        /// an update by Unity.
        /// </summary>
        [Test]
        public void UpdateOpenScenes_WithNewUiOfACamera_PutsItIntoThePictureOfTheGame()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("No camera renders without a graphics device.");
            }

            Camera camera = new GameObject("CameraWithUi").AddComponent<Camera>();
            GameObject canvasObject = new GameObject("UiOfTheCamera", typeof(Canvas), typeof(Image));
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvasObject.GetComponent<Image>().color = Color.magenta;

            SceneUpdateBridge.UpdateOpenScenes();

            // Why a tolerance: a render pipeline may round the last bits of a color.
            Color center = ReadCenterOfTheGame();
            Assert.That(center.r, Is.EqualTo(1f).Within(0.02f));
            Assert.That(center.g, Is.EqualTo(0f).Within(0.02f));
            Assert.That(center.b, Is.EqualTo(1f).Within(0.02f));
        }

        /// <summary>
        /// Verifies an edit that does not tell Unity that an update is due reaches the scene too.
        /// </summary>
        [Test]
        public void UpdateOpenScenes_WhenUnityKnowsOfNoChange_UpdatesAllTheSame()
        {
            GameObject canvasObject = new GameObject("CanvasWithScaler", typeof(Canvas), typeof(CanvasScaler));
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Why once before the edit: the new objects make an update due, and this one takes care of them.
            SceneUpdateBridge.UpdateOpenScenes();
            canvasObject.GetComponent<CanvasScaler>().scaleFactor = 3f;

            SceneUpdateBridge.UpdateOpenScenes();

            Assert.That(canvas.scaleFactor, Is.EqualTo(3f));
        }

        private static Color ReadCenterOfTheGame()
        {
            RenderTexture picture;
            using (OffscreenViewPaint paint = new OffscreenViewPaint())
            {
                picture = OffscreenGameRender.RenderToTemporary(paint);
            }

            Texture2D copy = null;
            try
            {
                copy = EditorWindowCaptureUtility.ReadPlayModeViewTexture(picture, 1f);
                return copy.GetPixel(copy.width / 2, copy.height / 2);
            }
            finally
            {
                Object.DestroyImmediate(copy);
                OffscreenGameRender.Release(picture);
            }
        }
    }
}
