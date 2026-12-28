using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which capture an omitted or explicit capture mode resolves to, by window name and Editor state.
    /// </summary>
    public sealed class ScreenshotCaptureModeResolverTests
    {
        /// <summary>
        /// Verifies auto captures the game by rendering it in Play Mode, and outside it only when no Play Mode view is
        /// open, and captures any other named window as a window in every state.
        /// </summary>
        [TestCase("Game", true, true, CaptureMode.rendering)]
        [TestCase("Game", true, false, CaptureMode.rendering)]
        [TestCase("Game", false, true, CaptureMode.window)]
        [TestCase("Game", false, false, CaptureMode.rendering)]
        [TestCase("gAME", true, true, CaptureMode.rendering)]
        [TestCase("Simulator", true, true, CaptureMode.rendering)]
        [TestCase("simulator", false, false, CaptureMode.rendering)]
        [TestCase("", true, true, CaptureMode.rendering)]
        [TestCase("Inspector", true, true, CaptureMode.window)]
        [TestCase("Inspector", true, false, CaptureMode.window)]
        [TestCase("Inspector", false, false, CaptureMode.window)]
        [TestCase("Game Settings", true, true, CaptureMode.window)]
        public void Resolve_WhenAuto_FollowsWindowNameAndEditorState(
            string windowName,
            bool isPlaying,
            bool hasPlayModeView,
            CaptureMode expected)
        {
            ScreenshotSchema request = new ScreenshotSchema { WindowName = windowName };

            Assert.That(ScreenshotCaptureModeResolver.Resolve(request, isPlaying, hasPlayModeView), Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies auto with an annotation renders the game, whose picture the annotation is drawn on, even while a tab
        /// that a window capture would take is open.
        /// </summary>
        [Test]
        public void Resolve_WhenAutoWithAnnotation_ReturnsRendering()
        {
            ScreenshotSchema request = new ScreenshotSchema { AnnotateElements = true };

            Assert.That(ScreenshotCaptureModeResolver.Resolve(request, false, true), Is.EqualTo(CaptureMode.rendering));
        }

        /// <summary>
        /// Verifies an explicit mode wins over the Editor state, with GameView as another name for rendering.
        /// </summary>
        [TestCase(CaptureMode.window, CaptureMode.window)]
        [TestCase(CaptureMode.rendering, CaptureMode.rendering)]
        [TestCase(CaptureMode.GameView, CaptureMode.rendering)]
        public void Resolve_WhenExplicit_IgnoresEditorState(CaptureMode requested, CaptureMode expected)
        {
            ScreenshotSchema request = new ScreenshotSchema { CaptureMode = requested };

            Assert.That(ScreenshotCaptureModeResolver.Resolve(request, true, false), Is.EqualTo(expected));
            Assert.That(ScreenshotCaptureModeResolver.Resolve(request, false, true), Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies the names of the resolved modes in the response.
        /// </summary>
        [TestCase(CaptureMode.window, "window")]
        [TestCase(CaptureMode.rendering, "rendering")]
        public void ToWireName_ReturnsTheModeName(CaptureMode resolved, string expected)
        {
            Assert.That(ScreenshotCaptureModeResolver.ToWireName(resolved), Is.EqualTo(expected));
        }
    }
}
