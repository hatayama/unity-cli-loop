using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Runs rendering code inside the paint of an Editor view, the only place where Unity itself renders the Play Mode
    /// cameras, without putting a window on the screen.
    /// </summary>
    // Why inside a paint: Unity starts and finishes the graphics device's frame around a view's paint. On the Built-in
    // pipeline the camera render leaves a frame open when it runs anywhere else, and the next Editor window paint then
    // logs an error, which pauses Play Mode when the Console's Error Pause is on.
    internal static class UndisplayedViewPaint
    {
        private const string ShowModeFieldName = "m_ShowMode";
        private const string CreateNativeWindowMethodName = "Internal_Show";

        private sealed class PaintView : GUIView
        {
            private Action _render;
            private ExceptionDispatchInfo _failure;

            internal void PaintNow(Action render)
            {
                _render = render;
                RepaintImmediately();

                _failure?.Throw();
                if (_render != null)
                {
                    throw new InvalidOperationException("Unity did not paint the undisplayed view, so nothing was rendered.");
                }
            }

            protected override void OldOnGUI()
            {
                if (_render == null || Event.current.type != EventType.Repaint)
                {
                    return;
                }

                Action render = _render;
                _render = null;
                // Why save the state: a camera render can run the scene's OnGUI, which would otherwise replace the
                // GUI state of this paint. Unity's own Play Mode view does the same.
                SavedGUIState savedState = SavedGUIState.Create();
                try
                {
                    render();
                }
                catch (Exception exception)
                {
                    // Why not let it through: this method is called from native code, which only logs an exception,
                    // and the caller would take the failed render for a finished one.
                    _failure = ExceptionDispatchInfo.Capture(exception);
                }
                finally
                {
                    savedState.ApplyAndForget();
                }
            }
        }

        /// <summary>
        /// Runs render once inside a view paint and returns when it has finished. An exception from render reaches
        /// the caller. Must run on the editor main thread, outside any other paint.
        /// </summary>
        /// <param name="pixelSize">Size of the view; Screen keeps reporting the size of the view painted last</param>
        /// <param name="render">Rendering code</param>
        internal static void Run(Vector2Int pixelSize, Action render)
        {
            if (pixelSize.x <= 0 || pixelSize.y <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(pixelSize), pixelSize, "A view needs a positive width and height.");
            }

            if (render == null)
            {
                throw new ArgumentNullException(nameof(render));
            }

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
                view.PaintNow(render);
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
