using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Renders the Game cameras into a temporary RenderTexture for captures in a batch Editor, which has no Play Mode view to read.
    /// </summary>
    internal static class OffscreenGameRender
    {
        private const int DepthBufferBits = 24;

        /// <summary>
        /// True only for a batch Editor with no Play Mode view that can render.
        /// Why not GUI: a GUI Editor reads its own Play Mode view, so its image keeps the user's window size.
        /// Why not with a view: an existing Play Mode view is the source the user chose, so it wins.
        /// Why not Null device: without a graphics device no camera renders, so the offscreen path would return black.
        /// </summary>
        internal static bool ShouldRender(
            bool isBatchMode,
            PlayModeViewKind currentView,
            GraphicsDeviceType graphicsDevice)
        {
            return isBatchMode
                && currentView == PlayModeViewKind.None
                && graphicsDevice != GraphicsDeviceType.Null;
        }

        /// <summary>
        /// True when the current Editor should take the offscreen path, judged from the live Editor state.
        /// </summary>
        internal static bool IsActiveForCurrentEditor()
        {
            return ShouldRender(
                Application.isBatchMode,
                PlayModeViewSwitchBridge.GetMainViewKind(),
                SystemInfo.graphicsDeviceType);
        }

        /// <summary>
        /// Size of an offscreen render. It is the same size the coordinate conversions use, so the image,
        /// annotations, and input coordinates all agree.
        /// </summary>
        internal static Vector2Int GetRenderSize()
        {
            Vector2 gameViewSize = Handles.GetMainGameViewSize();
            return new Vector2Int(Mathf.RoundToInt(gameViewSize.x), Mathf.RoundToInt(gameViewSize.y));
        }

        /// <summary>
        /// Renders the Game cameras into a temporary RenderTexture. Must run on the editor main thread.
        /// Pair every call with <see cref="Release"/>.
        /// </summary>
        internal static RenderTexture RenderToTemporary()
        {
            Vector2Int size = GetRenderSize();
            RenderTexture target = RenderTexture.GetTemporary(size.x, size.y, DepthBufferBits, RenderTextureFormat.ARGB32);
            ClearTarget(target);
            GameViewBridge.RenderPlayModeCamerasInto(target);
            return target;
        }

        // Why clear: a pooled RenderTexture keeps the previous frame's pixels, and a scene with no Game camera
        // would otherwise read that stale frame back as the capture.
        private static void ClearTarget(RenderTexture target)
        {
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture.active = target;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = previousActive;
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
