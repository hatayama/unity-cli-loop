using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Renders the Game cameras into a temporary RenderTexture for captures in an Editor with no Play Mode view to read:
    /// a batch Editor, or a macOS or Linux GUI Editor whose Game view and Simulator are closed.
    /// </summary>
    internal static class OffscreenGameRender
    {
        private const int DepthBufferBits = 24;

        /// <summary>
        /// Display the offscreen render draws (GameViewBridge.RenderPlayModeCamerasInto renders display 0).
        /// </summary>
        internal const int RenderedDisplayIndex = 0;

        /// <summary>
        /// How the display's render size is set right before an offscreen render.
        /// </summary>
        internal enum DisplaySizeReset
        {
            /// <summary>Nothing is set, in a Windows GUI Editor. Only tests render offscreen there.</summary>
            None,

            /// <summary>Through the hidden host window a Windows batch Editor needs anyway.</summary>
            ThroughHostWindow,

            /// <summary>Through a view without a window, in macOS and Linux Editors, GUI or batch.</summary>
            WithoutWindow,
        }

        /// <summary>
        /// Chooses how the render size is set before an offscreen render in the given Editor.
        /// Why never WithoutWindow on Windows: that view has never run there, and on Windows a view opened and closed
        /// before the render crashed that render until the host window painted again.
        /// </summary>
        internal static DisplaySizeReset ChooseDisplaySizeReset(bool isBatchMode, RuntimePlatform platform)
        {
            if (OffscreenRenderHostWindow.IsRequired(isBatchMode, platform))
            {
                return DisplaySizeReset.ThroughHostWindow;
            }

            if (platform == RuntimePlatform.WindowsEditor)
            {
                return DisplaySizeReset.None;
            }

            return DisplaySizeReset.WithoutWindow;
        }

        /// <summary>
        /// True for an Editor with no Play Mode view that keeps the windowless size: macOS and Linux Editors, GUI or
        /// batch, and Windows batch Editors, each with a graphics device. There is no view to read in that state, and
        /// the image then has the size Play Mode reports, so the image, Screen, and input coordinates agree.
        /// Why not a Windows GUI Editor: it does not keep the windowless size, so its frames can use another size than
        /// an offscreen render would.
        /// Why not with a view: an existing Play Mode view is the source the user chose, so it wins.
        /// Why not Null device: without a graphics device no camera renders, so the offscreen path would return black.
        /// </summary>
        internal static bool ShouldRender(
            bool isBatchMode,
            RuntimePlatform platform,
            PlayModeViewKind currentView,
            GraphicsDeviceType graphicsDevice)
        {
            return WindowlessPlayModeViewSize.IsKeptHere(isBatchMode, platform, currentView, graphicsDevice);
        }

        /// <summary>
        /// Message for a rendering capture or recording that cannot render because the batch Editor has no graphics device.
        /// </summary>
        internal const string NoGraphicsDeviceMessage =
            "This batch Editor has no graphics device, so no camera can render. It was probably started with -nographics.";

        /// <summary>
        /// True for a batch Editor with a Null graphics device (for example started with -nographics), where no camera renders.
        /// Why a separate check: waiting for a render in that state runs to the timeout and then reports the wrong cause,
        /// so rendering capture and recording must fail at once instead.
        /// </summary>
        internal static bool IsBatchWithoutGraphicsDevice(bool isBatchMode, GraphicsDeviceType graphicsDevice)
        {
            return isBatchMode && graphicsDevice == GraphicsDeviceType.Null;
        }

        /// <summary>
        /// True when the current Editor is a batch Editor with a Null graphics device. Callers in other feature
        /// assemblies use this instead of reading Application themselves: inside this package's namespace,
        /// the name Application resolves to the package's own Application namespace, not UnityEngine.Application.
        /// </summary>
        internal static bool IsBatchWithoutGraphicsDeviceForCurrentEditor()
        {
            return IsBatchWithoutGraphicsDevice(Application.isBatchMode, SystemInfo.graphicsDeviceType);
        }

        /// <summary>
        /// True when the current Editor should take the offscreen path, judged from the live Editor state.
        /// </summary>
        internal static bool IsActiveForCurrentEditor()
        {
            return ShouldRender(
                Application.isBatchMode,
                Application.platform,
                PlayModeViewSwitchBridge.GetMainViewKind(),
                SystemInfo.graphicsDeviceType);
        }

        /// <summary>
        /// Size of an offscreen render. It is the same size the coordinate conversions use, so the image,
        /// annotations, and input coordinates all agree.
        /// </summary>
        internal static Vector2Int GetRenderSize()
        {
            Vector2 gameViewSize = GameViewCoordinateUtility.GetMainGameViewSize();
            return new Vector2Int(Mathf.RoundToInt(gameViewSize.x), Mathf.RoundToInt(gameViewSize.y));
        }

        /// <summary>
        /// Renders the Game cameras into a temporary RenderTexture. Must run on the editor main thread.
        /// Pair every call with <see cref="Release"/>.
        /// </summary>
        /// <param name="paint">Paint to render in; renders that follow each other, such as the frames of a recording,
        /// should share one, because creating its window costs more than the render</param>
        internal static RenderTexture RenderToTemporary(OffscreenViewPaint paint)
        {
            Vector2Int size = GetRenderSize();
            Debug.Assert(size.x > 0 && size.y > 0, "the Game view size must be positive");
            // Why here: every offscreen render passes through this method. It runs before the target is taken from
            // the pool so that a failure leaves no texture behind.
            PrepareDisplayForRender(size);
            RenderTexture target = RenderTexture.GetTemporary(size.x, size.y, DepthBufferBits, RenderTextureFormat.ARGB32);
            // Why restore: the Play Mode camera render changes RenderTexture.active, and the caller's reads would
            // otherwise run against the target.
            RenderTexture previousActive = RenderTexture.active;
            bool succeeded = false;
            try
            {
                ClearTarget(target);
                RunInsideViewPaint(paint, size, () => GameViewBridge.RenderPlayModeCamerasInto(target));
                succeeded = true;
                return target;
            }
            finally
            {
                RenderTexture.active = previousActive;
                // Why release here: when rendering throws, the caller never receives the target, so it would leak from the pool.
                if (!succeeded)
                {
                    RenderTexture.ReleaseTemporary(target);
                }
            }
        }

        // Why the size before every render: a Game window that closes during Play Mode leaves its own size behind as the
        // display's render size, and a render before the windowless size is restored would frame the cameras for that
        // stale size inside a target of renderSize.
        private static void PrepareDisplayForRender(Vector2Int renderSize)
        {
            DisplaySizeReset reset = ChooseDisplaySizeReset(Application.isBatchMode, Application.platform);
            if (reset == DisplaySizeReset.ThroughHostWindow)
            {
                // Why the host window: the camera render crashes a Windows batch Editor unless a host window exists,
                // and that window also sets the size.
                OffscreenRenderHostWindow.PrepareForRender(renderSize);
                return;
            }

            if (reset == DisplaySizeReset.WithoutWindow)
            {
                PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(RenderedDisplayIndex, renderSize);
            }
        }

        // Why the host window in a Windows batch Editor: it is already there, while a new window for every frame would
        // flicker, because Unity 6 shows such a window on Windows for a few milliseconds when it is closed.
        private static void RunInsideViewPaint(OffscreenViewPaint paint, Vector2Int renderSize, Action render)
        {
            if (OffscreenRenderHostWindow.IsRequired(Application.isBatchMode, Application.platform))
            {
                OffscreenRenderHostWindow.RunInsidePaint(render);
                return;
            }

            paint.Run(renderSize, render);
        }

        // Why clear: a pooled RenderTexture keeps the previous frame's pixels, and a scene with no Game camera
        // would otherwise read that stale frame back as the capture.
        private static void ClearTarget(RenderTexture target)
        {
            RenderTexture.active = target;
            GL.Clear(true, true, Color.black);
        }

        /// <summary>
        /// Returns a target from <see cref="RenderToTemporary"/> to the pool.
        /// </summary>
        internal static void Release(RenderTexture target)
        {
            RenderTexture.ReleaseTemporary(target);
        }
    }
}
