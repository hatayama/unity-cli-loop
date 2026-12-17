using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Runs rendering code inside the paint of an Editor view, the only place where Unity itself renders the Play Mode
    /// cameras, without a window the user would notice: macOS does not show the window, and Linux shows a transparent
    /// window of one pixel in the top left corner of the screen while the code runs. Only a Linux desktop without a
    /// compositor draws that pixel.
    /// </summary>
    public static class OffscreenViewPaint
    {
        private const string ShowModeFieldName = "m_ShowMode";
        private const string CreateNativeWindowMethodName = "Internal_Show";
        private const string BringLiveMethodName = "Internal_BringLiveAfterCreation";

        private sealed class PaintView : GUIView
        {
            internal ViewPaintJob Job;

            protected override void OldOnGUI()
            {
                Job?.RunDuringRepaint();
            }
        }

        /// <summary>
        /// Runs render once inside a view paint and returns when it has finished. An exception from render reaches
        /// the caller. Must run on the editor main thread, outside any other paint.
        /// </summary>
        /// <param name="pixelSize">Size of the view; Screen keeps reporting the size of the view painted last</param>
        /// <param name="render">Rendering code</param>
        public static void Run(Vector2Int pixelSize, Action render)
        {
            if (pixelSize.x <= 0 || pixelSize.y <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(pixelSize), pixelSize, "A view needs a positive width and height.");
            }

            ViewPaintJob job = new ViewPaintJob(render);
            // Why a new window for every paint: a kept window would have to survive domain reloads, and it would stay in
            // the Editor's window list between commands. Creating one takes a few milliseconds.
            ContainerWindow window = ScriptableObject.CreateInstance<ContainerWindow>();
            PaintView view = ScriptableObject.CreateInstance<PaintView>();
            try
            {
                window.hideFlags = HideFlags.HideAndDontSave;
                window.m_DontSaveToLayout = true;
                view.hideFlags = HideFlags.HideAndDontSave;
                CreateNativeWindow(window, view);
                ResizeView(view, pixelSize);
                view.Job = job;
                view.RepaintImmediately();
                job.ThrowUnlessFinished();
            }
            finally
            {
                DestroyIfAlive(view);
                CloseWindow(window);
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

        // Why after the creation: only a window that exists natively knows the scale of its screen.
        private static void ResizeView(PaintView view, Vector2Int pixelSize)
        {
            Vector2 pointSize = (Vector2)pixelSize / view.GetBackingScaleFactor();
            view.position = new Rect(Vector2.zero, pointSize);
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
