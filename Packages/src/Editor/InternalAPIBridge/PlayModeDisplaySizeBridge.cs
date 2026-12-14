using System;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Sets the size Unity renders a display's Game cameras at when no Play Mode view is doing it.
    /// Why: Unity keeps that size per display, a camera without a target texture takes its pixel size from it,
    /// and only a Play Mode view ever writes it. Unity exposes the setter only internally.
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

            if (size.x <= 0 || size.y <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(size), size, "A render size needs a positive width and height.");
            }

            // Why a throwaway view: the setter lives on a view, and a new view does nothing until it is attached,
            // because only attaching creates its native side. Attaching to no window creates it without putting
            // anything on screen, which is what Unity does to a view it takes out of a window.
            GUIView view = ScriptableObject.CreateInstance<GUIView>();
            view.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                view.SetWindow(null);
                view.SetDisplayViewSize(displayIndex, size);
            }
            finally
            {
                // Why destroy at once: a recording calls this once per frame, and the size stays after the view is gone.
                UnityEngine.Object.DestroyImmediate(view);
            }
        }
    }
}
