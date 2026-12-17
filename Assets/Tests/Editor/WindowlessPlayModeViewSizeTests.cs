using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which Editors keep the windowless Play Mode view size themselves, when they reset it, which of them
    /// take another size, and that the others refuse to set it. Each case changes one condition from an Editor that
    /// does, so a missing check cannot hide behind another one.
    /// </summary>
    [TestFixture]
    public class WindowlessPlayModeViewSizeTests
    {
        /// <summary>
        /// Verifies every Editor with a graphics device and no Play Mode view keeps the size, GUI and batch alike, on
        /// every platform. A Windows GUI Editor did not before, so it kept a closed view's size.
        /// </summary>
        [Test]
        public void IsKeptHere_WithoutViewAndWithGraphicsDevice_ReturnsTrue()
        {
            Assert.That(WindowlessPlayModeViewSize.IsKeptHere(PlayModeViewKind.None, GraphicsDeviceType.Metal), Is.True);
            Assert.That(WindowlessPlayModeViewSize.IsKeptHere(PlayModeViewKind.None, GraphicsDeviceType.Vulkan), Is.True);
            Assert.That(WindowlessPlayModeViewSize.IsKeptHere(PlayModeViewKind.None, GraphicsDeviceType.Direct3D11), Is.True);
        }

        /// <summary>
        /// Verifies an open Game view, Simulator, or other Play Mode view keeps its own size.
        /// </summary>
        [Test]
        public void IsKeptHere_WithPlayModeView_ReturnsFalse()
        {
            Assert.That(WindowlessPlayModeViewSize.IsKeptHere(PlayModeViewKind.GameView, GraphicsDeviceType.Metal), Is.False);
            Assert.That(WindowlessPlayModeViewSize.IsKeptHere(PlayModeViewKind.Simulator, GraphicsDeviceType.Metal), Is.False);
            Assert.That(WindowlessPlayModeViewSize.IsKeptHere(PlayModeViewKind.Other, GraphicsDeviceType.Direct3D11), Is.False);
        }

        /// <summary>
        /// Verifies an Editor without a graphics device does not: no camera renders there.
        /// </summary>
        [Test]
        public void IsKeptHere_WithoutGraphicsDevice_ReturnsFalse()
        {
            Assert.That(WindowlessPlayModeViewSize.IsKeptHere(PlayModeViewKind.None, GraphicsDeviceType.Null), Is.False);
        }

        /// <summary>
        /// Verifies a batch Editor resets on leaving Edit Mode, so Awake and Start already see the windowless size.
        /// </summary>
        [Test]
        public void ChoosePlayModeEntryReset_ForBatchEditor_ReturnsExitingEditMode()
        {
            Assert.That(
                WindowlessPlayModeViewSize.ChoosePlayModeEntryReset(true),
                Is.EqualTo(PlayModeStateChange.ExitingEditMode));
        }

        /// <summary>
        /// Verifies a GUI Editor resets once Play Mode has started, because Unity may open a Game view while entering
        /// Play Mode and that view's size must win.
        /// </summary>
        [Test]
        public void ChoosePlayModeEntryReset_ForGuiEditor_ReturnsEnteredPlayMode()
        {
            Assert.That(
                WindowlessPlayModeViewSize.ChoosePlayModeEntryReset(false),
                Is.EqualTo(PlayModeStateChange.EnteredPlayMode));
        }

        /// <summary>
        /// Verifies a Play Mode view that was there at the previous tick and is gone now counts as closed, whatever
        /// kind it was.
        /// </summary>
        [Test]
        public void HasPlayModeViewClosed_WhenViewIsGoneNow_ReturnsTrue()
        {
            Assert.That(
                WindowlessPlayModeViewSize.HasPlayModeViewClosed(PlayModeViewKind.GameView, PlayModeViewKind.None),
                Is.True);
            Assert.That(
                WindowlessPlayModeViewSize.HasPlayModeViewClosed(PlayModeViewKind.Simulator, PlayModeViewKind.None),
                Is.True);
            Assert.That(
                WindowlessPlayModeViewSize.HasPlayModeViewClosed(PlayModeViewKind.Other, PlayModeViewKind.None),
                Is.True);
        }

        /// <summary>
        /// Verifies nothing counts as closed while no view is there, while a view stays, or when a view opens, so no
        /// size is set on those ticks.
        /// </summary>
        [Test]
        public void HasPlayModeViewClosed_WhenNoViewWentAway_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.HasPlayModeViewClosed(PlayModeViewKind.None, PlayModeViewKind.None),
                Is.False);
            Assert.That(
                WindowlessPlayModeViewSize.HasPlayModeViewClosed(PlayModeViewKind.GameView, PlayModeViewKind.GameView),
                Is.False);
            Assert.That(
                WindowlessPlayModeViewSize.HasPlayModeViewClosed(PlayModeViewKind.None, PlayModeViewKind.GameView),
                Is.False);
            Assert.That(
                WindowlessPlayModeViewSize.HasPlayModeViewClosed(PlayModeViewKind.GameView, PlayModeViewKind.Simulator),
                Is.False);
        }

        /// <summary>
        /// Verifies a batch Editor with a graphics device takes another windowless size.
        /// </summary>
        [Test]
        public void IsSettable_ForBatchEditorWithGraphicsDevice_ReturnsTrue()
        {
            Assert.That(WindowlessPlayModeViewSize.IsSettable(true, GraphicsDeviceType.Direct3D11), Is.True);
        }

        /// <summary>
        /// Verifies a GUI Editor does not: there a size change opens the Game view the person works with, though a
        /// GUI Editor keeps the windowless size once no view is left.
        /// </summary>
        [Test]
        public void IsSettable_ForGuiEditor_ReturnsFalse()
        {
            Assert.That(WindowlessPlayModeViewSize.IsSettable(false, GraphicsDeviceType.Direct3D11), Is.False);
        }

        /// <summary>
        /// Verifies a batch Editor without a graphics device does not, because it does not keep the windowless size.
        /// </summary>
        [Test]
        public void IsSettable_WithoutGraphicsDevice_ReturnsFalse()
        {
            Assert.That(WindowlessPlayModeViewSize.IsSettable(true, GraphicsDeviceType.Null), Is.False);
        }

        /// <summary>
        /// Verifies the tracker reports a closed view once, on the first tick without the view, and reports nothing on
        /// a first tick that never saw a view.
        /// </summary>
        [Test]
        public void ViewCloseTracker_ReportsEachCloseOnce()
        {
            WindowlessPlayModeViewSize.ViewCloseTracker tracker = new WindowlessPlayModeViewSize.ViewCloseTracker();

            Assert.That(tracker.ObserveClosed(PlayModeViewKind.None), Is.False);
            Assert.That(tracker.ObserveClosed(PlayModeViewKind.GameView), Is.False);
            Assert.That(tracker.ObserveClosed(PlayModeViewKind.None), Is.True);
            Assert.That(tracker.ObserveClosed(PlayModeViewKind.None), Is.False);
        }

        /// <summary>
        /// Verifies starting from no view forgets a view seen before, so a view of the last Play Mode session that
        /// closed in Edit Mode does not count as closing in the next session.
        /// </summary>
        [Test]
        public void ViewCloseTracker_StartFromNoView_ForgetsViewSeenBefore()
        {
            WindowlessPlayModeViewSize.ViewCloseTracker tracker = new WindowlessPlayModeViewSize.ViewCloseTracker();
            tracker.ObserveClosed(PlayModeViewKind.GameView);

            tracker.StartFrom(PlayModeViewKind.None);

            Assert.That(tracker.ObserveClosed(PlayModeViewKind.None), Is.False);
        }

        /// <summary>
        /// Verifies starting from an open view reports its close on the first tick without it, so a view that closes
        /// before the first Play Mode tick still counts.
        /// </summary>
        [Test]
        public void ViewCloseTracker_StartFromOpenView_ReportsItsClose()
        {
            WindowlessPlayModeViewSize.ViewCloseTracker tracker = new WindowlessPlayModeViewSize.ViewCloseTracker();

            tracker.StartFrom(PlayModeViewKind.GameView);

            Assert.That(tracker.ObserveClosed(PlayModeViewKind.None), Is.True);
        }

        /// <summary>
        /// Verifies an Editor without a graphics device may not set the windowless size, because that has never run
        /// there.
        /// </summary>
        [Test]
        public void RequireKeptHere_WithoutGraphicsDevice_Throws()
        {
            Assert.Throws<InvalidOperationException>(() => WindowlessPlayModeViewSize.RequireKeptHere(GraphicsDeviceType.Null));
        }

        /// <summary>
        /// Verifies an Editor with a graphics device may set it, a Windows GUI Editor included.
        /// </summary>
        [Test]
        public void RequireKeptHere_WithGraphicsDevice_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => WindowlessPlayModeViewSize.RequireKeptHere(GraphicsDeviceType.Direct3D11));
            Assert.DoesNotThrow(() => WindowlessPlayModeViewSize.RequireKeptHere(GraphicsDeviceType.Metal));
        }
    }
}
