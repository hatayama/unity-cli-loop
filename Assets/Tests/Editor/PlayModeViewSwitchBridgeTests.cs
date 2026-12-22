using System;

using NUnit.Framework;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how the bridge treats the reference Unity keeps to a Play Mode view that has closed.
    /// </summary>
    public sealed class PlayModeViewSwitchBridgeTests
    {
        private EditorWindow _view;

        [TearDown]
        public void TearDown()
        {
            if (_view == null)
            {
                return;
            }

            UnityEngine.Object.DestroyImmediate(_view);
            _view = null;
            PlayModeViewSwitchBridge.ForgetClosedMainView();
        }

        /// <summary>
        /// Verifies a closed main view is forgotten exactly once, and an open one is left alone.
        /// </summary>
        // Why a view that is never shown: Unity counts a Game view from its creation, so the test needs no window on
        // the screen of the person running it.
        [Test]
        public void ForgetClosedMainView_ForgetsOnlyAClosedView()
        {
            Assume.That(
                PlayModeViewSwitchBridge.GetMainViewKind(),
                Is.EqualTo(PlayModeViewKind.None),
                "needs an Editor with no Play Mode view open, such as a batch Editor");
            Type gameViewType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView");
            PlayModeViewSwitchBridge.ForgetClosedMainView();

            _view = (EditorWindow)ScriptableObject.CreateInstance(gameViewType);
            // Why read the kind: Unity remembers the main view only when asked for it.
            Assert.That(PlayModeViewSwitchBridge.GetMainViewKind(), Is.EqualTo(PlayModeViewKind.GameView));
            Assert.That(PlayModeViewSwitchBridge.ForgetClosedMainView(), Is.False, "an open view must be kept");

            UnityEngine.Object.DestroyImmediate(_view);

            Assert.That(PlayModeViewSwitchBridge.ForgetClosedMainView(), Is.True, "the closed view must be forgotten");
            Assert.That(PlayModeViewSwitchBridge.ForgetClosedMainView(), Is.False, "nothing is left to forget");
        }
    }
}
