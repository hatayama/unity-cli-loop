using System;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Sets the two sizes a Play Mode view writes, when no Play Mode view is doing it: the size Unity renders a
    /// display's Game cameras at, and the main size that Screen reports in Play Mode.
    /// Why: Unity keeps the render size per display and a camera without a target texture takes its pixel size from
    /// it; only a Play Mode view ever writes either size, and Unity exposes the setters only internally.
    /// </summary>
    public static class PlayModeDisplaySizeBridge
    {
        // Why eight: Unity renders to at most eight displays (the Game view's Display menu lists Display 1 to 8).
        private const int DisplayCount = 8;

        /// <summary>
        /// Sets the render size of one display through window, the way a Play Mode view does for its own display.
        /// </summary>
        /// <param name="window">Window that is already shown; Unity reaches the setter through its view</param>
        /// <param name="displayIndex">Index of the display whose cameras are about to render</param>
        /// <param name="size">Render size in pixels</param>
        public static void SetDisplaySize(EditorWindow window, int displayIndex, Vector2 size)
        {
            if (window == null)
            {
                throw new ArgumentNullException(nameof(window));
            }

            window.SetDisplayViewSize(displayIndex, size);
        }

        /// <summary>
        /// Sets the main size that Screen reports in Play Mode through window, the way the main Play Mode view does.
        /// Screen takes the new size on a later frame, not in the frame of this call.
        /// </summary>
        /// <param name="window">Window that is already shown; Unity reaches the setter through its view</param>
        /// <param name="size">Size in pixels</param>
        public static void SetMainPlayModeViewSize(EditorWindow window, Vector2 size)
        {
            if (window == null)
            {
                throw new ArgumentNullException(nameof(window));
            }

            window.SetMainPlayModeViewSize(size);
        }

        /// <summary>
        /// Sets the render size of one display without any Editor window, and leaves nothing behind.
        /// </summary>
        /// <param name="displayIndex">Index of the display whose cameras are about to render, from 0 to 7</param>
        /// <param name="size">Render size in pixels; both sides must be positive</param>
        public static void SetDisplaySizeWithoutWindow(int displayIndex, Vector2Int size)
        {
            if (displayIndex < 0 || displayIndex >= DisplayCount)
            {
                throw new ArgumentOutOfRangeException(nameof(displayIndex), displayIndex, "Unity has displays 0 to 7 only.");
            }

            RequirePositive(size);
            ApplyThroughViewWithoutWindow(view => view.SetDisplayViewSize(displayIndex, size));
        }

        /// <summary>
        /// Sets the main size that Screen reports in Play Mode without any Editor window, and leaves nothing behind.
        /// Screen takes the new size on a later frame, not in the frame of this call.
        /// </summary>
        /// <param name="size">Size in pixels; both sides must be positive</param>
        public static void SetMainPlayModeViewSizeWithoutWindow(Vector2Int size)
        {
            RequirePositive(size);
            ApplyThroughViewWithoutWindow(view => view.SetMainPlayModeViewSize(size));
        }

        private static void RequirePositive(Vector2Int size)
        {
            if (size.x <= 0 || size.y <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(size), size, "A Play Mode view size needs a positive width and height.");
            }
        }

        // Why a throwaway view: the setters live on a view, and a new view does nothing until it is attached,
        // because only attaching creates its native side. Attaching to no window creates it without putting
        // anything on screen, which is what Unity does to a view it takes out of a window.
        private static void ApplyThroughViewWithoutWindow(Action<GUIView> apply)
        {
            GUIView view = ScriptableObject.CreateInstance<GUIView>();
            view.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                view.SetWindow(null);
                apply(view);
            }
            finally
            {
                // Why destroy at once: a recording calls this once per frame, and the size stays after the view is gone.
                UnityEngine.Object.DestroyImmediate(view);
            }
        }
    }
}
