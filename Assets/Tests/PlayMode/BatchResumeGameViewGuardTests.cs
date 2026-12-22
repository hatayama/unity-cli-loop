using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Verifies that releasing a pause opens no Game view in a batch Editor, whether Play Mode was paused or not.
    /// </summary>
    public class BatchResumeGameViewGuardTests
    {
        private const string OpenGameViewOnPlayPreference = "OpenGameViewOnEnteringPlayMode";

        private bool _startedWithoutView;

        [SetUp]
        public void SetUp()
        {
            _startedWithoutView = false;
            if (!UnityEngine.Application.isBatchMode || PlayModeViewSwitchBridge.GetMainViewKind() != PlayModeViewKind.None)
            {
                Assert.Ignore("Only a batch Editor without a Play Mode view must stay without one.");
            }

            // Why not turn the preference on for the test: every Editor on the machine shares it.
            if (!EditorPrefs.GetBool(OpenGameViewOnPlayPreference, true))
            {
                Assert.Ignore("With the preference to open a Game view on Play turned off, Unity opens none on resume either.");
            }

            _startedWithoutView = true;
        }

        [TearDown]
        public void TearDown()
        {
            // Why stop here: TearDown also runs after SetUp ignored the test, and then an open view is the user's.
            if (!_startedWithoutView)
            {
                return;
            }

            EditorApplication.isPaused = false;
            if (PlayModeViewSwitchBridge.GetMainViewKind() != PlayModeViewKind.None)
            {
                // Why close it: when the guard under test is broken, the opened view would change the size that every
                // later test renders at.
                PlayModeViewSwitchBridge.GetMainViewWindow().Close();
            }
        }

        /// <summary>
        /// Verifies a script that releases a pause while nothing is paused leaves the batch Editor without a Play Mode
        /// view. Scripts do so when they reset the state without looking at it first.
        /// </summary>
        // Why first: after a resume in the same Play Mode session Unity skips the layout anyway, and this test would pass
        // without checking anything. The no-view-after-release step of the Linux Batch Editor Tools workflow checks the
        // same at the start of a session of its own.
        [UnityTest]
        [Order(0)]
        public IEnumerator ReleasePause_WhenNothingIsPaused_OpensNoGameView()
        {
            EditorApplication.isPaused = false;
            yield return null;
            yield return null;

            Assert.That(PlayModeViewSwitchBridge.GetMainViewKind(), Is.EqualTo(PlayModeViewKind.None));
        }

        /// <summary>
        /// Verifies a script that pauses and resumes Play Mode twice leaves the batch Editor without a Play Mode view.
        /// </summary>
        // Why twice: a pause clears the mark that makes Unity skip its layout, so one right resume does not show that
        // the next one is right too.
        [UnityTest]
        [Order(1)]
        public IEnumerator PauseAndResume_InBatchEditorWithoutView_OpensNoGameView()
        {
            for (int resumeCount = 0; resumeCount < 2; resumeCount++)
            {
                EditorApplication.isPaused = true;
                EditorApplication.isPaused = false;
                yield return null;

                Assert.That(PlayModeViewSwitchBridge.GetMainViewKind(), Is.EqualTo(PlayModeViewKind.None));
            }
        }
    }
}
