using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Runs rendering code inside the paint of an Editor view, the only place where Unity itself renders the Play Mode
    /// cameras, without a window the user would notice: macOS does not show the window, and Linux and Windows show a
    /// window of one pixel in the top left corner of the screen from the first render until the paint is disposed,
    /// transparent on Linux and with an alpha of 1 in 255 on Windows. Only a Linux desktop without a compositor draws
    /// that pixel. Renders through one paint share its window, which costs a
    /// few milliseconds to create; dispose the paint once its renders are done, at the latest before a domain reload,
    /// which the window would otherwise outlive.
    /// </summary>
    public sealed class OffscreenViewPaint : IDisposable
    {
        private const string ShowModeFieldName = "m_ShowMode";
        private const string CreateNativeWindowMethodName = "Internal_Show";
        private const string BringLiveMethodName = "Internal_BringLiveAfterCreation";

        private sealed class PaintView : GUIView
        {
            internal ViewPaintJob Job;

            // Why from the last paint: outside one, Unity tells the scale of the screen only through
            // GUIView.GetBackingScaleFactor, which some supported versions lack (2022.3 before 2022.3.23f1, and 2023.1).
            private float _screenScale = 1f;
            private float _scaleOfSize;

            internal void PaintAtPixelSize(Vector2Int pixelSize)
            {
                _scaleOfSize = _screenScale;
                position = new Rect(Vector2.zero, (Vector2)pixelSize / _scaleOfSize);
                RepaintImmediately();
            }

            protected override void OldOnGUI()
            {
                _screenScale = EditorGUIUtility.pixelsPerPoint;
                // Why not run it at another scale: the view would not have the requested size in pixels.
                if (_screenScale == _scaleOfSize)
                {
                    Job?.RunDuringRepaint();
                }
            }
        }

        private ContainerWindow _window;
        private PaintView _view;
        private bool _disposed;

        /// <summary>
        /// Runs render once inside a view paint and returns when it has finished. An exception from render reaches
        /// the caller, and the paint can still run the next render. Must run on the editor main thread, outside any
        /// other paint.
        /// </summary>
        /// <param name="pixelSize">Size of the view; Screen keeps reporting the size of the view painted last</param>
        /// <param name="render">Rendering code</param>
        public void Run(Vector2Int pixelSize, Action render)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(OffscreenViewPaint));
            }

            if (pixelSize.x <= 0 || pixelSize.y <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(pixelSize), pixelSize, "A view needs a positive width and height.");
            }

            ViewPaintJob job = new ViewPaintJob(render);
            PaintView view = GetOrCreateView();
            view.Job = job;
            try
            {
                view.PaintAtPixelSize(pixelSize);
                if (!job.HasStarted)
                {
                    // Why again: a paint that finds a new scale, as the first one of a view can, only tells the view the
                    // scale that its size depends on.
                    view.PaintAtPixelSize(pixelSize);
                }
            }
            finally
            {
                // Why clear it: Unity may repaint the kept view on its own between renders.
                view.Job = null;
            }

            job.ThrowUnlessFinished();
        }

        /// <summary>
        /// Closes the window of the paint. Later renders throw.
        /// </summary>
        public void Dispose()
        {
            _disposed = true;
            DestroyWindow();
        }

        private PaintView GetOrCreateView()
        {
            // Why also a destroyed one: Unity reports a destroyed object as null, and anything may have destroyed the
            // window, for example when it closes every window on a layout change.
            if (_view != null && _window != null)
            {
                return _view;
            }

            DestroyWindow();
            ContainerWindow window = ScriptableObject.CreateInstance<ContainerWindow>();
            PaintView view = ScriptableObject.CreateInstance<PaintView>();
            window.hideFlags = HideFlags.HideAndDontSave;
            window.m_DontSaveToLayout = true;
            view.hideFlags = HideFlags.HideAndDontSave;
            _window = window;
            _view = view;
            bool created = false;
            try
            {
                CreateNativeWindow(window, view);
                created = true;
            }
            finally
            {
                // Why: a window that failed halfway would be taken for a working one by the next render.
                if (!created)
                {
                    DestroyWindow();
                }
            }

            return view;
        }

        private void DestroyWindow()
        {
            PaintView view = _view;
            ContainerWindow window = _window;
            _view = null;
            _window = null;
            // Why restore: closing the window can leave another view's render texture active, as on Linux Unity 2022.3
            // while a Game view is open, and the caller's reads would then run against that texture.
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                DestroyIfAlive(view);
                if (window != null)
                {
                    CloseWindow(window);
                }
            }
            finally
            {
                RenderTexture.active = previousActive;
            }
        }

        // Why not ContainerWindow.Show: it brings the window live on every platform, which displays it. The window is only
        // created here, and brought live only on Linux, whose Unity 6 Editors paint no view of a window that is not.
        private static void CreateNativeWindow(ContainerWindow window, PaintView view)
        {
            // Why one pixel: Linux shows the window, and the view paints in its own size whatever the size of the window is.
            Rect windowRect = new Rect(0f, 0f, 1f, 1f);
            window.position = windowRect;
            // Why before the creation too: Linux shows the window at 32x32 when it has no view of its size yet.
            // Why not window.rootView: a window with a root view saves its position to the EditorPrefs, which every project
            // on the machine shares, each time it is resized or closed.
            view.SetWindowRecurse(window);
            view.position = windowRect;

            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
            // Why a popup: it has no taskbar button and no title bar.
            int showMode = (int)ShowMode.PopupMenu;
            FieldInfo showModeField = typeof(ContainerWindow).GetField(ShowModeFieldName, Flags);
            // Why name the parameter types: Unity 6000.6 and later have a second method with this name.
            Type[] parameterTypes = { typeof(Rect), typeof(int), typeof(Vector2), typeof(Vector2) };
            MethodInfo createMethod = typeof(ContainerWindow).GetMethod(
                CreateNativeWindowMethodName, Flags, null, parameterTypes, null);
            MethodInfo bringLiveMethod = typeof(ContainerWindow).GetMethod(BringLiveMethodName, Flags);
            if (showModeField == null || createMethod == null || bringLiveMethod == null)
            {
                throw new MissingMemberException(
                    "This Unity version has no ContainerWindow." + ShowModeFieldName + ", ContainerWindow."
                    + CreateNativeWindowMethodName + ", or ContainerWindow." + BringLiveMethodName
                    + ", so the Game cameras cannot render without a Play Mode view.");
            }

            showModeField.SetValue(window, showMode);
            createMethod.Invoke(window, new object[] { windowRect, showMode, windowRect.size, windowRect.size });
            // Why right after the creation: Linux shows the window and Windows shows it while it closes; a window made
            // transparent before either is never seen. Only a window that exists natively can be made transparent.
            window.SetInvisible();
            view.SetWindowRecurse(window);
            if (Application.platform == RuntimePlatform.LinuxEditor)
            {
                // Why not on macOS: there the view paints without it, and a window brought live would be displayed.
                bringLiveMethod.Invoke(window, new object[] { false, false, false });
            }

            // Why again: on Linux the view paints only after its window got a position with the view attached.
            window.position = windowRect;
        }

        private static void CloseWindow(ContainerWindow window)
        {
#if UNITY_6000_0_OR_NEWER
            // Why not Close: in a GUI Editor it also has the Window menu rebuilt, after every frame of a recording.
            DestroyIfAlive(window);
#else
            window.Close();
#endif
        }

        private static void DestroyIfAlive(UnityEngine.Object target)
        {
            if (target != null)
            {
                UnityEngine.Object.DestroyImmediate(target, true);
            }
        }
    }
}
