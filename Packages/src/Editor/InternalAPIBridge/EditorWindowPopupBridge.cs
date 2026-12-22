using System;
using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Opens and paints an Editor popup window without Unity asking the OS to give it the keyboard focus.
    /// Why: the public EditorWindow.ShowPopup always requests the focus, and Unity exposes the variant without
    /// that request, and the synchronous repaint, only internally.
    /// Why internal: only the Editor tests paint a window of their own around offscreen renders; captures paint
    /// through OffscreenViewPaint.
    /// </summary>
    internal static class EditorWindowPopupBridge
    {
        /// <summary>
        /// Shows window the way EditorWindow.ShowPopup does, except that the window is not activated, so the
        /// application the user is working in keeps the foreground and the keyboard.
        /// </summary>
        /// <param name="window">Window that has not been shown yet</param>
        public static void ShowPopupWithoutFocus(EditorWindow window)
        {
            if (window == null)
            {
                throw new ArgumentNullException(nameof(window));
            }

            // Why PopupMenu: it is the mode ShowPopup itself uses, so only the focus request differs.
            window.ShowPopupWithMode(ShowMode.PopupMenu, false);
        }

        /// <summary>
        /// Paints window before returning, instead of on a later Editor tick as EditorWindow.Repaint does.
        /// </summary>
        /// <param name="window">Window that is already shown</param>
        public static void RepaintImmediately(EditorWindow window)
        {
            if (window == null)
            {
                throw new ArgumentNullException(nameof(window));
            }

            window.RepaintImmediately();
        }
    }
}
