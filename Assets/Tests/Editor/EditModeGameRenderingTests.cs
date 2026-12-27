#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that a rendering screenshot outside Play Mode shows the game as the scene is now.
    /// </summary>
    public sealed class EditModeGameRenderingTests
    {
        private string _outputDirectory = "";
        private GameObject? _cameraObject;
        private GameObject? _canvasObject;

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("No camera renders without a graphics device.");
            }

            _outputDirectory = Path.Combine(
                Path.GetTempPath(),
                "uloop-screenshot-edit-mode-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_canvasObject);
            UnityEngine.Object.DestroyImmediate(_cameraObject);
            if (Directory.Exists(_outputDirectory))
            {
                Directory.Delete(_outputDirectory, true);
            }
        }

        /// <summary>
        /// Verifies the image has the Game view's size, is upright, draws the camera and overlay UI, and shows edits made
        /// right before each capture.
        /// </summary>
        [Test]
        public async Task CaptureAsync_OutsidePlayMode_ShowsTheSceneAsItIsNow()
        {
            Camera camera = CreateCamera(Color.blue);
            Image topHalf = CreateOverlayOnTopHalf(Color.red);

            await AssertCaptureAsync(Color.red, Color.blue);

            topHalf.color = Color.green;
            camera.backgroundColor = Color.red;

            await AssertCaptureAsync(Color.green, Color.red);
        }

        private async Task AssertCaptureAsync(Color expectedTop, Color expectedBottom)
        {
            ScreenshotSchema request = new()
            {
                CaptureMode = CaptureMode.rendering,
                OutputDirectory = _outputDirectory
            };
            ScreenshotResponse response = await UncanceledAwaits.AwaitValueAsync(
                new ScreenshotUseCase().CaptureAsync(request, CancellationToken.None));

            Assert.That(response.Screenshots.Count, Is.EqualTo(1), response.Message);
            Texture2D image = new(2, 2);
            try
            {
                image.LoadImage(File.ReadAllBytes(response.Screenshots[0].ImagePath));
                Vector2 gameViewSize = GameViewCoordinateUtility.GetMainGameViewSize();
                Assert.That(new Vector2(image.width, image.height), Is.EqualTo(gameViewSize));
                AssertColor(image.GetPixel(image.width / 2, image.height * 3 / 4), expectedTop);
                AssertColor(image.GetPixel(image.width / 2, image.height / 4), expectedBottom);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        // Why a tolerance: a color space conversion may round the last bits.
        private static void AssertColor(Color actual, Color expected)
        {
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(0.02f));
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(0.02f));
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(0.02f));
        }

        private Camera CreateCamera(Color background)
        {
            _cameraObject = new GameObject("EditModeRenderingCamera");
            Camera camera = _cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = background;
            camera.cullingMask = 0;
            camera.depth = 100f;
            return camera;
        }

        private Image CreateOverlayOnTopHalf(Color color)
        {
            _canvasObject = new GameObject("EditModeRenderingCanvas");
            Canvas canvas = _canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            GameObject imageObject = new("TopHalf");
            imageObject.transform.SetParent(_canvasObject.transform, false);
            Image image = imageObject.AddComponent<Image>();
            image.color = color;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return image;
        }
    }
}
