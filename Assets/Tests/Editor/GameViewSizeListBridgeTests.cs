using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which Game View size entries the size list bridge treats as owned, the only guard in
    /// front of removing entries from the user-wide size list, and that applying a size always lands on a live
    /// Game View.
    /// </summary>
    public sealed class GameViewSizeListBridgeTests
    {
        // Why its own base text: the entry lands in the user-wide size list, so it must never match one a user or
        // set-game-view-size made, and the cleanup removes exactly it.
        private const string TestBaseText = "uloop-bridge-test";

        /// <summary>
        /// Verifies a size applied after the last Play Mode view closed opens a new Game View. Unity keeps
        /// returning the closed view as the main one, and applying to it would change nothing on screen.
        /// </summary>
        [Test]
        public void ApplyCustomSize_AfterLastPlayModeViewClosed_OpensNewGameView()
        {
            Assume.That(
                PlayModeViewSwitchBridge.GetMainViewKind(),
                Is.EqualTo(PlayModeViewKind.None),
                "needs an Editor with no Play Mode view open, such as a batch Editor");
            Assume.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null), "needs a graphics device to open a window");

            EditorWindow closedView = PlayModeViewSwitchBridge.OpenView(PlayModeViewKind.GameView);
            try
            {
                // Why read the kind: Unity caches the main view only when asked, and the bug needs that cache.
                Assert.That(PlayModeViewSwitchBridge.GetMainViewKind(), Is.EqualTo(PlayModeViewKind.GameView));
                closedView.Close();

                GameViewSizeListBridge.ApplyCustomSize(320, 200, TestBaseText);

                Assert.That(PlayModeViewSwitchBridge.GetMainViewKind(), Is.EqualTo(PlayModeViewKind.GameView));
                Assert.That(GameViewSizeListBridge.GetSelectedSizeBaseText(), Is.EqualTo(TestBaseText));
            }
            finally
            {
                if (PlayModeViewSwitchBridge.GetMainViewKind() != PlayModeViewKind.None)
                {
                    PlayModeViewSwitchBridge.GetMainViewWindow().Close();
                }

                GameViewSizeListBridge.RemoveCustomSizes(TestBaseText);
            }
        }

        [Test]
        public void IsOwnedSize_FixedResolutionWithExactBaseText_IsOwned()
        {
            // Verifies a fixed-resolution entry named exactly like the owned base text is claimed.
            Assert.That(GameViewSizeListBridge.IsOwnedSize("uloop", true, "uloop"), Is.True);
        }

        [Test]
        public void IsOwnedSize_BaseTextOnlyStartingWithOwnedName_IsNotOwned()
        {
            // Verifies a user entry whose name merely starts with the owned base text is left alone.
            Assert.That(GameViewSizeListBridge.IsOwnedSize("uloop-phone", true, "uloop"), Is.False);
        }

        [Test]
        public void IsOwnedSize_AspectRatioWithExactBaseText_IsNotOwned()
        {
            // Verifies an aspect-ratio entry is never claimed, because the tool only adds fixed resolutions.
            Assert.That(GameViewSizeListBridge.IsOwnedSize("uloop", false, "uloop"), Is.False);
        }
    }
}
