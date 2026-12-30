using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

#if ULOOP_HAS_URP
using UnityEngine.Rendering.Universal;
#endif

using Object = UnityEngine.Object;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that one camera is drawn the way the game shows it, whether the game draws it now or not, and that the
    /// capture leaves the camera and the render state as they were.
    /// </summary>
    public sealed class SceneCameraRendererTests
    {
        private static readonly Vector2Int GameViewSize = new(64, 48);

        private readonly List<Object> _created = new();

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object created in _created.Where(created => created != null))
            {
                Object.DestroyImmediate(created);
            }

            _created.Clear();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>
        /// Verifies a camera that the game does not draw now is drawn all the same: a disabled one and one on an inactive
        /// GameObject.
        /// </summary>
        [TestCase(true, true)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        public void Render_DrawsTheCameraWhetherItIsOnOrOff(bool enabled, bool active)
        {
            IgnoreWithoutARealGpu();
            Camera camera = CreateSolidColorCamera(Color.green);
            camera.enabled = enabled;
            camera.gameObject.SetActive(active);

            Texture2D image = Render(camera);

            Assert.That(new Vector2Int(image.width, image.height), Is.EqualTo(GameViewSize));
            Assert.That(image.GetPixels32().Distinct(), Is.EqualTo(new[] { new Color32(0, 255, 0, 255) }));
        }

        /// <summary>
        /// Verifies a camera with a part of the screen gives only that part, filled by its picture to the edges.
        /// </summary>
        [Test]
        public void Render_WithAPartialViewport_GivesOnlyThatPart()
        {
            IgnoreWithoutARealGpu();
            Camera camera = CreateSolidColorCamera(Color.green);
            camera.rect = new Rect(0.5f, 0.25f, 0.5f, 0.5f);

            Texture2D image = Render(camera);

            Assert.That(new Vector2Int(image.width, image.height), Is.EqualTo(new Vector2Int(32, 24)));
            Assert.That(image.GetPixels32().Distinct(), Is.EqualTo(new[] { new Color32(0, 255, 0, 255) }));
        }

        /// <summary>
        /// Verifies a camera that draws into a texture gives a picture of that texture's size.
        /// </summary>
        [Test]
        public void Render_WithATargetTexture_TakesItsSize()
        {
            IgnoreWithoutARealGpu();
            Camera camera = CreateSolidColorCamera(Color.green);
            camera.targetTexture = Keep(new RenderTexture(40, 20, 24));

            Texture2D image = Render(camera);

            Assert.That(new Vector2Int(image.width, image.height), Is.EqualTo(new Vector2Int(40, 20)));
        }

        /// <summary>
        /// Verifies a camera whose texture holds only depth is drawn in colors all the same.
        /// </summary>
        [TestCase(RenderTextureFormat.Depth)]
        [TestCase(RenderTextureFormat.Shadowmap)]
        public void Render_WithADepthOnlyTargetTexture_GivesColors(RenderTextureFormat format)
        {
            IgnoreWithoutARealGpu();
            Camera camera = CreateSolidColorCamera(Color.green);
            camera.targetTexture = Keep(new RenderTexture(40, 20, 24, format));

            Texture2D image = Render(camera);

            Assert.That(new Vector2Int(image.width, image.height), Is.EqualTo(new Vector2Int(40, 20)));
            Assert.That(image.GetPixels32().Distinct(), Is.EqualTo(new[] { new Color32(0, 255, 0, 255) }));
        }

        /// <summary>
        /// Verifies something translucent is drawn over black exactly once for a camera that does not clear the picture: as
        /// for one that clears it to black.
        /// </summary>
        [TestCase(CameraClearFlags.Depth)]
        [TestCase(CameraClearFlags.Nothing)]
        public void Render_WithACameraThatDoesNotClear_DrawsTranslucentThingsOnce(CameraClearFlags clearFlags)
        {
            IgnoreWithoutARealGpu();
            Camera camera = CreateSolidColorCamera(Color.black);
            CreateQuad(camera, 2f, new Color(1f, 1f, 1f, 0.5f), true);
            Color32[] overBlack = Render(camera).GetPixels32();

            camera.clearFlags = clearFlags;
            Color32[] captured = Render(camera).GetPixels32();

            Assert.That(overBlack.Distinct().Count(), Is.GreaterThan(1), "the square is in the picture");
            Assert.That(FindLargestDifference(overBlack, captured), Is.LessThanOrEqualTo(1));
        }

        /// <summary>
        /// Verifies the picture is the one the game shows, also where colors brighter than white are drawn over: they are
        /// lost when the camera draws into an ordinary texture.
        /// </summary>
        [Test]
        public void Render_GivesTheSamePictureAsTheGame()
        {
            IgnoreWithoutARealGpu();
            Camera camera = CreateSolidColorCamera(Color.black);
            CreateQuad(camera, 3f, new Color(4f, 2f, 1f, 1f), false);
            CreateQuad(camera, 2f, new Color(0f, 0f, 0f, 0.5f), true);
            Vector2Int size = OffscreenGameRender.GetRenderSize();

            Color32[] shown = ReadGame(size);
            Color32[] captured = Keep(new SceneCameraRenderer().Render(camera, size)).GetPixels32();

            Assert.That(shown.Distinct().Count(), Is.GreaterThan(1), "the game shows more than one color");
            Assert.That(FindLargestDifference(shown, captured), Is.LessThanOrEqualTo(3));
        }

        /// <summary>
        /// Verifies the camera, the render state and the scene are left as they were, also when the drawing fails halfway.
        /// </summary>
        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(true, true)]
        [TestCase(false, true)]
        public void Render_LeavesEverythingAsItWas(bool writesSrgb, bool fails)
        {
            IgnoreWithoutARealGpu();
            Camera camera = CreateSolidColorCamera(Color.green);
            RenderTexture ownTarget = Keep(new RenderTexture(40, 20, 24));
            RenderTexture callerTarget = Keep(new RenderTexture(8, 8, 24));
            Rect viewport = new(0.5f, 0f, 0.5f, 1f);
            camera.targetTexture = ownTarget;
            camera.rect = viewport;
            bool allowedAsync = ShaderUtil.allowAsyncCompilation;
            bool wroteSrgb = GL.sRGBWrite;
            RenderTexture previousActive = RenderTexture.active;
            Camera.CameraCallback previousListeners = Camera.onPostRender;
            try
            {
                RenderTexture.active = callerTarget;
                ShaderUtil.allowAsyncCompilation = true;
                GL.sRGBWrite = writesSrgb;

                if (fails)
                {
                    RenderWithAFailingCanvas(camera);
                }
                else
                {
                    Render(camera);
                }

                Assert.That(RenderTexture.active, Is.SameAs(callerTarget));
                Assert.That(ShaderUtil.allowAsyncCompilation, Is.True);
                Assert.That(GL.sRGBWrite, Is.EqualTo(writesSrgb));
                Assert.That(Camera.onPostRender, Is.EqualTo(previousListeners));
                Assert.That(camera.targetTexture, Is.SameAs(ownTarget));
                Assert.That(camera.rect, Is.EqualTo(viewport));
                Assert.That(camera.gameObject.scene.isDirty, Is.False);
            }
            finally
            {
                RenderTexture.active = previousActive;
                ShaderUtil.allowAsyncCompilation = allowedAsync;
                GL.sRGBWrite = wroteSrgb;
            }
        }

        /// <summary>
        /// Verifies the camera keeps its background color when the pipeline writes another one while it draws, as URP does
        /// for a camera with MSAA.
        /// </summary>
        [Test]
        public void Render_WhenThePipelineWritesToTheCamera_PutsTheColorBack()
        {
            IgnoreWithoutARealGpu();
            Camera camera = CreateSolidColorCamera(Color.green);
            void WriteBuiltIn(Camera drawn) => drawn.backgroundColor = Color.black;
            void WritePipeline(ScriptableRenderContext context, Camera drawn) => drawn.backgroundColor = Color.black;
            Camera.onPreRender += WriteBuiltIn;
            RenderPipelineManager.beginCameraRendering += WritePipeline;
            try
            {
                Render(camera);
            }
            finally
            {
                Camera.onPreRender -= WriteBuiltIn;
                RenderPipelineManager.beginCameraRendering -= WritePipeline;
            }

            Assert.That(camera.backgroundColor, Is.EqualTo(Color.green));
        }

        /// <summary>
        /// Verifies a camera whose part of the screen lies outside the screen, or has no size, gives no picture instead of an
        /// empty one.
        /// </summary>
        [TestCase(1f, 0f, 1f, 1f)]
        [TestCase(0.5f, 0f, -0.5f, 1f)]
        [TestCase(0f, 0.5f, 1f, -0.5f)]
        public void Render_WithAnEmptyViewport_GivesNothing(float x, float y, float width, float height)
        {
            Camera camera = CreateSolidColorCamera(Color.green);
            camera.rect = new Rect(x, y, width, height);

            Assert.That(new SceneCameraRenderer().Render(camera, GameViewSize), Is.Null);
        }

