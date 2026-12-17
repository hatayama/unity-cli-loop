using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies when a capture renders the Game cameras offscreen instead of reading a Play Mode view.
    /// </summary>
    [TestFixture]
    public class OffscreenGameRenderTests
    {
        /// <summary>
        /// Verifies batch Editors on every platform take the offscreen path when they have no Play Mode view and a
        /// rendering device.
        /// </summary>
        [Test]
        public void ShouldRenderForBatchEditorWithoutPlayModeView()
        {
            Assert.That(
                OffscreenGameRender.ShouldRender(true, RuntimePlatform.OSXEditor, PlayModeViewKind.None, GraphicsDeviceType.Metal),
                Is.True);
            Assert.That(
                OffscreenGameRender.ShouldRender(true, RuntimePlatform.LinuxEditor, PlayModeViewKind.None, GraphicsDeviceType.Vulkan),
                Is.True);
            Assert.That(
                OffscreenGameRender.ShouldRender(true, RuntimePlatform.WindowsEditor, PlayModeViewKind.None, GraphicsDeviceType.Direct3D11),
                Is.True);
        }

        /// <summary>
        /// Verifies macOS and Linux GUI Editors with no Play Mode view render offscreen, since there is no view to read.
        /// </summary>
        [Test]
        public void ShouldRenderForMacAndLinuxGuiEditorsWithoutPlayModeView()
        {
            Assert.That(
                OffscreenGameRender.ShouldRender(false, RuntimePlatform.OSXEditor, PlayModeViewKind.None, GraphicsDeviceType.Metal),
                Is.True);
            Assert.That(
                OffscreenGameRender.ShouldRender(false, RuntimePlatform.LinuxEditor, PlayModeViewKind.None, GraphicsDeviceType.Vulkan),
                Is.True);
        }

        /// <summary>
        /// Verifies a Windows GUI Editor never renders offscreen, because it does not keep the size such a render uses.
        /// </summary>
        [Test]
        public void ShouldNotRenderInWindowsGuiEditor()
        {
            Assert.That(
                OffscreenGameRender.ShouldRender(false, RuntimePlatform.WindowsEditor, PlayModeViewKind.None, GraphicsDeviceType.Direct3D11),
                Is.False);
        }

        /// <summary>
        /// Verifies an existing Play Mode view of any kind is used as the source instead of an offscreen render, in
        /// batch and GUI Editors alike.
        /// </summary>
        [Test]
        public void ShouldNotRenderWhenPlayModeViewExists()
        {
            Assert.That(
                OffscreenGameRender.ShouldRender(true, RuntimePlatform.OSXEditor, PlayModeViewKind.GameView, GraphicsDeviceType.Metal),
                Is.False);
            Assert.That(
                OffscreenGameRender.ShouldRender(true, RuntimePlatform.OSXEditor, PlayModeViewKind.Simulator, GraphicsDeviceType.Metal),
                Is.False);
            Assert.That(
                OffscreenGameRender.ShouldRender(true, RuntimePlatform.OSXEditor, PlayModeViewKind.Other, GraphicsDeviceType.Metal),
                Is.False);
            Assert.That(
                OffscreenGameRender.ShouldRender(false, RuntimePlatform.OSXEditor, PlayModeViewKind.GameView, GraphicsDeviceType.Metal),
                Is.False);
            Assert.That(
                OffscreenGameRender.ShouldRender(false, RuntimePlatform.LinuxEditor, PlayModeViewKind.Simulator, GraphicsDeviceType.Vulkan),
                Is.False);
        }

        /// <summary>
        /// Verifies a Null graphics device never takes the offscreen path, because nothing would render into it.
        /// </summary>
        [Test]
        public void ShouldNotRenderOnNullGraphicsDevice()
        {
            Assert.That(
                OffscreenGameRender.ShouldRender(true, RuntimePlatform.OSXEditor, PlayModeViewKind.None, GraphicsDeviceType.Null),
                Is.False);
            Assert.That(
                OffscreenGameRender.ShouldRender(false, RuntimePlatform.LinuxEditor, PlayModeViewKind.None, GraphicsDeviceType.Null),
                Is.False);
        }

        /// <summary>
        /// Verifies a batch Editor with a Null graphics device is detected, so rendering capture fails at once.
        /// </summary>
        [Test]
        public void DetectsBatchEditorWithoutGraphicsDevice()
        {
            Assert.That(
                OffscreenGameRender.IsBatchWithoutGraphicsDevice(true, GraphicsDeviceType.Null),
                Is.True);
        }

        /// <summary>
        /// Verifies a GUI Editor with a Null graphics device is not classed as a batch failure.
        /// </summary>
        [Test]
        public void DoesNotDetectGuiEditorWithoutGraphicsDevice()
        {
            Assert.That(
                OffscreenGameRender.IsBatchWithoutGraphicsDevice(false, GraphicsDeviceType.Null),
                Is.False);
        }

        /// <summary>
        /// Verifies a batch Editor with a real graphics device is not classed as a missing-device failure.
        /// </summary>
        [Test]
        public void DoesNotDetectBatchEditorWithGraphicsDevice()
        {
            Assert.That(
                OffscreenGameRender.IsBatchWithoutGraphicsDevice(true, GraphicsDeviceType.Metal),
                Is.False);
        }

        /// <summary>
        /// Verifies a Windows batch Editor resets the render size through its hidden host window.
        /// </summary>
        [Test]
        public void ChooseDisplaySizeResetUsesHostWindowForWindowsBatchEditor()
        {
            Assert.That(
                OffscreenGameRender.ChooseDisplaySizeReset(true, RuntimePlatform.WindowsEditor),
                Is.EqualTo(OffscreenGameRender.DisplaySizeReset.ThroughHostWindow));
        }

        /// <summary>
        /// Verifies macOS and Linux Editors, GUI or batch, reset the render size through a view without a window.
        /// </summary>
        [Test]
        public void ChooseDisplaySizeResetUsesViewWithoutWindowForMacAndLinuxEditors()
        {
            Assert.That(
                OffscreenGameRender.ChooseDisplaySizeReset(true, RuntimePlatform.OSXEditor),
                Is.EqualTo(OffscreenGameRender.DisplaySizeReset.WithoutWindow));
            Assert.That(
                OffscreenGameRender.ChooseDisplaySizeReset(true, RuntimePlatform.LinuxEditor),
                Is.EqualTo(OffscreenGameRender.DisplaySizeReset.WithoutWindow));
            Assert.That(
                OffscreenGameRender.ChooseDisplaySizeReset(false, RuntimePlatform.OSXEditor),
                Is.EqualTo(OffscreenGameRender.DisplaySizeReset.WithoutWindow));
            Assert.That(
                OffscreenGameRender.ChooseDisplaySizeReset(false, RuntimePlatform.LinuxEditor),
                Is.EqualTo(OffscreenGameRender.DisplaySizeReset.WithoutWindow));
        }

        /// <summary>
        /// Verifies a Windows GUI Editor resets nothing, so the view without a window never runs on Windows, not even
        /// from tests.
        /// </summary>
        [Test]
        public void ChooseDisplaySizeResetDoesNothingInWindowsGuiEditor()
        {
            Assert.That(
                OffscreenGameRender.ChooseDisplaySizeReset(false, RuntimePlatform.WindowsEditor),
                Is.EqualTo(OffscreenGameRender.DisplaySizeReset.None));
        }

        /// <summary>
        /// Verifies RenderToTemporary leaves RenderTexture.active as the caller had it and returns a target sized like the Game view.
        /// </summary>
        [Test]
        public void RenderToTemporaryRestoresActiveRenderTexture()
        {
            IgnoreOnNullGraphicsDevice();

            RenderTexture callerTarget = RenderTexture.GetTemporary(8, 8, 0);
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture renderTarget = null;
            try
            {
                RenderTexture.active = callerTarget;
                using (OffscreenViewPaint paint = new OffscreenViewPaint())
                {
                    renderTarget = OffscreenGameRender.RenderToTemporary(paint);
                }

                Assert.That(RenderTexture.active, Is.SameAs(callerTarget));
                Vector2Int expectedSize = OffscreenGameRender.GetRenderSize();
                Assert.That(renderTarget.width, Is.EqualTo(expectedSize.x));
                Assert.That(renderTarget.height, Is.EqualTo(expectedSize.y));
            }
            finally
            {
                if (renderTarget != null)
                {
                    OffscreenGameRender.Release(renderTarget);
                }
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(callerTarget);
            }
        }

        /// <summary>
        /// Verifies the Game cameras refuse to render outside a view's repaint, where the Built-in pipeline would leave
        /// the graphics device's frame open.
        /// </summary>
        [Test]
        public void RenderPlayModeCamerasIntoThrowsOutsideARepaint()
        {
            RenderTexture target = RenderTexture.GetTemporary(8, 8, 24);
            try
            {
                Assert.Throws<System.InvalidOperationException>(() => GameViewBridge.RenderPlayModeCamerasInto(target));
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
            }
        }

        /// <summary>
        /// Verifies the Game cameras render with asynchronous shader compilation turned off even when the project
        /// setting allows it, so a capture never keeps the placeholder Unity draws while a variant is still compiling.
        /// </summary>
        [Test]
        public void RenderPlayModeCamerasIntoCompilesShadersSynchronouslyWhileRendering()
        {
            IgnoreOnNullGraphicsDevice();

            Object editorSettings = GetEditorSettingsObject();
            bool originalSetting = EditorSettings.asyncShaderCompilation;
            bool originalDirty = EditorUtility.IsDirty(editorSettings);
            GameObject cameraObject = new GameObject("AsyncShaderCompilationProbeCamera");
            RenderTexture target = RenderTexture.GetTemporary(8, 8, 24);
            RenderTexture previousActive = RenderTexture.active;
            bool cameraRendered = false;
            bool allowAsyncDuringRender = true;
            Camera probeCamera = cameraObject.AddComponent<Camera>();
            probeCamera.targetDisplay = 0;

            void RecordAllowAsync(Camera camera)
            {
                if (camera != probeCamera)
                {
                    return;
                }
                cameraRendered = true;
                allowAsyncDuringRender = ShaderUtil.allowAsyncCompilation;
            }

            void RecordAllowAsyncInPipeline(ScriptableRenderContext context, Camera camera)
            {
                RecordAllowAsync(camera);
            }

            // Why both: a render pipeline asset (URP, HDRP) raises only beginCameraRendering, the Built-in pipeline
            // only Camera.onPreRender.
            RenderPipelineManager.beginCameraRendering += RecordAllowAsyncInPipeline;
            Camera.onPreRender += RecordAllowAsync;
            try
            {
                // Why force true: when the project already compiles synchronously, the test would pass without the fix.
                EditorSettings.asyncShaderCompilation = true;

                using (OffscreenViewPaint paint = new OffscreenViewPaint())
                {
                    paint.Run(
                        new Vector2Int(target.width, target.height),
                        () => GameViewBridge.RenderPlayModeCamerasInto(target));
                }

                Assert.That(cameraRendered, Is.True, "The probe camera never rendered, so nothing was checked.");
                Assert.That(allowAsyncDuringRender, Is.False);
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= RecordAllowAsyncInPipeline;
                Camera.onPreRender -= RecordAllowAsync;
                RestoreEditorSettings(editorSettings, originalSetting, originalDirty);
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(cameraObject);
            }
        }

        /// <summary>
        /// Verifies rendering the Game cameras leaves the project's async shader compilation setting on when it was on.
        /// </summary>
        [Test]
        public void RenderPlayModeCamerasIntoKeepsAsyncShaderCompilationSettingOn()
        {
            IgnoreOnNullGraphicsDevice();

            EditorSettingsAfterRender after = RenderFromEditorSettings(true, false);

            Assert.That(after.AsyncShaderCompilation, Is.True);
        }

        /// <summary>
        /// Verifies rendering the Game cameras leaves the project's async shader compilation setting off when it was off.
        /// </summary>
        [Test]
        public void RenderPlayModeCamerasIntoKeepsAsyncShaderCompilationSettingOff()
        {
            IgnoreOnNullGraphicsDevice();

            EditorSettingsAfterRender after = RenderFromEditorSettings(false, false);

            Assert.That(after.AsyncShaderCompilation, Is.False);
        }

        /// <summary>
        /// Verifies rendering the Game cameras leaves clean project settings clean, so no later save rewrites
        /// ProjectSettings/EditorSettings.asset.
        /// </summary>
        [Test]
        public void RenderPlayModeCamerasIntoLeavesCleanEditorSettingsClean()
        {
            IgnoreOnNullGraphicsDevice();

            EditorSettingsAfterRender after = RenderFromEditorSettings(true, false);

            Assert.That(after.Dirty, Is.False);
        }

        /// <summary>
        /// Verifies rendering the Game cameras keeps project settings dirty when they were dirty before, so unsaved
        /// changes made elsewhere are still saved.
        /// </summary>
        [Test]
        public void RenderPlayModeCamerasIntoKeepsDirtyEditorSettingsDirty()
        {
            IgnoreOnNullGraphicsDevice();

            EditorSettingsAfterRender after = RenderFromEditorSettings(true, true);

            Assert.That(after.Dirty, Is.True);
        }

        // Why ignore: a Null device renders nothing, so these render tests would check no real render.
        private static void IgnoreOnNullGraphicsDevice()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("A Null graphics device renders nothing.");
            }
        }

        private static Object GetEditorSettingsObject()
        {
            return Unsupported.GetSerializedAssetInterfaceSingleton("EditorSettings");
        }

        // Puts the project setting and its dirty flag back as the test found them, because both are Editor-wide and
        // would otherwise leak into other tests or into ProjectSettings/EditorSettings.asset.
        // Why set the dirty flag explicitly: a test may have cleared it on purpose, and putting back a value the setting
        // already holds is not guaranteed to mark it dirty again.
        private static void RestoreEditorSettings(Object editorSettings, bool setting, bool dirty)
        {
            EditorSettings.asyncShaderCompilation = setting;
            if (dirty)
            {
                EditorUtility.SetDirty(editorSettings);
            }
            else
            {
                EditorUtility.ClearDirty(editorSettings);
            }
        }

        // Renders the Game cameras starting from the given setting and dirty state, and returns what the render left
        // behind, restoring both afterwards.
        private static EditorSettingsAfterRender RenderFromEditorSettings(bool asyncBeforeRender, bool dirtyBeforeRender)
        {
            Object editorSettings = GetEditorSettingsObject();
            bool originalSetting = EditorSettings.asyncShaderCompilation;
            bool originalDirty = EditorUtility.IsDirty(editorSettings);
            RenderTexture target = RenderTexture.GetTemporary(8, 8, 24);
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                EditorSettings.asyncShaderCompilation = asyncBeforeRender;
                if (dirtyBeforeRender)
                {
                    EditorUtility.SetDirty(editorSettings);
                }
                else
                {
                    EditorUtility.ClearDirty(editorSettings);
                }
                Assume.That(EditorUtility.IsDirty(editorSettings), Is.EqualTo(dirtyBeforeRender));

                using (OffscreenViewPaint paint = new OffscreenViewPaint())
                {
                    paint.Run(
                        new Vector2Int(target.width, target.height),
                        () => GameViewBridge.RenderPlayModeCamerasInto(target));
                }

                return new EditorSettingsAfterRender(
                    EditorSettings.asyncShaderCompilation,
                    EditorUtility.IsDirty(editorSettings));
            }
            finally
            {
                RestoreEditorSettings(editorSettings, originalSetting, originalDirty);
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private readonly struct EditorSettingsAfterRender
        {
            public readonly bool AsyncShaderCompilation;
            public readonly bool Dirty;

            public EditorSettingsAfterRender(bool asyncShaderCompilation, bool dirty)
            {
                AsyncShaderCompilation = asyncShaderCompilation;
                Dirty = dirty;
            }
        }
    }
}
