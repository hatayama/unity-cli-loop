using System;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Empty Editor window that gives a Windows batch Editor an OS window to render offscreen against.
    /// It is hidden as soon as it exists, so the batch Editor still shows nothing on screen.
    /// </summary>
    // Why it exists: on Windows, Unity's Play Mode camera render (EditorGUIUtility.RenderPlayModeViewCamerasInternal)
    // crashes the Editor natively in GfxDevice::CloneRenderSurface when the Editor has no OS window at all,
    // which is the normal state of a batch Editor. Any live window prevents the crash, and it keeps doing so
    // while hidden.
    // Why not an object that is never shown: an EditorWindow instance that was never shown has no OS window, and
    // the render crashes the same way.
    internal sealed class OffscreenRenderHostWindow : EditorWindow
    {
        internal const string WindowTitle = "UnityCliLoopOffscreenRenderHost";

        // Why this small: the window is visible for the moment between the show call and the hide call, so it should
        // cover as little of the screen as Unity allows.
        private const float WindowEdgeLength = 1f;

        private ViewPaintJob _paintJob;

        /// <summary>
        /// True for the Editors whose offscreen render crashes without an OS window: batch Editors on Windows.
        /// Why not GUI: a GUI Editor always has its main window.
        /// Why not macOS or Linux: their batch Editors render offscreen without any window.
        /// </summary>
        internal static bool IsRequired(bool isBatchMode, RuntimePlatform platform)
        {
            return isBatchMode && platform == RuntimePlatform.WindowsEditor;
        }

        /// <summary>
        /// Makes sure the current Editor has a hidden host window when it needs one, and readies it for a render of
        /// renderSize. Must run on the editor main thread, right before the offscreen render.
        /// </summary>
        internal static void PrepareForRender(Vector2Int renderSize)
        {
            if (!IsRequired(Application.isBatchMode, Application.platform))
            {
                return;
            }

            OffscreenRenderHostWindow[] windows = FindHiddenAndPainted();
            ApplyRenderSize(windows, renderSize);
        }

        /// <summary>
        /// Runs render once inside a paint of the hidden host window and returns when it has finished. An exception from
        /// render reaches the caller. Call <see cref="PrepareForRender"/> first.
        /// </summary>
        internal static void RunInsidePaint(Action render)
        {
            OffscreenRenderHostWindow[] windows = Resources.FindObjectsOfTypeAll<OffscreenRenderHostWindow>();
            if (windows.Length == 0)
            {
                throw new InvalidOperationException("There is no host window to render in. PrepareForRender opens it.");
            }

            ViewPaintJob job = new ViewPaintJob(render);
            OffscreenRenderHostWindow window = windows[0];
            window._paintJob = job;
            try
            {
                EditorWindowPopupBridge.RepaintImmediately(window);
            }
            finally
            {
                window._paintJob = null;
            }

            job.ThrowUnlessFinished();
        }

        private void OnGUI()
        {
            _paintJob?.RunDuringRepaint();
        }

        /// <summary>
        /// Sets both sizes a Play Mode view writes, the main size that Screen reports and display 1's render size,
        /// through the hidden host window. Must run on the editor main thread, in an Editor where
        /// <see cref="IsRequired"/> holds.
        /// </summary>
        // Why through this window: a Windows batch Editor has no other window to reach the setters through, and a view
        // without a window, which macOS and Linux use instead, has crashed a later render on Windows.
        internal static void ApplyPlayModeViewSize(Vector2Int size)
        {
            Debug.Assert(
                IsRequired(Application.isBatchMode, Application.platform),
                "only an Editor that needs the host window sets sizes through it");
            OffscreenRenderHostWindow[] windows = FindHiddenAndPainted();
            foreach (OffscreenRenderHostWindow window in windows)
            {
                PlayModeDisplaySizeBridge.SetMainPlayModeViewSize(window, size);
                PlayModeDisplaySizeBridge.SetDisplaySize(window, OffscreenGameRender.RenderedDisplayIndex, size);
            }
        }

        // Returns the host windows of the current Editor, opening one when there is none, each hidden and painted.
        private static OffscreenRenderHostWindow[] FindHiddenAndPainted()
        {
            // Why search instead of caching: the window outlives a domain reload while a static field does not.
            OffscreenRenderHostWindow[] existingWindows = Resources.FindObjectsOfTypeAll<OffscreenRenderHostWindow>();
            if (existingWindows.Length > 0)
            {
                // Why hide on every call: Unity may show the window again, and a window left visible would break
                // the promise that a batch Editor puts nothing on screen.
                if (WindowsWindowVisibility.HideCurrentProcessWindows(WindowTitle) > 0)
                {
                    Paint(existingWindows);
                    return existingWindows;
                }

                DestroyWithoutOsWindow(existingWindows);
            }

            OffscreenRenderHostWindow openedWindow = Open();
            if (WindowsWindowVisibility.HideCurrentProcessWindows(WindowTitle) > 0)
            {
                // Why only after the hide: the first paint takes much longer than opening, so painting first would keep
                // the window on screen for that whole time.
                OffscreenRenderHostWindow[] openedWindows = new OffscreenRenderHostWindow[] { openedWindow };
                Paint(openedWindows);
                return openedWindows;
            }

            // Why close first: the window was shown but could not be found to hide it. Closing it leaves nothing
            // visible, and leaves no instance behind that would make every later render fail the same way.
            openedWindow.Close();

            // Why throw: rendering without the OS window crashes the whole Editor, so failing this one command
            // with a message is the safe outcome.
            throw new InvalidOperationException(
                "The hidden host window for offscreen rendering could not be found, so this batch Editor cannot render the Game cameras or set the Play Mode view size.");
        }

        // Why not Close: these instances have lost their OS window, and Close reaches for that window. Unity never
        // shows such an instance again, so keeping one would fail every later render until the Editor restarts.
        private static void DestroyWithoutOsWindow(OffscreenRenderHostWindow[] windows)
        {
            foreach (OffscreenRenderHostWindow window in windows)
            {
                DestroyImmediate(window, true);
            }
        }

        private static OffscreenRenderHostWindow Open()
        {
            OffscreenRenderHostWindow window = CreateInstance<OffscreenRenderHostWindow>();
            // Why HideAndDontSave: the window is an implementation detail, so it must not be written into the
            // user's window layout or unloaded as an unused asset.
            window.hideFlags = HideFlags.HideAndDontSave;
            window.titleContent = new GUIContent(WindowTitle);
            window.position = new Rect(0f, 0f, WindowEdgeLength, WindowEdgeLength);
            bool isShown = false;
            try
            {
                // Why a popup: a popup window has no taskbar button and never becomes the process main window, so
                // tools that look for the Editor's main window still see a batch Editor without one.
                // Why not ShowPopup: it activates the window, and Windows can then make it the foreground window,
                // which takes the keyboard away from the application the user is typing in until the hide call.
                EditorWindowPopupBridge.ShowPopupWithoutFocus(window);
                isShown = true;
            }
            finally
            {
                // Why destroy: when the show call throws, Unity leaves the instance attached to a view that has no OS
                // window, and it can never be shown again.
                if (!isShown)
                {
                    DestroyImmediate(window, true);
                }
            }

            return window;
        }

        // Why paint before every render: once another Editor window has been opened and closed, the render crashes
        // natively again until this window paints, whether that window was closed before this one opened or
        // after. Painting right before each render makes that order irrelevant, and Unity itself would paint the
        // window only on a later Editor tick.
        // Why restore RenderTexture.active: the repaint resets it, and the caller may be in the middle of its
        // own rendering.
        private static void Paint(OffscreenRenderHostWindow[] windows)
        {
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                foreach (OffscreenRenderHostWindow window in windows)
                {
                    EditorWindowPopupBridge.RepaintImmediately(window);
                }
            }
            finally
            {
                RenderTexture.active = previousActive;
            }
        }

        // Why before every render: see OffscreenGameRender.PrepareDisplayForRender; a closed Game window leaves its
        // size behind as the display's render size.
        // Why through these windows: on Windows the size is set through the host window that was just painted,
        // because that is the path verified there. macOS and Linux set it through a view without a window.
        private static void ApplyRenderSize(OffscreenRenderHostWindow[] windows, Vector2Int renderSize)
        {
            foreach (OffscreenRenderHostWindow window in windows)
            {
                PlayModeDisplaySizeBridge.SetDisplaySize(window, OffscreenGameRender.RenderedDisplayIndex, renderSize);
            }
        }
    }
}
