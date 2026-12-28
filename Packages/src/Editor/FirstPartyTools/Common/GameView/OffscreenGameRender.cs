using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Renders the Game cameras into a temporary RenderTexture for captures with no Play Mode view to read: in a batch
    /// Editor, in a GUI Editor whose Game view and Simulator are closed, and outside Play Mode, where a view may show an
    /// old picture.
    /// </summary>
    internal static class OffscreenGameRender
    {
        private const int DepthBufferBits = 24;

        /// <summary>
        /// Display the offscreen render draws (GameViewBridge.RenderPlayModeCamerasInto renders display 0).
        /// </summary>
        internal const int RenderedDisplayIndex = 0;

        /// <summary>
        /// True for an Editor with no Play Mode view and a graphics device, GUI or batch. Such an Editor keeps the
        /// windowless size, there is no view to read, and the image then has the size Play Mode reports, so the
        /// image, Screen, and input coordinates agree.
        /// Why not with a view: an existing Play Mode view is the source the user chose, so it wins.
        /// Why not Null device: without a graphics device no camera renders, so the offscreen path would return black,
        /// though such an Editor keeps the windowless size too.
        /// </summary>
        internal static bool ShouldRender(PlayModeViewKind currentView, GraphicsDeviceType graphicsDevice)
        {
            return WindowlessPlayModeViewSize.IsKeptHere(currentView) && graphicsDevice != GraphicsDeviceType.Null;
        }

        /// <summary>
        /// Message for a rendering capture or recording that cannot render because the batch Editor has no graphics device.
        /// </summary>
        internal const string NoGraphicsDeviceMessage =
            "This batch Editor has no graphics device, so no camera can render. It was probably started with -nographics, " +
            "which uloop launch --batch adds on Linux when there is no X display. To render, restart it with graphics: " +
            "on Linux set DISPLAY to an X display first (a virtual one such as Xvfb works), then run uloop launch --restart --batch.";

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
            return ShouldRender(PlayModeViewSwitchBridge.GetMainViewKind(), SystemInfo.graphicsDeviceType);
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
                paint.Run(size, () => GameViewBridge.RenderPlayModeCamerasInto(target));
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

        /// <summary>
        /// Gives cameras and every kind of UI the size of the next offscreen render, so UI that is laid out before that
        /// render already fits it. Screen takes the size on a later frame. Must run on the editor main thread.
        /// </summary>
        // Why every size without a view: UI Toolkit panels do not read display 1's size but that of the view Unity remembers
        // or the main size, and a closed Game view leaves its own in both. An open view keeps writing them itself.
        internal static void PrepareLayoutSize()
        {
            Vector2Int renderSize = GetRenderSize();
            if (WindowlessPlayModeViewSize.IsKeptHere(PlayModeViewSwitchBridge.GetMainViewKind()))
            {
                WindowlessPlayModeViewSize.ApplyForCurrentEditor(renderSize);
                return;
            }

            PrepareDisplayForRender(renderSize);
        }

        // Why the size before every render: a Game window that closes during Play Mode leaves its own size behind as the
        // display's render size, and a render before the windowless size is restored would frame the cameras for that
        // stale size inside a target of renderSize.
        private static void PrepareDisplayForRender(Vector2Int renderSize)
        {
            PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(RenderedDisplayIndex, renderSize);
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