#if ULOOP_HAS_URP
        /// <summary>
        /// Verifies a camera that URP draws only on top of another one gives no picture instead of a black one.
        /// </summary>
        [Test]
        public void Render_WithAnOverlayCamera_GivesNothing()
        {
            FindUrpOrIgnore();
            Camera camera = CreateSolidColorCamera(Color.green);
            camera.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;

            Assert.That(new SceneCameraRenderer().Render(camera, GameViewSize), Is.Null);
        }

        /// <summary>
        /// Verifies edges are as smooth as in the game when the quality settings hold another sample count than URP, which
        /// happens when a game changes the setting of URP while it runs.
        /// </summary>
        [TestCase(4, 0)]
        [TestCase(1, 4)]
        public void Render_InUrp_SmoothsTheEdgesLikeTheGame(int urpSamples, int qualitySamples)
        {
            UniversalRenderPipelineAsset pipeline = FindUrpOrIgnore();
            Camera camera = CreateSolidColorCamera(Color.black);
            camera.GetUniversalAdditionalCameraData();

            AssertHasTheEdgesOfTheGame(camera, pipeline, urpSamples, qualitySamples);
        }

        /// <summary>
        /// Verifies edges stay as hard as in the game where URP does not smooth them: for a camera that forbids it, with a
        /// renderer that cannot do it, and, before Unity 6, for a camera without URP's own component.
        /// </summary>
        [TestCase(false, true, true)]
        [TestCase(true, false, true)]
        [TestCase(true, true, false)]
        public void Render_InUrpWithoutMsaa_KeepsTheEdgesHard(bool hasUrpData, bool cameraAllowsMsaa, bool rendererHasMsaa)
        {
            UniversalRenderPipelineAsset pipeline = FindUrpOrIgnore();
            Camera camera = CreateSolidColorCamera(Color.black);
            camera.allowMSAA = cameraAllowsMsaa;
            if (hasUrpData)
            {
                camera.GetUniversalAdditionalCameraData();
            }

            ScriptableRenderer.RenderingFeatures features = pipeline.scriptableRenderer.supportedRenderingFeatures;
            bool hadMsaa = features.msaa;
            features.msaa = rendererHasMsaa;
            try
            {
                AssertHasTheEdgesOfTheGame(camera, pipeline, 4, 4);
            }
            finally
            {
                features.msaa = hadMsaa;
            }
        }

        private static UniversalRenderPipelineAsset FindUrpOrIgnore()
        {
            IgnoreWithoutARealGpu();
            UniversalRenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline == null)
            {
                Assert.Ignore("This is about a rule of URP.");
            }

            return pipeline;
        }

        private void AssertHasTheEdgesOfTheGame(
            Camera camera, UniversalRenderPipelineAsset pipeline, int urpSamples, int qualitySamples)
        {
            CreateQuad(camera, 3f, Color.white, false).transform.Rotate(0f, 0f, 20f);
            Vector2Int size = OffscreenGameRender.GetRenderSize();
            int previousUrpSamples = pipeline.msaaSampleCount;
            int previousQualitySamples = QualitySettings.antiAliasing;
            try
            {
                pipeline.msaaSampleCount = urpSamples;
                QualitySettings.antiAliasing = qualitySamples;

                Color32[] shown = ReadGame(size);
                Color32[] captured = Keep(new SceneCameraRenderer().Render(camera, size)).GetPixels32();

                Assert.That(shown.Distinct().Count(), Is.GreaterThan(1), "the square is in the picture");
                Assert.That(FindLargestDifference(shown, captured), Is.LessThanOrEqualTo(3));
            }
            finally
            {
                pipeline.msaaSampleCount = previousUrpSamples;
                QualitySettings.antiAliasing = previousQualitySamples;
            }
        }
