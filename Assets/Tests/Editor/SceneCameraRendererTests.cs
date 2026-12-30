using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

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
        private const string NeverCompiledShader = @"
Shader ""Hidden/SceneCameraRendererTests""
{
    SubShader
    {
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include ""UnityCG.cginc""
            float4 vert(float4 position : POSITION) : SV_POSITION { return UnityObjectToClipPos(position); }
            fixed4 frag() : SV_Target { return fixed4(1, saturate(-NUMBER.0), 0, 1); }
            ENDCG
        }
    }
}";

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
        /// Verifies a camera that draws into a texture gives the picture that the game shows for this texture, with its size and
        /// its smooth or hard edges, whatever the cameras of the screen draw in.
        /// </summary>
        [TestCase(true, 1)]
        [TestCase(true, 4)]
        [TestCase(false, 1)]
        [TestCase(false, 4)]
        public void Render_WithATargetTexture_GivesThePictureOfThatTexture(bool inBuiltInPipeline, int samples)
        {
            IgnoreWithoutARealGpu();
            using RenderPipelineScope scope = new(inBuiltInPipeline ? null : GraphicsSettings.currentRenderPipeline);
            QualitySettings.antiAliasing = 4;
            Camera camera = CreateSolidColorCamera(Color.black);
            CreateQuad(camera, 3f, Color.white, false).transform.Rotate(0f, 0f, 20f);
            RenderTexture ownTarget = Keep(new RenderTexture(40, 20, 24) { antiAliasing = samples });
            camera.targetTexture = ownTarget;
            // With HDR the Built-in pipeline smooths by the quality settings and not by the samples of the texture.
            camera.allowHDR = false;
            camera.Render();
            Color32[] shown = ReadLikeAMaterial(ownTarget);

            Texture2D image = Render(camera);

            Assert.That(new Vector2Int(image.width, image.height), Is.EqualTo(new Vector2Int(40, 20)));
            Assert.That(shown.Distinct().Count() > 2, Is.EqualTo(samples > 1), "the edges in the texture");
            Assert.That(FindLargestDifference(shown, image.GetPixels32()), Is.LessThanOrEqualTo(3));
        }

        /// <summary>
        /// Verifies a camera that draws into a texture without green and blue gives a picture without them.
        /// </summary>
        [Test]
        public void Render_WithATargetTextureOfOneColor_GivesOnlyThatColor()
        {
            IgnoreWithoutARealGpu();
            Camera camera = CreateSolidColorCamera(Color.white);
            camera.targetTexture = Keep(new RenderTexture(40, 20, 24, RenderTextureFormat.R8));

            Assert.That(Render(camera).GetPixels32().Distinct(), Is.EqualTo(new[] { new Color32(255, 0, 0, 255) }));
        }

        /// <summary>
        /// Verifies a camera that sees only black gives a black picture, not the answer that nothing was drawn.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void Render_WithACameraThatSeesOnlyBlack_GivesABlackPicture(bool inBuiltInPipeline)
        {
            IgnoreWithoutARealGpu();
            using RenderPipelineScope scope = new(inBuiltInPipeline ? null : GraphicsSettings.currentRenderPipeline);

            Texture2D image = Render(CreateSolidColorCamera(Color.black));

            Assert.That(image.GetPixels32().Distinct(), Is.EqualTo(new[] { new Color32(0, 0, 0, 255) }));
        }

        /// <summary>
        /// Verifies the image can be shrunk on the graphics device, as --resolution-scale does with it.
        /// </summary>
        [Test]
        public void Render_GivesAnImageThatTheGraphicsDeviceCanCopy()
        {
            IgnoreWithoutARealGpu();
            Texture2D image = new SceneCameraRenderer().Render(CreateSolidColorCamera(Color.green), GameViewSize);

            Texture2D half = Keep(EditorWindowCaptureUtility.ApplyResolutionScaling(image, 0.5f));

            Assert.That(half.GetPixels32().Distinct(), Is.EqualTo(new[] { new Color32(0, 255, 0, 255) }));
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
        /// for one that clears it to black. The Built-in pipeline does not show the background color of such a camera.
        /// </summary>
        [TestCase(true, CameraClearFlags.Depth)]
        [TestCase(true, CameraClearFlags.Nothing)]
        [TestCase(false, CameraClearFlags.Depth)]
        [TestCase(false, CameraClearFlags.Nothing)]
        public void Render_WithACameraThatDoesNotClear_DrawsTranslucentThingsOnce(
            bool inBuiltInPipeline, CameraClearFlags clearFlags)
        {
            IgnoreWithoutARealGpu();
            using RenderPipelineScope scope = new(inBuiltInPipeline ? null : GraphicsSettings.currentRenderPipeline);
            QualitySettings.antiAliasing = 4;
            Camera camera = CreateSolidColorCamera(Color.black);
            CreateQuad(camera, 2f, new Color(1f, 1f, 1f, 0.5f), true);
            Color32[] overBlack = Render(camera).GetPixels32();

            camera.clearFlags = clearFlags;
            camera.backgroundColor = inBuiltInPipeline ? Color.green : Color.black;
            Color32[] captured = Render(camera).GetPixels32();

            Assert.That(overBlack.Distinct().Count(), Is.GreaterThan(1), "the square is in the picture");
            Assert.That(FindLargestDifference(overBlack, captured), Is.LessThanOrEqualTo(1));
        }

        /// <summary>
        /// Verifies an object whose shader was never compiled has its own color, not the cyan one that Unity draws while it
        /// compiles in the background.
        /// </summary>
        [Test]
        public void Render_WithAShaderThatIsNotCompiledYet_WaitsForItsColor()
        {
            IgnoreWithoutARealGpu();
            Camera camera = CreateSolidColorCamera(Color.black);
            Material material = CreateQuad(camera, 0.5f, Color.white, false).GetComponent<Renderer>().sharedMaterial;
            // Unity keeps what it compiled by the text of the code, so the code needs a number that it never had.
            string source = NeverCompiledShader.Replace("NUMBER", Mathf.Abs(Guid.NewGuid().GetHashCode()).ToString());
            material.shader = Keep(ShaderUtil.CreateShaderAsset(source, false));
            bool allowedAsync = ShaderUtil.allowAsyncCompilation;
            try
            {
                ShaderUtil.allowAsyncCompilation = true;

                Texture2D image = Render(camera);

                Assert.That(image.GetPixel(image.width / 2, image.height / 2), Is.EqualTo(Color.red));
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = allowedAsync;
            }
        }

        /// <summary>
        /// Verifies the picture is the one the game shows, also where colors brighter than white are drawn over: only a
        /// camera with HDR keeps them until then.
        /// </summary>
        [TestCase(true, true)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(false, false)]
        public void Render_GivesTheSamePictureAsTheGame(bool inBuiltInPipeline, bool allowsHdr)
        {
            IgnoreWithoutARealGpu();
            using RenderPipelineScope scope = new(inBuiltInPipeline ? null : GraphicsSettings.currentRenderPipeline);
            Camera camera = CreateSolidColorCamera(Color.black);
            camera.allowHDR = allowsHdr;

            AssertHasTheColorsOfTheGame(camera);
        }

        /// <summary>
        /// Verifies edges are as smooth as in the game in the Built-in pipeline, which takes the number of samples from the
        /// quality settings unless the camera forbids it. Why without HDR too: only then the pipeline draws straight into
        /// the texture of the capture, so the edges depend on the samples of that texture.
        /// </summary>
        [TestCase(4, true, true, true)]
        [TestCase(4, true, false, true)]
        [TestCase(4, false, true, false)]
        [TestCase(4, false, false, false)]
        [TestCase(0, true, true, false)]
        [TestCase(0, true, false, false)]
        public void Render_InTheBuiltInPipeline_SmoothsTheEdgesLikeTheGame(
            int samples, bool allowsMsaa, bool allowsHdr, bool isSmooth)
        {
            IgnoreWithoutARealGpu();
            using RenderPipelineScope scope = new(null);
            QualitySettings.antiAliasing = samples;
            Camera camera = CreateSolidColorCamera(Color.black);
            camera.allowMSAA = allowsMsaa;
            camera.allowHDR = allowsHdr;

            AssertHasTheEdgesOfTheGame(camera, isSmooth);
        }

        /// <summary>
        /// Verifies a camera drawn by a pipeline of the project's own gives its picture although that pipeline does not report
        /// the camera, whichever color it draws and with black around it.
        /// </summary>
        [TestCase(255, 0, 0)]
        [TestCase(0, 255, 0)]
        [TestCase(0, 0, 255)]
        public void Render_WithAPipelineThatDoesNotReport_GivesThePicture(byte red, byte green, byte blue)
        {
            IgnoreWithoutARealGpu();
            UnreportingRenderPipelineAsset pipeline = Keep(ScriptableObject.CreateInstance<UnreportingRenderPipelineAsset>());
            using RenderPipelineScope scope = new(pipeline);
            Camera camera = CreateSolidColorCamera(Color.black);
            // Smoothed edges would add colors between the two.
            camera.allowMSAA = false;
            Color32 color = new(red, green, blue, 255);
            pipeline.Drawn = CreateQuad(camera, 3f, color, false).GetComponent<Renderer>();

            Texture2D image = Render(camera);

            Assert.That(image, Is.Not.Null);
            Assert.That(image.GetPixels32().Distinct(), Is.EquivalentTo(new[] { new Color32(0, 0, 0, 255), color }));
        }

        /// <summary>
        /// Verifies something translucent is drawn over black exactly once by a pipeline that draws over what the texture holds.
        /// </summary>
        [Test]
        public void Render_WithAPipelineThatDoesNotClear_DrawsTranslucentThingsOnce()
        {
            IgnoreWithoutARealGpu();
            using RenderPipelineScope builtIn = new(null);
            Camera camera = CreateSolidColorCamera(Color.black);
            camera.allowMSAA = false;
            camera.allowHDR = false;
            Renderer square = CreateQuad(camera, 2f, new Color(1f, 1f, 1f, 0.5f), true).GetComponent<Renderer>();
            Color32[] overBlack = Render(camera).GetPixels32();
            UnreportingRenderPipelineAsset pipeline = Keep(ScriptableObject.CreateInstance<UnreportingRenderPipelineAsset>());
            pipeline.Drawn = square;
            using RenderPipelineScope scope = new(pipeline);

            Color32[] captured = Render(camera).GetPixels32();

            Assert.That(overBlack.Distinct().Count(), Is.GreaterThan(1), "the square is in the picture");
            Assert.That(FindLargestDifference(overBlack, captured), Is.LessThanOrEqualTo(1));
        }

        /// <summary>
        /// Verifies a camera that a pipeline of the project's own draws nothing for gives no picture and leaves no texture.
        /// </summary>
        [Test]
        public void Render_WithAPipelineThatDrawsNothing_GivesNoPictureAndKeepsNoTexture()
        {
            IgnoreWithoutARealGpu();
            using RenderPipelineScope scope = new(Keep(ScriptableObject.CreateInstance<UnreportingRenderPipelineAsset>()));
            Camera camera = CreateSolidColorCamera(Color.black);
            SceneCameraRenderer renderer = new();
            // The first capture leaves what a pipeline keeps for the next one.
            renderer.Render(camera, GameViewSize);
            int before = Resources.FindObjectsOfTypeAll<Texture>().Length;

            Assert.That(renderer.Render(camera, GameViewSize), Is.Null);
            Assert.That(Resources.FindObjectsOfTypeAll<Texture>().Length, Is.EqualTo(before));
        }

        /// <summary>
        /// Verifies a capture keeps no texture, because an Editor that stays open can take any number of them.
        /// </summary>
        [Test]
        public void Render_KeepsNoTexture()
        {
            IgnoreWithoutARealGpu();
            Camera camera = CreateSolidColorCamera(Color.green);
            // The first capture leaves what a pipeline keeps for the next one.
            Object.DestroyImmediate(new SceneCameraRenderer().Render(camera, GameViewSize));
            int before = Resources.FindObjectsOfTypeAll<Texture>().Length;

            Object.DestroyImmediate(new SceneCameraRenderer().Render(camera, GameViewSize));

            Assert.That(Resources.FindObjectsOfTypeAll<Texture>().Length, Is.EqualTo(before));
        }

        /// <summary>
        /// Verifies the camera, the render state and the scene are left as they were, also when the drawing fails halfway.
        /// </summary>
        [Test]
        public void Render_LeavesEverythingAsItWas(
            [Values] bool inBuiltInPipeline, [Values] bool writesSrgb, [Values] bool fails)
        {
            IgnoreWithoutARealGpu();
            using RenderPipelineScope scope = new(inBuiltInPipeline ? null : GraphicsSettings.currentRenderPipeline);
            Camera camera = CreateSolidColorCamera(Color.green);
            RenderTexture ownTarget = Keep(new RenderTexture(40, 20, 24));
            RenderTexture callerTarget = Keep(new RenderTexture(8, 8, 24));
            Rect viewport = new(0.5f, 0f, 0.5f, 1f);
            camera.targetTexture = ownTarget;
            camera.rect = viewport;
            camera.clearFlags = CameraClearFlags.Depth;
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
                Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.Depth));
                Assert.That(camera.backgroundColor, Is.EqualTo(Color.green));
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
        /// Verifies a camera that clears only the depth shows its background color as in the game, because URP clears the
        /// colors for it all the same.
        /// </summary>
        [Test]
        public void Render_InUrpWithACameraThatClearsOnlyDepth_ShowsItsBackground()
        {
            FindUrpOrIgnore();
            Camera camera = CreateSolidColorCamera(Color.green);
            camera.clearFlags = CameraClearFlags.Depth;

            Color32[] shown = ReadGame();

            Assert.That(shown.Distinct(), Is.EqualTo(new[] { new Color32(0, 255, 0, 255) }), "the colors the game shows");
            AssertIsThePictureOfTheGame(camera, shown);
        }

        /// <summary>
        /// Verifies colors brighter than white are cut off as in the game when URP itself draws without HDR.
        /// </summary>
        [Test]
        public void Render_InUrpWithoutHdr_GivesTheSamePictureAsTheGame()
        {
            UniversalRenderPipelineAsset pipeline = CopyUrpOrIgnore();
            pipeline.supportsHDR = false;
            using RenderPipelineScope scope = new(pipeline);

            AssertHasTheColorsOfTheGame(CreateSolidColorCamera(Color.black));
        }

        /// <summary>
        /// Verifies edges are as smooth as in the game when the quality settings hold another sample count than URP, which
        /// happens when a game changes the setting of URP while it runs. Zero means one sample.
        /// </summary>
        [TestCase(4, 0, true)]
        [TestCase(1, 4, false)]
        [TestCase(0, 4, false)]
        public void Render_InUrp_SmoothsTheEdgesLikeTheGame(int urpSamples, int qualitySamples, bool isSmooth)
        {
            UniversalRenderPipelineAsset pipeline = CopyUrpOrIgnore();
            using RenderPipelineScope scope = new(pipeline);
            Camera camera = CreateSolidColorCamera(Color.black);
            camera.GetUniversalAdditionalCameraData();
            // URP writes its number to the quality settings when it starts, so it draws once before they get another one.
            ReadGame();
            pipeline.msaaSampleCount = urpSamples;
            QualitySettings.antiAliasing = qualitySamples;

            AssertHasTheEdgesOfTheGame(camera, isSmooth);
        }

        /// <summary>
        /// Verifies a sample count of zero in URP gives no warning of Unity about the texture of the capture.
        /// </summary>
        [Test]
        public void Render_InUrpWithASampleCountOfZero_GivesNoWarning()
        {
            UniversalRenderPipelineAsset pipeline = CopyUrpOrIgnore();
            pipeline.msaaSampleCount = 0;
            using RenderPipelineScope scope = new(pipeline);
            Camera camera = CreateSolidColorCamera(Color.black);
            camera.GetUniversalAdditionalCameraData();

            Render(camera);

            LogAssert.NoUnexpectedReceived();
        }

        /// <summary>
        /// Verifies edges stay hard, like in the game, for a camera that forbids URP to smooth them, and that a camera
        /// without URP's own component is smoothed only from Unity 6 on.
        /// </summary>
        [TestCase(true, false, false)]
