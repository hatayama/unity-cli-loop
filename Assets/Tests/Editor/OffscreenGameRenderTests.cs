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
        /// Verifies a batch Editor with no Play Mode view and a rendering device takes the offscreen path.
        /// </summary>
        [Test]
        public void ShouldRenderForBatchEditorWithoutPlayModeView()
        {
            Assert.That(
                OffscreenGameRender.ShouldRender(true, PlayModeViewKind.None, GraphicsDeviceType.Metal),
                Is.True);
        }

        /// <summary>
        /// Verifies a GUI Editor keeps reading its own Play Mode view instead of rendering offscreen.
        /// </summary>
        [Test]
        public void ShouldNotRenderInGuiEditor()
        {
            Assert.That(
                OffscreenGameRender.ShouldRender(false, PlayModeViewKind.None, GraphicsDeviceType.Metal),
                Is.False);
        }

        /// <summary>
        /// Verifies an existing Play Mode view of any kind is used as the source instead of an offscreen render.
        /// </summary>
        [Test]
        public void ShouldNotRenderWhenPlayModeViewExists()
        {
            Assert.That(
                OffscreenGameRender.ShouldRender(true, PlayModeViewKind.GameView, GraphicsDeviceType.Metal),
                Is.False);
            Assert.That(
                OffscreenGameRender.ShouldRender(true, PlayModeViewKind.Simulator, GraphicsDeviceType.Metal),
                Is.False);
            Assert.That(
                OffscreenGameRender.ShouldRender(true, PlayModeViewKind.Other, GraphicsDeviceType.Metal),
                Is.False);
        }

        /// <summary>
        /// Verifies a Null graphics device never takes the offscreen path, because nothing would render into it.
        /// </summary>
        [Test]
        public void ShouldNotRenderOnNullGraphicsDevice()
        {
            Assert.That(
                OffscreenGameRender.ShouldRender(true, PlayModeViewKind.None, GraphicsDeviceType.Null),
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
