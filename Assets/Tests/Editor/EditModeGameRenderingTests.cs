#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.UIElements;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;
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
        private GameObject? _panelObject;
        private PanelSettings? _panelSettings;
        private EditorWindow? _gameView;
        private bool _leftStaleSize;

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
            UnityEngine.Object.DestroyImmediate(_gameView);
            if (_leftStaleSize)
            {
                _leftStaleSize = false;
                // Why restore: when the capture under test is broken, the stale size would stay for every later test.
                WindowlessPlayModeViewSize.ApplyForCurrentEditor(OffscreenGameRender.GetRenderSize());
            }

            UnityEngine.Object.DestroyImmediate(_panelObject);
            UnityEngine.Object.DestroyImmediate(_panelSettings);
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
            UnityEngine.UI.Image topHalf = CreateOverlayOnTopHalf(Color.red);

            await AssertCaptureAsync(Color.red, Color.blue);

            topHalf.color = Color.green;
            camera.backgroundColor = Color.red;

            await AssertCaptureAsync(Color.green, Color.red);
        }

        /// <summary>
        /// Verifies a UI Toolkit panel fits the image after a Game view of another size has closed.
        /// </summary>
        [Test]
        public async Task CaptureAsync_AfterAGameViewClosed_LaysPanelsOutForTheImage()
        {
            Assume.That(
                PlayModeViewSwitchBridge.GetMainViewKind(),
                Is.EqualTo(PlayModeViewKind.None),
                "needs an Editor with no Play Mode view open, such as a batch Editor");
            CreateCamera(Color.blue);
            Vector2 imageSize = GameViewCoordinateUtility.GetMainGameViewSize();
            CreatePanelOnTop(Color.green, imageSize.y / 2f);
            // Why three times the size: Unity squeezes a panel laid out for that size into the image, where an element half
            // the image's height then ends above the pixel that is checked.
            OpenAndCloseGameView(imageSize * 3f);

            await AssertCaptureAsync(Color.green, Color.blue);

            // Why check this too: only newer Unity versions lay panels out for the closed view, so on the others the
            // image alone would not show that the view is still remembered.
            Assert.That(PlayModeViewSwitchBridge.ForgetClosedMainView(), Is.False, "the capture must have forgotten the closed view");
        }

        // Why a view that is never shown: Unity counts a Game view from its creation, so the test needs no window on
        // the screen of the person running it.
        private void OpenAndCloseGameView(Vector2 size)
        {
            Type gameViewType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView");
            _gameView = (EditorWindow)ScriptableObject.CreateInstance(gameViewType);
            // Why written directly: a view takes its size, and gives it to Screen, only when it paints.
            using SerializedObject serializedView = new(_gameView);
            serializedView.FindProperty("m_TargetSize").vector2Value = size;
            serializedView.ApplyModifiedPropertiesWithoutUndo();
            _leftStaleSize = true;
            PlayModeDisplaySizeBridge.SetMainPlayModeViewSizeWithoutWindow(Vector2Int.RoundToInt(size));
            // Why read the kind: Unity remembers the main view only when asked for it.
            Assert.That(PlayModeViewSwitchBridge.GetMainViewKind(), Is.EqualTo(PlayModeViewKind.GameView));
            Assert.That(GameViewCoordinateUtility.GetMainGameViewSize(), Is.EqualTo(size));
            UnityEngine.Object.DestroyImmediate(_gameView);
        }

        private void CreatePanelOnTop(Color color, float heightInPixels)
        {
            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            _panelSettings.scale = 1f;
            _panelObject = new GameObject("EditModeRenderingPanel");
            // Why inactive at first: a document without panel settings logs a warning when it is enabled.
            _panelObject.SetActive(false);
            UIDocument document = _panelObject.AddComponent<UIDocument>();
            document.panelSettings = _panelSettings;
            _panelObject.SetActive(true);

            VisualElement top = new();
            top.style.height = heightInPixels;
            top.style.flexShrink = 0f;
            top.style.backgroundColor = color;
            document.rootVisualElement.Add(top);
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

        private UnityEngine.UI.Image CreateOverlayOnTopHalf(Color color)
        {
            _canvasObject = new GameObject("EditModeRenderingCanvas");
            Canvas canvas = _canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            GameObject imageObject = new("TopHalf");
            imageObject.transform.SetParent(_canvasObject.transform, false);
            UnityEngine.UI.Image image = imageObject.AddComponent<UnityEngine.UI.Image>();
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
