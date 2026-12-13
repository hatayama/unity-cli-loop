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
    }
}
