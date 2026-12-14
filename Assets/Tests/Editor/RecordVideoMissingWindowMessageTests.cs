using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the message for a --window-name recording whose window is not open, in GUI and batch Editors.
    /// </summary>
    [TestFixture]
    public class RecordVideoMissingWindowMessageTests
    {
        /// <summary>
        /// Verifies a GUI Editor keeps the plain message that lists the open windows.
        /// </summary>
        [Test]
        public void DescribeMissingWindow_InGuiEditor_ListsOpenWindowsOnly()
        {
            string message = RecordVideoUseCase.DescribeMissingWindow(
                "Inspector",
                WindowMatchMode.exact,
                new[] { "Game", "Scene" },
                false);

            Assert.That(message, Is.EqualTo("Window 'Inspector' not found (MatchMode: exact). Open windows: Game, Scene"));
        }

        /// <summary>
        /// Verifies a batch Editor also says why no window is open and how to record the game without one.
        /// </summary>
        [Test]
        public void DescribeMissingWindow_InBatchEditor_SaysWhyAndHowToRecordWithoutWindow()
        {
            string message = RecordVideoUseCase.DescribeMissingWindow(
                "Inspector",
                WindowMatchMode.exact,
                new string[0],
                true);

            Assert.That(message, Is.EqualTo(
                "Window 'Inspector' not found (MatchMode: exact). Open windows: none. "
                + BatchEditorWindowGuidance.BatchModeSentence
                + " To record the game without a window, run record-video in Play Mode without --window-name."));
        }
    }
}
