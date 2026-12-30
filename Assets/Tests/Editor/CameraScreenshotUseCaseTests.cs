using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

#if ULOOP_HAS_URP
using UnityEngine.Rendering.Universal;
#endif

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the capture of one camera from the request to the file: which camera it takes, what it answers, and that a
    /// request it cannot fulfil draws and writes nothing.
    /// </summary>
    public sealed class CameraScreenshotUseCaseTests
    {
        private string _outputDirectory;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _outputDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_outputDirectory);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.Delete(_outputDirectory, true);
        }

        /// <summary>
        /// Verifies the named camera is drawn at the Game view's size and saved as one PNG that is named after it.
        /// </summary>
        [Test]
        public void CaptureAsync_WithTheNameOfOneCamera_SavesItsPicture()
        {
            CreateCamera("Main Camera", null);
            Camera minimap = CreateCamera("MinimapCamera", new GameObject("Rig").transform);
            RecordingRenderer renderer = new();

            ScreenshotResponse response = Capture(renderer, CreateRequest("MinimapCamera"));

            Assert.That(response.Success, Is.True);
            Assert.That(renderer.Camera, Is.SameAs(minimap));
            Assert.That(renderer.GameViewSize, Is.EqualTo(OffscreenGameRender.GetRenderSize()));
            Assert.That(renderer.Image == null, Is.True, "the drawn texture must be destroyed");
            Assert.That(response.ResolvedCaptureMode, Is.EqualTo("camera"));
            Assert.That(response.Message, Is.EqualTo("Captured camera \"Rig/MinimapCamera\"."));
            Assert.That(response.Screenshots.Count, Is.EqualTo(1));
            ScreenshotInfo info = response.Screenshots[0];
            Assert.That(new Vector2Int(info.Width, info.Height), Is.EqualTo(new Vector2Int(8, 4)));
            Assert.That(File.Exists(info.ImagePath), Is.True);
            Assert.That(Path.GetFileName(info.ImagePath), Does.StartWith("Camera_MinimapCamera_"));
            Assert.That(info.ImageCoordinateSystem, Is.EqualTo("top-left-camera-image"));
            Assert.That(info.ScreenshotToInputFormula, Does.StartWith("unavailable"));
        }

        /// <summary>
        /// Verifies a camera on an inactive GameObject is taken as well, and the answer says that the game does not show it.
        /// </summary>
        [Test]
        public void CaptureAsync_WithACameraThatIsOff_CapturesItAndSaysSo()
        {
            CreateCamera("CutsceneCamera", null).gameObject.SetActive(false);

            ScreenshotResponse response = Capture(new RecordingRenderer(), CreateRequest("CutsceneCamera"));

            Assert.That(response.Success, Is.True);
            Assert.That(response.Message, Does.Contain("The game does not show this picture now."));
        }

        /// <summary>
        /// Verifies a name that two cameras have draws neither, and the values in the answer capture each of them.
        /// </summary>
        [Test]
        public void CaptureAsync_WithANameOfTwoCameras_CapturesNoneUntilTheCallerChooses()
        {
            CreateCamera("HudCamera", new GameObject("A").transform);
            Camera second = CreateCamera("HudCamera", new GameObject("B").transform);
            RecordingRenderer renderer = new();

            ScreenshotResponse refused = Capture(renderer, CreateRequest("HudCamera"));

            AssertNothingCaptured(refused, renderer);
            Assert.That(refused.Message, Does.Contain("\"A/HudCamera\"").And.Contain("\"B/HudCamera\""));

            ScreenshotResponse chosen = Capture(renderer, CreateRequest("B/HudCamera"));

            Assert.That(chosen.Success, Is.True);
            Assert.That(renderer.Camera, Is.SameAs(second));
        }

        /// <summary>
        /// Verifies a value of no camera lists the cameras there are.
        /// </summary>
        [Test]
        public void CaptureAsync_WithAnUnknownName_ListsTheCameras()
        {
            CreateCamera("Main Camera", null);
            RecordingRenderer renderer = new();

            ScreenshotResponse response = Capture(renderer, CreateRequest("Boss"));

            AssertNothingCaptured(response, renderer);
            Assert.That(response.Message, Does.Contain("\"Main Camera\""));
        }

        /// <summary>
        /// Verifies the camera is looked up after the scene was brought up to date, so one that appears meanwhile counts.
        /// </summary>
        [Test]
        public void CaptureAsync_LooksForTheCameraInTheSettledScene()
        {
            Task<bool> CreateCameraMeanwhile(CancellationToken ct)
            {
                CreateCamera("LateCamera", null);
                return Task.FromResult(true);
            }

            ScreenshotResponse response = Run(
                new CameraScreenshotUseCase(new RecordingRenderer(), CreateCameraMeanwhile, () => false),
                CreateRequest("LateCamera"));

            Assert.That(response.Success, Is.True);
        }

        /// <summary>
        /// Verifies a scene that does not come up to date in time gives a timeout instead of an old picture.
        /// </summary>
        [Test]
        public void CaptureAsync_WhenTheSceneDoesNotSettle_TimesOut()
        {
            CreateCamera("Main Camera", null);
            RecordingRenderer renderer = new();

            ScreenshotResponse response = Run(
                new CameraScreenshotUseCase(renderer, _ => Task.FromResult(false), () => false),
                CreateRequest("Main Camera"));

            AssertNothingCaptured(response, renderer);
            Assert.That(response.TimedOut, Is.True);
        }

        /// <summary>
        /// Verifies an Editor without a graphics device gives the answer a rendering capture gives there.
        /// </summary>
        [Test]
        public void CaptureAsync_WithoutAGraphicsDevice_SaysHowToGetOne()
        {
            CreateCamera("Main Camera", null);
            RecordingRenderer renderer = new();

            ScreenshotResponse response = Run(
                new CameraScreenshotUseCase(renderer, _ => Task.FromResult(true), () => true),
                CreateRequest("Main Camera"));

            AssertNothingCaptured(response, renderer);
            Assert.That(response.Message, Is.EqualTo(OffscreenGameRender.NoGraphicsDeviceMessage));
        }

        /// <summary>
        /// Verifies a camera that nothing was drawn for gives a failure instead of an empty image.
        /// </summary>
        [Test]
        public void CaptureAsync_WhenNothingIsDrawn_FailsWithoutAFile()
        {
            CreateCamera("Main Camera", null);
            RecordingRenderer renderer = new() { DrawsNothing = true };

            ScreenshotResponse response = Capture(renderer, CreateRequest("Main Camera"));

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.Contain("Nothing was drawn for camera \"Main Camera\""));
            Assert.That(Directory.GetFiles(_outputDirectory), Is.Empty);
        }

        /// <summary>
        /// Verifies a refused combination of options stops before the scene is touched.
        /// </summary>
        [Test]
        public void CaptureAsync_WithARefusedOption_TouchesNothing()
        {
            CreateCamera("Main Camera", null);
            RecordingRenderer renderer = new();
            ScreenshotSchema request = CreateRequest("Main Camera");
            request.AnnotateElements = true;

            Task<ScreenshotResponse> task = CreateUseCase(renderer).CaptureAsync(request, CancellationToken.None);

            Assert.That(task.Exception?.InnerException, Is.TypeOf<UnityCliLoopToolParameterValidationException>());
            Assert.That(renderer.Camera == null, Is.True);
        }

        /// <summary>
        /// Verifies ResolutionScale shrinks the picture after it was drawn, and the larger one is destroyed.
        /// </summary>
        [Test]
        public void CaptureAsync_WithHalfResolutionScale_HalvesTheImage()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("Resolution scaling blits on the GPU; skipped on the Null device.");
            }

            CreateCamera("Main Camera", null);
            RecordingRenderer renderer = new();
            ScreenshotSchema request = CreateRequest("Main Camera");
            request.ResolutionScale = 0.5f;

            ScreenshotResponse response = Capture(renderer, request);

            ScreenshotInfo info = response.Screenshots[0];
            Assert.That(new Vector2Int(info.Width, info.Height), Is.EqualTo(new Vector2Int(4, 2)));
            Assert.That(renderer.Image == null, Is.True, "the drawn texture must be destroyed");
        }

        /// <summary>
        /// Verifies no picture in a folder the caller chose is deleted, however many there are. Only the default folder keeps
        /// no more than the newest ones.
        /// </summary>
        [Test]
        public void CaptureAsync_IntoAFolderOfTheCaller_DeletesNothingThere()
        {
            CreateCamera("Main Camera", null);
            string[] old = Enumerable.Range(1, 30).Select(number => Path.Combine(_outputDirectory, $"Old{number}.png")).ToArray();
            foreach (string path in old)
            {
                File.WriteAllText(path, "");
            }

            ScreenshotResponse response = Capture(new RecordingRenderer(), CreateRequest("Main Camera"));

            Assert.That(
                Directory.GetFiles(_outputDirectory),
                Is.EquivalentTo(old.Append(response.Screenshots[0].ImagePath)));
        }

        /// <summary>
        /// Verifies the answer tells of cameras that are left out only for a camera that does not clear their picture, which
        /// only the Built-in pipeline lets it do.
        /// </summary>
        [TestCase(CameraClearFlags.Depth, true, true)]
        [TestCase(CameraClearFlags.Nothing, true, true)]
        [TestCase(CameraClearFlags.Skybox, true, false)]
        [TestCase(CameraClearFlags.SolidColor, true, false)]
        [TestCase(CameraClearFlags.Depth, false, false)]
        [TestCase(CameraClearFlags.Nothing, false, false)]
        public void CaptureAsync_TellsOfOtherCamerasOnlyWhereTheirPictureStays(
            CameraClearFlags clearFlags, bool inBuiltInPipeline, bool expected)
        {
            if (!inBuiltInPipeline && GraphicsSettings.currentRenderPipeline == null)
            {
                Assert.Ignore("This project has no other pipeline.");
            }

            using RenderPipelineScope scope = new(inBuiltInPipeline ? null : GraphicsSettings.currentRenderPipeline);
            CreateCamera("WeaponCamera", null).clearFlags = clearFlags;

            ScreenshotResponse response = Capture(new RecordingRenderer(), CreateRequest("WeaponCamera"));

            Assert.That(response.Message.Contains("The game draws it over other cameras"), Is.EqualTo(expected));
        }