#endif

        /// <summary>
        /// Verifies the size of a part of the screen is the one Unity gives a camera with that part.
        /// </summary>
        [TestCase(0f, 0f, 1f, 1f)]
        [TestCase(0.5f, 0.25f, 0.5f, 0.5f)]
        [TestCase(0.333f, 0.1f, 0.333f, 0.77f)]
        [TestCase(-0.25f, 0.5f, 0.75f, 0.75f)]
        [TestCase(0.5f, 0f, -0.5f, 1f)]
        public void CalculateImageSize_MatchesTheSizeUnityGivesTheCamera(float x, float y, float width, float height)
        {
            Camera camera = CreateSolidColorCamera(Color.green);
            Vector2Int frame = new(641, 359);
            camera.targetTexture = Keep(new RenderTexture(frame.x, frame.y, 24));
            camera.rect = new Rect(x, y, width, height);

            Vector2Int size = SceneCameraRenderer.CalculateImageSize(camera.rect, frame);

            Assert.That(size, Is.EqualTo(new Vector2Int(camera.pixelWidth, camera.pixelHeight)));
        }

        private Texture2D Render(Camera camera)
        {
            return Keep(new SceneCameraRenderer().Render(camera, GameViewSize));
        }

        // A script that lays out a canvas fails after the camera has got its new target, just before it is drawn.
        private void RenderWithAFailingCanvas(Camera camera)
        {
            Canvas.WillRenderCanvases fail = () => throw new InvalidOperationException("layout failed");
            Canvas.willRenderCanvases += fail;
            try
            {
                Assert.Throws<InvalidOperationException>(() => Render(camera));
            }
            finally
            {
                Canvas.willRenderCanvases -= fail;
            }
        }

        private Color32[] ReadGame(Vector2Int size)
        {
            RenderTexture game;
            using (OffscreenViewPaint paint = new())
            {
                game = OffscreenGameRender.RenderToTemporary(paint);
            }

            try
            {
                Texture2D image = Keep(new Texture2D(size.x, size.y, TextureFormat.RGB24, false));
                PlayModeViewReadback.ReadUpright(game, image);
                return image.GetPixels32();
            }
            finally
            {
                OffscreenGameRender.Release(game);
            }
        }

        private Camera CreateSolidColorCamera(Color background)
        {
            GameObject cameraObject = Keep(new GameObject("SceneCameraRendererTestsCamera"));
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = background;
            camera.farClipPlane = 10f;
            return camera;
        }

        // Puts a square in front of the camera that leaves a border of the background.
        private GameObject CreateQuad(Camera camera, float distance, Color color, bool transparent)
        {
            GameObject quad = Keep(GameObject.CreatePrimitive(PrimitiveType.Quad));
            quad.transform.position = camera.transform.position + Vector3.forward * distance;
            Material material = Keep(new Material(Shader.Find("Sprites/Default")));
            material.SetInt("_SrcBlend", (int)(transparent ? BlendMode.SrcAlpha : BlendMode.One));
            material.color = color;
            quad.GetComponent<Renderer>().sharedMaterial = material;
            return quad;
        }

        private static int FindLargestDifference(Color32[] first, Color32[] second)
        {
            return first
                .Zip(second, (a, b) => Math.Max(Math.Abs(a.r - b.r), Math.Max(Math.Abs(a.g - b.g), Math.Abs(a.b - b.b))))
                .Max();
        }

        private static void IgnoreWithoutARealGpu()
        {
            GraphicsDeviceType device = SystemInfo.graphicsDeviceType;
            if (device == GraphicsDeviceType.Null || device == GraphicsDeviceType.OpenGLCore)
            {
                Assert.Ignore("Reading rendered pixels needs a real GPU; skipped on the Null and OpenGLCore devices.");
            }
        }

        private T Keep<T>(T created) where T : Object
        {
            _created.Add(created);
            return created;
        }
    }
}
