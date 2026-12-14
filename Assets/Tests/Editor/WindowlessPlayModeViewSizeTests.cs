using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which Editors keep the windowless Play Mode view size themselves, and which of them close the Game
    /// view that set-game-view-size opened when it resets. Each case changes one condition from an Editor that does,
    /// so a missing check cannot hide behind another one.
    /// </summary>
    [TestFixture]
    public class WindowlessPlayModeViewSizeTests
    {
        /// <summary>
        /// Verifies macOS and Linux Editors with a graphics device and no Play Mode view keep the size, GUI and batch
        /// alike.
        /// </summary>
        [Test]
        public void IsKeptHere_ForMacAndLinuxEditorsWithoutView_ReturnsTrue()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(RuntimePlatform.OSXEditor, PlayModeViewKind.None, GraphicsDeviceType.Metal),
                Is.True);
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(RuntimePlatform.LinuxEditor, PlayModeViewKind.None, GraphicsDeviceType.Vulkan),
                Is.True);
        }

        /// <summary>
        /// Verifies a Windows Editor does not, so the view without a window never runs there.
        /// </summary>
        [Test]
        public void IsKeptHere_ForWindowsEditor_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(RuntimePlatform.WindowsEditor, PlayModeViewKind.None, GraphicsDeviceType.Direct3D11),
                Is.False);
        }

        /// <summary>
        /// Verifies an open Game view, Simulator, or other Play Mode view keeps its own size.
        /// </summary>
        [Test]
        public void IsKeptHere_WithPlayModeView_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(RuntimePlatform.OSXEditor, PlayModeViewKind.GameView, GraphicsDeviceType.Metal),
                Is.False);
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(RuntimePlatform.OSXEditor, PlayModeViewKind.Simulator, GraphicsDeviceType.Metal),
                Is.False);
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(RuntimePlatform.OSXEditor, PlayModeViewKind.Other, GraphicsDeviceType.Metal),
                Is.False);
        }

        /// <summary>
        /// Verifies an Editor without a graphics device does not: no camera renders there.
        /// </summary>
        [Test]
        public void IsKeptHere_WithoutGraphicsDevice_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(RuntimePlatform.OSXEditor, PlayModeViewKind.None, GraphicsDeviceType.Null),
                Is.False);
        }

        /// <summary>
        /// Verifies macOS and Linux batch Editors with a graphics device close the Game view they opened when they
        /// reset its size.
        /// </summary>
        [Test]
        public void ClosesOpenedWindowOnReset_ForMacAndLinuxBatchEditors_ReturnsTrue()
        {
            Assert.That(
                WindowlessPlayModeViewSize.ClosesOpenedWindowOnReset(true, RuntimePlatform.OSXEditor, GraphicsDeviceType.Metal),
                Is.True);
            Assert.That(
                WindowlessPlayModeViewSize.ClosesOpenedWindowOnReset(true, RuntimePlatform.LinuxEditor, GraphicsDeviceType.Vulkan),
                Is.True);
        }

        /// <summary>
        /// Verifies a GUI Editor never closes it: there the Game tab belongs to the person, though the Editor keeps
        /// the windowless size once no view is left.
        /// </summary>
        [Test]
        public void ClosesOpenedWindowOnReset_ForGuiEditor_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.ClosesOpenedWindowOnReset(false, RuntimePlatform.OSXEditor, GraphicsDeviceType.Metal),
                Is.False);
        }

        /// <summary>
        /// Verifies a Windows batch Editor does not, because it does not keep the windowless size.
        /// </summary>
        [Test]
        public void ClosesOpenedWindowOnReset_ForWindowsBatchEditor_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.ClosesOpenedWindowOnReset(true, RuntimePlatform.WindowsEditor, GraphicsDeviceType.Direct3D11),
                Is.False);
        }

        /// <summary>
        /// Verifies a batch Editor without a graphics device does not, because it does not keep the windowless size.
        /// </summary>
        [Test]
        public void ClosesOpenedWindowOnReset_WithoutGraphicsDevice_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.ClosesOpenedWindowOnReset(true, RuntimePlatform.OSXEditor, GraphicsDeviceType.Null),
                Is.False);
        }
    }
}
