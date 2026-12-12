using NUnit.Framework;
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
    }
}
