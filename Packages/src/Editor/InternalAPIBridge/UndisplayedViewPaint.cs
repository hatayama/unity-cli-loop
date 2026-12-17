using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Runs rendering code inside the paint of an Editor view, the only place where Unity itself renders the Play Mode
    /// cameras, without putting a window on the screen on macOS and Linux. On Windows, Unity 6 shows the window for a few
    /// milliseconds when it is closed.
    /// </summary>
    public static class UndisplayedViewPaint
    {
        private const string ShowModeFieldName = "m_ShowMode";
        private const string CreateNativeWindowMethodName = "Internal_Show";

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
                CreateNativeWindow(window, view, pixelSize);
                Resize(window, view, pixelSize);
                view.Job = job;
                view.RepaintImmediately();
                job.ThrowUnlessFinished();
            }
            finally
            {
                window.Close();
                DestroyIfAlive(view);
                DestroyIfAlive(window);
            }
        }

        // Why not ContainerWindow.Show: it also brings the window live, which displays it. A view paints as soon as its
        // window exists natively, so the window is only created here and the OS never shows it.
        private static void CreateNativeWindow(ContainerWindow window, PaintView view, Vector2Int largestSize)
        {
            Rect initialRect = new Rect(0f, 0f, 1f, 1f);
            window.position = initialRect;
            window.rootView = view;
            view.position = initialRect;

            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
            // Why a popup: it has no taskbar button and no title bar, so the view fills the window.
            int showMode = (int)ShowMode.PopupMenu;
            FieldInfo showModeField = typeof(ContainerWindow).GetField(ShowModeFieldName, Flags);
            // Why name the parameter types: Unity 6000.6 and later have a second method with this name.
            Type[] parameterTypes = { typeof(Rect), typeof(int), typeof(Vector2), typeof(Vector2) };
            MethodInfo createMethod = typeof(ContainerWindow).GetMethod(
                CreateNativeWindowMethodName, Flags, null, parameterTypes, null);
            if (showModeField == null || createMethod == null)
            {
                throw new MissingMemberException(
                    "This Unity version has no ContainerWindow." + ShowModeFieldName + " or ContainerWindow."
                    + CreateNativeWindowMethodName + ", so the Game cameras cannot render without a Play Mode view.");
            }

            showModeField.SetValue(window, showMode);
            createMethod.Invoke(window, new object[] { initialRect, showMode, initialRect.size, (Vector2)largestSize });
            view.SetWindowRecurse(window);
        }

        // Why after the creation: only a window that exists natively knows the scale of its screen.
        private static void Resize(ContainerWindow window, PaintView view, Vector2Int pixelSize)
        {
            Vector2 pointSize = (Vector2)pixelSize / view.GetBackingScaleFactor();
            window.position = new Rect(Vector2.zero, pointSize);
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
