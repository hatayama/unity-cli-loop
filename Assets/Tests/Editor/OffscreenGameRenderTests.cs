using NUnit.Framework;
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
            RenderTexture callerTarget = RenderTexture.GetTemporary(8, 8, 0);
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture renderTarget = null;
            try
            {
                RenderTexture.active = callerTarget;
                renderTarget = OffscreenGameRender.RenderToTemporary();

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
    }
}