#if ULOOP_HAS_URP
        /// <summary>
        /// Verifies a camera that URP draws only on top of others is not drawn, and the answer names the camera that shows it
        /// but not one that does not.
        /// </summary>
        [Test]
        public void CaptureAsync_WithAnOverlayCamera_NamesTheBaseCameraThatShowsIt()
        {
            if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset)
            {
                Assert.Ignore("Only URP has Overlay cameras.");
            }

            Camera overlay = CreateCamera("UICamera", null);
            overlay.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
            CreateCamera("Main Camera", null).GetUniversalAdditionalCameraData().cameraStack.Add(overlay);
            CreateCamera("MinimapCamera", null).GetUniversalAdditionalCameraData();
            CreateCamera("PlainCamera", null);
            RecordingRenderer renderer = new();

            ScreenshotResponse response = Capture(renderer, CreateRequest("UICamera"));

            AssertNothingCaptured(response, renderer);
            Assert.That(response.Message, Does.Contain("It is part of the picture of \"Main Camera\"."));
        }
#endif

        private void AssertNothingCaptured(ScreenshotResponse response, RecordingRenderer renderer)
        {
            Assert.That(response.Success, Is.False);
            Assert.That(response.Screenshots, Is.Empty);
            Assert.That(renderer.Camera == null, Is.True, "no camera must be drawn");
            Assert.That(Directory.GetFiles(_outputDirectory), Is.Empty);
        }

        private static ScreenshotResponse Capture(RecordingRenderer renderer, ScreenshotSchema request)
        {
            return Run(CreateUseCase(renderer), request);
        }

        private static ScreenshotResponse Run(CameraScreenshotUseCase useCase, ScreenshotSchema request)
        {
            Task<ScreenshotResponse> task = useCase.CaptureAsync(request, CancellationToken.None);
            // The scene settles at once here, so nothing is left to wait for.
            Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            return task.Result;
        }

        private static CameraScreenshotUseCase CreateUseCase(RecordingRenderer renderer)
        {
            return new CameraScreenshotUseCase(renderer, _ => Task.FromResult(true), () => false);
        }

        private ScreenshotSchema CreateRequest(string camera)
        {
            return new ScreenshotSchema { Camera = camera, OutputDirectory = _outputDirectory };
        }

        private static Camera CreateCamera(string name, Transform parent)
        {
            GameObject cameraObject = new(name);
            cameraObject.transform.SetParent(parent);
            return cameraObject.AddComponent<Camera>();
        }

        /// <summary>
        /// Stands in for the GPU renderer and remembers what it was asked to draw.
        /// </summary>
        private sealed class RecordingRenderer : ISceneCameraRenderer
        {
            public bool DrawsNothing { get; set; }
            public Camera Camera { get; private set; }
            public Vector2Int GameViewSize { get; private set; }
            public Texture2D Image { get; private set; }

            public Texture2D Render(Camera camera, Vector2Int gameViewSize)
            {
                Camera = camera;
                GameViewSize = gameViewSize;
                Image = DrawsNothing ? null : new Texture2D(8, 4, TextureFormat.RGB24, false);
                return Image;
            }
        }
    }
}
