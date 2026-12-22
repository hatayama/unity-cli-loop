using NUnit.Framework;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies when Unity must skip the window layout that opens a Game view, and when it must count it as done. Each
    /// refusal changes one condition from the case that does, so a missing check cannot hide behind another one.
    /// </summary>
    [TestFixture]
    public class BatchResumeGameViewGuardTests
    {
        /// <summary>
        /// Verifies a batch Editor without a Play Mode view skips the layout when Play Mode resumes.
        /// </summary>
        [Test]
        public void SkipsWindowLayout_WhenBatchEditorWithoutViewResumes_ReturnsTrue()
        {
            Assert.That(
                BatchResumeGameViewGuard.SkipsWindowLayout(true, true, PauseState.Unpaused, PlayModeViewKind.None),
                Is.True);
        }

        /// <summary>
        /// Verifies a GUI Editor keeps Unity's layout, so the preference to open a Game view on Play still works.
        /// </summary>
        [Test]
        public void SkipsWindowLayout_InGuiEditor_ReturnsFalse()
        {
            Assert.That(
                BatchResumeGameViewGuard.SkipsWindowLayout(false, true, PauseState.Unpaused, PlayModeViewKind.None),
                Is.False);
        }

        /// <summary>
        /// Verifies releasing the pause in Edit Mode changes nothing: Unity lays out no window then, so the mark would
        /// stay behind.
        /// </summary>
        [Test]
        public void SkipsWindowLayout_WhenUnpausedInEditMode_ReturnsFalse()
        {
            Assert.That(
                BatchResumeGameViewGuard.SkipsWindowLayout(true, false, PauseState.Unpaused, PlayModeViewKind.None),
                Is.False);
        }

        /// <summary>
        /// Verifies a pause changes nothing.
        /// </summary>
        [Test]
        public void SkipsWindowLayout_WhenPausing_ReturnsFalse()
        {
            Assert.That(
                BatchResumeGameViewGuard.SkipsWindowLayout(true, true, PauseState.Paused, PlayModeViewKind.None),
                Is.False);
        }

        /// <summary>
        /// Verifies Unity still lays out a Play Mode view of any kind that is already open.
        /// </summary>
        [TestCase(PlayModeViewKind.GameView)]
        [TestCase(PlayModeViewKind.Simulator)]
        [TestCase(PlayModeViewKind.Other)]
        public void SkipsWindowLayout_WithPlayModeView_ReturnsFalse(PlayModeViewKind currentView)
        {
            Assert.That(
                BatchResumeGameViewGuard.SkipsWindowLayout(true, true, PauseState.Unpaused, currentView),
                Is.False);
        }

        /// <summary>
        /// Verifies a batch Editor counts the layout as done once Play Mode has started.
        /// </summary>
        [Test]
        public void CountsWindowLayoutAsDone_WhenBatchEditorEnteredPlayMode_ReturnsTrue()
        {
            Assert.That(
                BatchResumeGameViewGuard.CountsWindowLayoutAsDone(true, PlayModeStateChange.EnteredPlayMode),
                Is.True);
        }

        /// <summary>
        /// Verifies a GUI Editor is left to Unity, which lays out its windows itself.
        /// </summary>
        [Test]
        public void CountsWindowLayoutAsDone_InGuiEditor_ReturnsFalse()
        {
            Assert.That(
                BatchResumeGameViewGuard.CountsWindowLayoutAsDone(false, PlayModeStateChange.EnteredPlayMode),
                Is.False);
        }

        /// <summary>
        /// Verifies the other Play Mode changes do nothing: a mark set before Play Mode has started or after it has
        /// stopped would have nothing to clear it.
        /// </summary>
        [TestCase(PlayModeStateChange.ExitingEditMode)]
        [TestCase(PlayModeStateChange.ExitingPlayMode)]
        [TestCase(PlayModeStateChange.EnteredEditMode)]
        public void CountsWindowLayoutAsDone_OnOtherChanges_ReturnsFalse(PlayModeStateChange change)
        {
            Assert.That(BatchResumeGameViewGuard.CountsWindowLayoutAsDone(true, change), Is.False);
        }
    }
}
