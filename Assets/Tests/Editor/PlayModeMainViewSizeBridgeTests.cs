using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the main size that Screen reports can be set without any Editor window, which puts a macOS or Linux
    /// batch Editor back at the windowless size after a Game window closes. That Screen follows the size is checked
    /// in Play Mode by WindowlessPlayModeViewSizeKeeperTests, because Edit Mode Screen does not follow it.
    /// </summary>
    [TestFixture]
    public class PlayModeMainViewSizeBridgeTests
    {
        private const string GuiViewTypeName = "UnityEditor.GUIView";

        [SetUp]
        public void SetUp()
        {
            // Why not on Windows: the package sets sizes without a window on macOS and Linux only, and on Windows
            // a view opened and closed right before a render has crashed the Editor, so the view is never run there.
            if (UnityEngine.Application.platform == RuntimePlatform.WindowsEditor)
            {
                Assert.Ignore("The main size is set without a window on macOS and Linux only.");
            }
        }

        /// <summary>
        /// Verifies a call leaves no view behind, because the batch Editor makes one whenever a closed window left
        /// another size behind.
        /// </summary>
        [Test]
        public void SetMainPlayModeViewSizeWithoutWindow_LeavesNoViewBehind()
        {
            Type viewType = typeof(EditorWindow).Assembly.GetType(GuiViewTypeName);
            Assert.That(viewType, Is.Not.Null, "Unity's view type must exist for the count to mean anything");
            int viewCountBefore = Resources.FindObjectsOfTypeAll(viewType).Length;

            // Why the current main size: setting it again changes nothing the rest of the Editor could notice.
            PlayModeDisplaySizeBridge.SetMainPlayModeViewSizeWithoutWindow(ReadMainGameViewSize());

            Assert.That(Resources.FindObjectsOfTypeAll(viewType).Length, Is.EqualTo(viewCountBefore));
        }

        /// <summary>
        /// Verifies a zero width and a zero height are both rejected before any view is made.
        /// </summary>
        [Test]
        public void SetMainPlayModeViewSizeWithoutWindow_RejectsSizeThatIsNotPositive()
        {
            Type viewType = typeof(EditorWindow).Assembly.GetType(GuiViewTypeName);
            int viewCountBefore = Resources.FindObjectsOfTypeAll(viewType).Length;

            Assert.Throws<ArgumentOutOfRangeException>(
                () => PlayModeDisplaySizeBridge.SetMainPlayModeViewSizeWithoutWindow(new Vector2Int(0, 480)));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => PlayModeDisplaySizeBridge.SetMainPlayModeViewSizeWithoutWindow(new Vector2Int(640, 0)));
            Assert.That(Resources.FindObjectsOfTypeAll(viewType).Length, Is.EqualTo(viewCountBefore));
        }

        private static Vector2Int ReadMainGameViewSize()
        {
            Vector2 size = GameViewCoordinateUtility.GetMainGameViewSize();
            return new Vector2Int(Mathf.RoundToInt(size.x), Mathf.RoundToInt(size.y));
        }
    }
}
