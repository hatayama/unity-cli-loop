using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which Editors need a hidden host window before they render the Game cameras offscreen.
    /// </summary>
    [TestFixture]
    public class OffscreenRenderHostWindowTests
    {
        /// <summary>
        /// Verifies a Windows batch Editor needs the host window, because its offscreen render crashes without an OS window.
        /// </summary>
        [Test]
        public void IsRequiredForWindowsBatchEditor()
        {
            Assert.That(
                OffscreenRenderHostWindow.IsRequired(true, RuntimePlatform.WindowsEditor),
                Is.True);
        }

        /// <summary>
        /// Verifies a Windows GUI Editor gets no host window, because it already has its own windows.
        /// </summary>
        [Test]
        public void IsNotRequiredForWindowsGuiEditor()
        {
            Assert.That(
                OffscreenRenderHostWindow.IsRequired(false, RuntimePlatform.WindowsEditor),
                Is.False);
        }

        /// <summary>
        /// Verifies batch Editors on macOS and Linux get no host window, so their windowless render stays as it is.
        /// </summary>
        [Test]
        public void IsNotRequiredForBatchEditorOnOtherPlatforms()
        {
            Assert.That(
                OffscreenRenderHostWindow.IsRequired(true, RuntimePlatform.OSXEditor),
                Is.False);
            Assert.That(
                OffscreenRenderHostWindow.IsRequired(true, RuntimePlatform.LinuxEditor),
                Is.False);
        }
    }
}
