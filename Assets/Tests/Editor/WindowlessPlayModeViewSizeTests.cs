using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which Editors keep the windowless Play Mode view size themselves. Each case changes one condition
    /// from an Editor that does, so a missing check cannot hide behind another one.
    /// </summary>
    [TestFixture]
    public class WindowlessPlayModeViewSizeTests
    {
        /// <summary>
        /// Verifies macOS and Linux batch Editors with a graphics device and no Play Mode view keep the size.
        /// </summary>
        [Test]
        public void IsKeptHere_ForMacAndLinuxBatchEditorsWithoutView_ReturnsTrue()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.OSXEditor, PlayModeViewKind.None, GraphicsDeviceType.Metal),
                Is.True);
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.LinuxEditor, PlayModeViewKind.None, GraphicsDeviceType.Vulkan),
                Is.True);
        }

        /// <summary>
        /// Verifies a Windows batch Editor does not, so the view without a window never runs there.
        /// </summary>
        [Test]
        public void IsKeptHere_ForWindowsBatchEditor_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.WindowsEditor, PlayModeViewKind.None, GraphicsDeviceType.Direct3D11),
                Is.False);
        }

        /// <summary>
        /// Verifies a GUI Editor does not: its Play Mode views write the size whenever they paint.
        /// </summary>
        [Test]
        public void IsKeptHere_ForGuiEditor_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(false, RuntimePlatform.OSXEditor, PlayModeViewKind.None, GraphicsDeviceType.Metal),
                Is.False);
        }

        /// <summary>
        /// Verifies an open Game view, Simulator, or other Play Mode view keeps its own size.
        /// </summary>
        [Test]
        public void IsKeptHere_WithPlayModeView_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.OSXEditor, PlayModeViewKind.GameView, GraphicsDeviceType.Metal),
                Is.False);
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.OSXEditor, PlayModeViewKind.Simulator, GraphicsDeviceType.Metal),
                Is.False);
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.OSXEditor, PlayModeViewKind.Other, GraphicsDeviceType.Metal),
                Is.False);
        }

        /// <summary>
        /// Verifies a batch Editor without a graphics device does not: no camera renders there.
        /// </summary>
        [Test]
        public void IsKeptHere_WithoutGraphicsDevice_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.LinuxEditor, PlayModeViewKind.None, GraphicsDeviceType.Null),
                Is.False);
        }
    }
}
