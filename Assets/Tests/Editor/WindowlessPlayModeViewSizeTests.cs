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
    /// Verifies which Editors keep the windowless Play Mode view size themselves, how each of them sets it, when a
    /// Windows batch Editor resets it, which of them close the Game view that set-game-view-size opened when it
    /// resets, and that the others refuse to set it. Each case changes one condition from an Editor that does, so a
    /// missing check cannot hide behind another one.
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
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.OSXEditor, PlayModeViewKind.None, GraphicsDeviceType.Metal),
                Is.True);
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(false, RuntimePlatform.OSXEditor, PlayModeViewKind.None, GraphicsDeviceType.Metal),
                Is.True);
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.LinuxEditor, PlayModeViewKind.None, GraphicsDeviceType.Vulkan),
                Is.True);
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(false, RuntimePlatform.LinuxEditor, PlayModeViewKind.None, GraphicsDeviceType.Vulkan),
                Is.True);
        }

        /// <summary>
        /// Verifies a Windows batch Editor with a graphics device and no Play Mode view keeps the size.
        /// </summary>
        [Test]
        public void IsKeptHere_ForWindowsBatchEditorWithoutView_ReturnsTrue()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.WindowsEditor, PlayModeViewKind.None, GraphicsDeviceType.Direct3D11),
                Is.True);
        }

        /// <summary>
        /// Verifies a Windows GUI Editor does not, so its behavior stays as it was.
        /// </summary>
        [Test]
        public void IsKeptHere_ForWindowsGuiEditor_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(false, RuntimePlatform.WindowsEditor, PlayModeViewKind.None, GraphicsDeviceType.Direct3D11),
                Is.False);
        }

        /// <summary>
        /// Verifies an open Game view, Simulator, or other Play Mode view keeps its own size, on Windows too.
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
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.WindowsEditor, PlayModeViewKind.GameView, GraphicsDeviceType.Direct3D11),
                Is.False);
        }

        /// <summary>
        /// Verifies an Editor without a graphics device does not: no camera renders there.
        /// </summary>
        [Test]
        public void IsKeptHere_WithoutGraphicsDevice_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.OSXEditor, PlayModeViewKind.None, GraphicsDeviceType.Null),
                Is.False);
            Assert.That(
                WindowlessPlayModeViewSize.IsKeptHere(true, RuntimePlatform.WindowsEditor, PlayModeViewKind.None, GraphicsDeviceType.Null),
                Is.False);
        }

        /// <summary>
        /// Verifies a Windows batch Editor sets the size through the hidden host window, because a view without a
        /// window has crashed a later render there.
        /// </summary>
        [Test]
        public void ChooseResetPath_ForWindowsBatchEditor_ReturnsThroughHostWindow()
        {
            Assert.That(
                WindowlessPlayModeViewSize.ChooseResetPath(true, RuntimePlatform.WindowsEditor),
                Is.EqualTo(WindowlessPlayModeViewSize.ResetPath.ThroughHostWindow));
        }

        /// <summary>
        /// Verifies macOS and Linux Editors, GUI and batch alike, keep setting the size through a view without a
        /// window.
        /// </summary>
        [Test]
        public void ChooseResetPath_ForMacAndLinuxEditors_ReturnsWithoutWindow()
        {
            Assert.That(
                WindowlessPlayModeViewSize.ChooseResetPath(true, RuntimePlatform.OSXEditor),
                Is.EqualTo(WindowlessPlayModeViewSize.ResetPath.WithoutWindow));
            Assert.That(
                WindowlessPlayModeViewSize.ChooseResetPath(false, RuntimePlatform.OSXEditor),
                Is.EqualTo(WindowlessPlayModeViewSize.ResetPath.WithoutWindow));
            Assert.That(
                WindowlessPlayModeViewSize.ChooseResetPath(true, RuntimePlatform.LinuxEditor),
                Is.EqualTo(WindowlessPlayModeViewSize.ResetPath.WithoutWindow));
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
        /// Verifies nothing counts as closed while no view is there, while a view stays, or when a view opens, so the
        /// host window is not touched on those ticks.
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
        /// Verifies macOS, Linux, and Windows batch Editors with a graphics device close the Game view they opened
        /// when they reset its size.
        /// </summary>
        [Test]
        public void ClosesOpenedWindowOnReset_ForBatchEditorsThatKeepSize_ReturnsTrue()
        {
            Assert.That(
                WindowlessPlayModeViewSize.ClosesOpenedWindowOnReset(true, RuntimePlatform.OSXEditor, GraphicsDeviceType.Metal),
                Is.True);
            Assert.That(
                WindowlessPlayModeViewSize.ClosesOpenedWindowOnReset(true, RuntimePlatform.LinuxEditor, GraphicsDeviceType.Vulkan),
                Is.True);
            Assert.That(
                WindowlessPlayModeViewSize.ClosesOpenedWindowOnReset(true, RuntimePlatform.WindowsEditor, GraphicsDeviceType.Direct3D11),
                Is.True);
        }

        /// <summary>
        /// Verifies a GUI Editor never closes it: there the Game tab belongs to the person, though a macOS or Linux
        /// GUI Editor keeps the windowless size once no view is left.
        /// </summary>
        [Test]
        public void ClosesOpenedWindowOnReset_ForGuiEditor_ReturnsFalse()
        {
            Assert.That(
                WindowlessPlayModeViewSize.ClosesOpenedWindowOnReset(false, RuntimePlatform.OSXEditor, GraphicsDeviceType.Metal),
                Is.False);
            Assert.That(
                WindowlessPlayModeViewSize.ClosesOpenedWindowOnReset(false, RuntimePlatform.WindowsEditor, GraphicsDeviceType.Direct3D11),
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
            Assert.That(
                WindowlessPlayModeViewSize.ClosesOpenedWindowOnReset(true, RuntimePlatform.WindowsEditor, GraphicsDeviceType.Null),
                Is.False);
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
        /// Verifies a Windows GUI Editor may not set the windowless size, because the only path left to it is the view
        /// without a window that has crashed a later render on Windows.
        /// </summary>
        [Test]
        public void RequireKeptHere_ForWindowsGuiEditor_Throws()
        {
            Assert.Throws<InvalidOperationException>(
                () => WindowlessPlayModeViewSize.RequireKeptHere(false, RuntimePlatform.WindowsEditor, GraphicsDeviceType.Direct3D11));
        }

        /// <summary>
        /// Verifies an Editor without a graphics device may not set the windowless size, because neither path has run
        /// there.
        /// </summary>
        [Test]
        public void RequireKeptHere_WithoutGraphicsDevice_Throws()
        {
            Assert.Throws<InvalidOperationException>(
                () => WindowlessPlayModeViewSize.RequireKeptHere(true, RuntimePlatform.OSXEditor, GraphicsDeviceType.Null));
        }

        /// <summary>
        /// Verifies the Editors that keep the windowless size may set it: a Windows batch Editor and a macOS GUI Editor.
        /// </summary>
        [Test]
        public void RequireKeptHere_ForEditorsThatKeepSize_DoesNotThrow()
        {
            Assert.DoesNotThrow(
                () => WindowlessPlayModeViewSize.RequireKeptHere(true, RuntimePlatform.WindowsEditor, GraphicsDeviceType.Direct3D11));
            Assert.DoesNotThrow(
                () => WindowlessPlayModeViewSize.RequireKeptHere(false, RuntimePlatform.OSXEditor, GraphicsDeviceType.Metal));
        }
    }
}