#if UNITY_6000_0_OR_NEWER
        [TestCase(false, true, true)]
#else
        [TestCase(false, true, false)]
#endif
        public void Render_InUrp_AsksTheCameraWhetherToSmooth(bool hasUrpData, bool allowsMsaa, bool isSmooth)
        {
            UniversalRenderPipelineAsset pipeline = CopyUrpOrIgnore();
            pipeline.msaaSampleCount = 4;
            using RenderPipelineScope scope = new(pipeline);
            Camera camera = CreateSolidColorCamera(Color.black);
            camera.allowMSAA = allowsMsaa;
            if (hasUrpData)
            {
                camera.GetUniversalAdditionalCameraData();
            }

            AssertHasTheEdgesOfTheGame(camera, isSmooth);
        }

        /// <summary>
        /// Verifies a camera with a renderer of its own gets the edges that this renderer draws, not those of the renderer that
        /// the other cameras have. A deferred renderer smooths none.
        /// </summary>
        [TestCase(RenderingMode.Forward, RenderingMode.Deferred, false)]
        [TestCase(RenderingMode.Deferred, RenderingMode.Forward, true)]
        public void Render_InUrpWithARendererOfItsOwn_HasTheEdgesOfThatRenderer(
            RenderingMode ofOthers, RenderingMode own, bool isSmooth)
        {
            UniversalRenderPipelineAsset pipeline = CopyUrpOrIgnore();
            pipeline.msaaSampleCount = 4;
            SetRenderers(pipeline, ofOthers, own);
            using RenderPipelineScope scope = new(pipeline);
            Camera camera = CreateSolidColorCamera(Color.black);
            camera.GetUniversalAdditionalCameraData().SetRenderer(1);

            AssertHasTheEdgesOfTheGame(camera, isSmooth);
            // Why the number too: the edges of a deferred renderer are hard in a texture with any number of samples.
            Assert.That(UrpCameraRules.FindSampleCount(camera), Is.EqualTo(isSmooth ? 4 : 1));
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

        // A copy of the project's pipeline, so that a test can change it.
        private UniversalRenderPipelineAsset CopyUrpOrIgnore()
        {
            return Keep(Object.Instantiate(FindUrpOrIgnore()));
        }

        // Gives the pipeline these renderers; cameras without a renderer of their own have the first.
        private void SetRenderers(UniversalRenderPipelineAsset pipeline, params RenderingMode[] modes)
        {
            SerializedObject serialized = new(pipeline);
            SerializedProperty renderers = serialized.FindProperty("m_RendererDataList");
            renderers.arraySize = modes.Length;
            for (int index = 0; index < modes.Length; index++)
            {
                UniversalRendererData data = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
                data.renderingMode = modes[index];
                renderers.GetArrayElementAtIndex(index).objectReferenceValue = data;
            }

            serialized.FindProperty("m_DefaultRendererIndex").intValue = 0;
            serialized.ApplyModifiedPropertiesWithoutUndo();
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

        // Something translucent over a color brighter than white shows whether that color was kept.
        private void AssertHasTheColorsOfTheGame(Camera camera)
        {
            CreateQuad(camera, 3f, new Color(4f, 2f, 1f, 1f), false);
            CreateQuad(camera, 2f, new Color(0f, 0f, 0f, 0.5f), true);

            Color32[] shown = ReadGame();

            Assert.That(shown.Distinct().Count(), Is.GreaterThan(1), "the game shows more than one color");
            AssertIsThePictureOfTheGame(camera, shown);
        }

        // A square that is turned a little has more than its two colors only where its edges are smoothed.
        private void AssertHasTheEdgesOfTheGame(Camera camera, bool isSmooth)
        {
            CreateQuad(camera, 3f, Color.white, false).transform.Rotate(0f, 0f, 20f);

            Color32[] shown = ReadGame();

            Assert.That(shown.Distinct().Count() > 2, Is.EqualTo(isSmooth), "the edges the game shows");
            AssertIsThePictureOfTheGame(camera, shown);
        }

        private void AssertIsThePictureOfTheGame(Camera camera, Color32[] shown)
        {
            Texture2D captured = Keep(new SceneCameraRenderer().Render(camera, OffscreenGameRender.GetRenderSize()));

            Assert.That(FindLargestDifference(shown, captured.GetPixels32()), Is.LessThanOrEqualTo(3));
        }

        private Color32[] ReadGame()
        {
            Vector2Int size = OffscreenGameRender.GetRenderSize();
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

        // The colors that a material of the game shows for the texture. Why not ReadPixels on the texture itself: Direct3D 11
        // mixes the samples of an edge into another color for it than for a material.
        private Color32[] ReadLikeAMaterial(RenderTexture texture)
        {
            RenderTexture shown = Keep(new RenderTexture(texture.width, texture.height, 0));
            bool wroteSrgb = GL.sRGBWrite;
            GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Graphics.Blit(texture, shown);
            GL.sRGBWrite = wroteSrgb;
            Texture2D image = Keep(new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false));
            RenderTexture.active = shown;
            image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
            RenderTexture.active = null;
            return image.GetPixels32();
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
