using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Bridge for the active Play Mode view RenderTexture via reflection.
    /// Uses PlayModeView so both GameView and Device Simulator windows work.
    /// </summary>
    public static class GameViewBridge
    {
        private const string PlayModeViewTypeName = "UnityEditor.PlayModeView";
        private const string GetMainPlayModeViewMethodName = "GetMainPlayModeView";
        private const string TargetTextureFieldName = "m_TargetTexture";

        private static Type _playModeViewType;
        private static MethodInfo _getMainPlayModeViewMethod;
        private static FieldInfo _targetTextureField;
        private static bool _memberSearchDone;

        /// <summary>
        /// Get the active Play Mode view's composited RenderTexture
        /// (cameras + Screen Space Overlay Canvas).
        /// </summary>
        /// <returns>The RenderTexture, or null if the view or field is unavailable</returns>
        public static RenderTexture GetRenderTexture()
        {
            EnsureMembersResolved();

            EditorWindow playModeView = FindMainPlayModeView();
            if (playModeView == null || _targetTextureField == null)
            {
                return null;
            }

            return _targetTextureField.GetValue(playModeView) as RenderTexture;
        }

        /// <summary>
        /// Renders the Play Mode cameras straight into target, without a Play Mode view.
        /// Why: a batch Editor has no window, so GetRenderTexture stays null and this is the only way to get a frame.
        /// Must run during the repaint of a view (see <see cref="ViewPaintJob"/>).
        /// </summary>
        /// <param name="target">Destination RenderTexture, sized like the Game view</param>
        public static void RenderPlayModeCamerasInto(RenderTexture target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            // Why only during a repaint: Unity starts and finishes the graphics device's frame around a view's repaint.
            // On the Built-in pipeline this render leaves a frame open when it runs anywhere else, and the next Editor
            // window that paints logs an error, which pauses Play Mode when the Console's Error Pause is on.
            if (Event.current == null || Event.current.type != EventType.Repaint)
            {
                throw new InvalidOperationException("The Game cameras can only render during the repaint of a view.");
            }

            // Why create: Unity's own Play Mode view renders only into a created texture (PlayModeView checks
            // IsCreated), so a pooled texture that is not created yet is created first.
            // Why throw: when the texture cannot be created, the camera render silently produces nothing, and the
            // capture would come back black without any error. Stop here so the caller reports the real cause.
            if (!target.IsCreated() && !target.Create())
            {
                throw new InvalidOperationException("The render target could not be created, so the Game cameras cannot render into it.");
            }

            // Why renderIMGUI is true: a GUI Editor's Game view draws OnGUI output, so a windowless capture without
            // it would silently miss UI that the same scene shows in a window. No gizmos: they are an Editor aid.
            // Why compile synchronously: while a shader variant compiles asynchronously, Unity draws with a cyan
            // placeholder. A Game view keeps repainting until the real shader is ready, but a capture renders once,
            // so it would keep the placeholder. Compiling synchronously for this one render shows the real shaders.
            // Why the project setting: the Play Mode camera render takes the async compilation state from
            // EditorSettings.asyncShaderCompilation itself, so changing ShaderUtil.allowAsyncCompilation around the
            // call has no effect.
            // Why restore the dirty flag too: the setter marks the project settings dirty even when the value is put
            // back, and a dirty flag left behind would make the next save rewrite ProjectSettings/EditorSettings.asset.
            UnityEngine.Object editorSettings = Unsupported.GetSerializedAssetInterfaceSingleton("EditorSettings");
            bool wasDirty = EditorUtility.IsDirty(editorSettings);
            bool allowedAsync = EditorSettings.asyncShaderCompilation;
            EditorSettings.asyncShaderCompilation = false;
            try
            {
                EditorGUIUtility.RenderPlayModeViewCamerasInternal(target, 0, Vector2.zero, false, true);
            }
            finally
            {
                EditorSettings.asyncShaderCompilation = allowedAsync;
                if (!wasDirty)
                {
                    EditorUtility.ClearDirty(editorSettings);
                }
            }
        }

        /// <summary>
        /// Requests a Play Mode view redraw so m_TargetTexture drops Screen Space Overlay canvases
        /// that were just deactivated.
        /// </summary>
        public static void RepaintMainPlayModeView()
        {
            EnsureMembersResolved();

            EditorWindow playModeView = FindMainPlayModeView();
            if (playModeView == null)
            {
                return;
            }

            playModeView.Repaint();
        }

        /// <summary>
        /// Brings the tab of the main Play Mode view to the front of its dock area when another tab covers it.
        /// Why: Unity does not render a covered view, so its RenderTexture keeps the last picture from before.
        /// This does not bring Unity itself to the front.
        /// </summary>
        /// <returns>True when the tab was covered; the view then needs Editor frames to lay out and render</returns>
        public static bool ShowMainPlayModeViewTabIfCovered()
        {
            EnsureMembersResolved();

            EditorWindow playModeView = FindMainPlayModeView();
            return playModeView != null && ShowTabIfCovered(playModeView);
        }

        internal static bool ShowTabIfCovered(EditorWindow window)
        {
            Debug.Assert(window != null, "window must not be null");

            // Despite its name, hasFocus tells whether the window is the visible tab of its dock area.
            if (window.hasFocus)
            {
                return false;
            }

            window.ShowTab();
            return true;
        }

        /// <summary>
        /// Clears the Play Mode view RT immediately after overlay hide.
        /// Why: scenes with no camera never rewrite m_TargetTexture, so a deactivated Screen Space
        /// Overlay leaves its last composite in the RT forever.
        /// </summary>
        public static void ClearMainPlayModeViewRenderTexture()
        {
            RenderTexture renderTexture = GetRenderTexture();
            if (renderTexture == null)
            {
                return;
            }

            RenderTexture previousActive = RenderTexture.active;
            RenderTexture.active = renderTexture;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = previousActive;
        }

        /// <summary>
        /// Resolve m_TargetTexture on the PlayModeView declaring type.
        /// Must not use a derived Type: GetField does not return private fields declared on base types.
        /// </summary>
        internal static FieldInfo ResolveTargetTextureField(Type playModeViewType)
        {
            Debug.Assert(playModeViewType != null, "playModeViewType must not be null");

            return playModeViewType.GetField(
                TargetTextureFieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
        }

        private static EditorWindow FindMainPlayModeView()
        {
            if (_getMainPlayModeViewMethod == null)
            {
                return null;
            }

            return _getMainPlayModeViewMethod.Invoke(null, null) as EditorWindow;
        }

        private static void EnsureMembersResolved()
        {
            if (_memberSearchDone)
            {
                return;
            }
            _memberSearchDone = true;

            _playModeViewType = typeof(Editor).Assembly.GetType(PlayModeViewTypeName);
            if (_playModeViewType == null)
            {
                Debug.LogWarning("[GameViewBridge] PlayModeView type not found");
                return;
            }

            _getMainPlayModeViewMethod = _playModeViewType.GetMethod(
                GetMainPlayModeViewMethodName,
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (_getMainPlayModeViewMethod == null)
            {
                Debug.LogWarning("[GameViewBridge] GetMainPlayModeView method not found");
                return;
            }

            // why: private base fields are invisible to GetField on derived types (GameView / SimulatorWindow)
            _targetTextureField = ResolveTargetTextureField(_playModeViewType);
            if (_targetTextureField == null)
            {
                Debug.LogWarning("[GameViewBridge] m_TargetTexture field not found on PlayModeView");
            }
        }
    }
}
