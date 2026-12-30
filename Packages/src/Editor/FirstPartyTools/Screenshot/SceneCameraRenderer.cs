using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Draws one camera of the open scenes by itself.
    /// </summary>
    internal interface ISceneCameraRenderer
    {
        /// <summary>
        /// Draws the camera as a Game view of the given size would show it, whether the game draws it now or not.
        /// A camera that draws into a texture keeps that texture's size, and a camera with a part of the screen gives only
        /// that part. The caller owns and destroys the image; null when nothing was drawn for the camera.
        /// </summary>
        Texture2D Render(Camera camera, Vector2Int gameViewSize);
    }

    /// <summary>
    /// Draws a camera with the pipeline of the project into a texture of its own and puts the camera back afterwards.
    /// </summary>
    internal sealed class SceneCameraRenderer : ISceneCameraRenderer
    {
        private static readonly Rect WholeFrame = new(0f, 0f, 1f, 1f);

        public Texture2D Render(Camera camera, Vector2Int gameViewSize)
        {
            RenderTexture ownTarget = camera.targetTexture;
            Vector2Int frame = ownTarget != null ? new Vector2Int(ownTarget.width, ownTarget.height) : gameViewSize;
            Vector2Int size = CalculateImageSize(camera.rect, frame);
            if (size.x == 0 || size.y == 0)
            {
                return null;
            }

            RenderTexture previousActive = RenderTexture.active;
            bool wroteSrgb = GL.sRGBWrite;
            RenderTexture target = RenderTexture.GetTemporary(DescribeTarget(camera, size));
            try
            {
                bool wasReported = Draw(camera, target);
                Texture2D image = ReadImage(target);
                // Why look at the image too: a project's own pipeline may draw a camera without reporting it.
                if (wasReported || image.GetPixels32().Any(IsNotBlack))
                {
                    return image;
                }

                Object.DestroyImmediate(image);
                return null;
            }
            finally
            {
                GL.sRGBWrite = wroteSrgb;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        /// <summary>
        /// Size in pixels of the part of a frame that a camera's viewport covers, rounded as Unity rounds it. A viewport with
        /// a negative width or height covers nothing.
        /// </summary>
        internal static Vector2Int CalculateImageSize(Rect viewport, Vector2Int frame)
        {
            return new Vector2Int(
                Mathf.Max(0, FindPixelEdge(viewport.xMax, frame.x) - FindPixelEdge(viewport.xMin, frame.x)),
                Mathf.Max(0, FindPixelEdge(viewport.yMax, frame.y) - FindPixelEdge(viewport.yMin, frame.y)));
        }

        /// <summary>
        /// Whether the game keeps the picture of the cameras before and draws this one over it. That is so only in the
        /// Built-in pipeline: the others clear the picture for each camera, or promise nothing about what is left of it.
        /// </summary>
        internal static bool DrawsOverOthers(Camera camera)
        {
            return GraphicsSettings.currentRenderPipeline == null
                && camera.clearFlags is CameraClearFlags.Depth or CameraClearFlags.Nothing;
        }

        // Why not Mathf.RoundToInt: it rounds a half to the even number, and Unity rounds a camera's edge up.
        private static int FindPixelEdge(float position, int length)
        {
            return Mathf.FloorToInt(Mathf.Clamp01(position) * length + 0.5f);
        }

        // Describes the texture that gives the same picture as the game: the camera's own one, or the one the pipeline
        // draws in when the camera has none.
        private static RenderTextureDescriptor DescribeTarget(Camera camera, Vector2Int size)
        {
            RenderTexture ownTarget = camera.targetTexture;
            bool drawsColorsIntoTexture = ownTarget != null
                && ownTarget.format is not (RenderTextureFormat.Depth or RenderTextureFormat.Shadowmap);
            RenderTextureDescriptor descriptor = drawsColorsIntoTexture
                ? new RenderTextureDescriptor(size.x, size.y, ownTarget.graphicsFormat, 0)
                : new RenderTextureDescriptor(size.x, size.y, FindGameFormat(camera), 0);
            descriptor.depthStencilFormat = SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil);
            descriptor.msaaSamples = drawsColorsIntoTexture ? ownTarget.antiAliasing : FindGameSampleCount(camera);
            // Why ask: a texture with more samples than the device can do stays black.
            descriptor.msaaSamples = SystemInfo.GetRenderTextureSupportedMSAASampleCount(descriptor);
            return descriptor;
        }

        private static GraphicsFormat FindGameFormat(Camera camera)
        {
            RenderTextureFormat? hdrFormat = UrpCameraRules.FindHdrFormat(camera);
            return hdrFormat.HasValue
                ? GraphicsFormatUtility.GetGraphicsFormat(hdrFormat.Value, RenderTextureReadWrite.Default)
                : SystemInfo.GetGraphicsFormat(DefaultFormat.LDR);
        }

        private static int FindGameSampleCount(Camera camera)
        {
            int? urpSamples = UrpCameraRules.FindSampleCount(camera);
            if (urpSamples.HasValue)
            {
                return urpSamples.Value;
            }

            return camera.allowMSAA ? Mathf.Max(1, QualitySettings.antiAliasing) : 1;
        }

        // Returns whether the pipeline reported that it drew the camera.
        private static bool Draw(Camera camera, RenderTexture target)
        {
            bool wasReported = false;
            void OnBuiltInCameraDrawn(Camera drawn) => wasReported |= drawn == camera;
            void OnPipelineCameraDrawn(ScriptableRenderContext context, Camera drawn) => wasReported |= drawn == camera;

            RenderTexture ownTarget = camera.targetTexture;
            Rect viewport = camera.rect;
            CameraClearFlags clearFlags = camera.clearFlags;
            Color background = camera.backgroundColor;
            bool allowedAsync = ShaderUtil.allowAsyncCompilation;
            Camera.onPostRender += OnBuiltInCameraDrawn;
            RenderPipelineManager.endCameraRendering += OnPipelineCameraDrawn;
            try
            {
                camera.targetTexture = target;
                // Why the whole target instead of a part of it: with HDR the Built-in pipeline stretches the picture of a
                // part over the whole texture.
                camera.rect = WholeFrame;
                if (DrawsOverOthers(camera))
                {
                    // Why not leave it to the black target: with HDR or deferred shading the Built-in pipeline first copies the
                    // target into a texture of its own, and Unity 6 reports an error when the target has several samples.
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = Color.black;
                }

                // A shader variant that compiles in the background is drawn as a cyan placeholder until it is ready.
                ShaderUtil.allowAsyncCompilation = false;
                // Screen Space - Camera canvases lay out for the camera's pixel size, so they update after the target is set.
                Canvas.ForceUpdateCanvases();
                // Why twice: HDRP takes the exposure from the picture before, so the first one of a camera that the game
                // does not draw comes out too dark.
                DrawOverBlack(camera, target);
                DrawOverBlack(camera, target);
            }
            finally
            {
                Camera.onPostRender -= OnBuiltInCameraDrawn;
                RenderPipelineManager.endCameraRendering -= OnPipelineCameraDrawn;
                ShaderUtil.allowAsyncCompilation = allowedAsync;
                camera.rect = viewport;
                camera.targetTexture = ownTarget;
                camera.clearFlags = clearFlags;
                // URP makes the background of a camera with MSAA black while it draws the skybox.
                camera.backgroundColor = background;
            }

            return wasReported;
        }

        // Why black before every drawing: a pipeline that does not clear the picture for a camera keeps what the texture holds.
        // That is an old picture from the pool the first time and its own the second time, which would show translucent things
        // twice.
        private static void DrawOverBlack(Camera camera, RenderTexture target)
        {
            RenderTexture.active = target;
            GL.Clear(true, true, Color.black);
            camera.Render();
        }

        // Reads the picture in the colors a screen shows, without transparency.
        private static Texture2D ReadImage(RenderTexture target)
        {
            RenderTextureDescriptor descriptor = new(target.width, target.height, SystemInfo.GetGraphicsFormat(DefaultFormat.LDR), 0);
            RenderTexture readable = RenderTexture.GetTemporary(descriptor);
            try
            {
                DisplayColorBlit.Copy(target, readable);
                RenderTexture.active = readable;
                Texture2D image = new(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                return image;
            }
            finally
            {
                RenderTexture.active = target;
                RenderTexture.ReleaseTemporary(readable);
            }
        }

        private static bool IsNotBlack(Color32 pixel)
        {
            return pixel.r != 0 || pixel.g != 0 || pixel.b != 0;
        }
    }
}
