using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which Unity processes count as a batch Editor that uloop launched. Each rejected case changes one
    /// condition from the accepted one, so one rejection cannot hide another.
    /// </summary>
    public sealed class UloopBatchEditorTests
    {
        private static readonly string[] UloopBatchArguments = { "Unity", "-batchmode", "-launchedByUloop" };

        /// <summary>
        /// Verifies a batch Editor that uloop launched is recognized.
        /// </summary>
        [Test]
        public void Matches_ABatchEditorThatUloopLaunched()
        {
            Assert.That(UloopBatchEditor.Matches(true, UloopBatchArguments, false), Is.True);
        }

        /// <summary>
        /// Verifies a GUI Editor is not one, even when uloop launched it.
        /// </summary>
        [Test]
        public void Matches_NeedsBatchMode()
        {
            Assert.That(UloopBatchEditor.Matches(false, UloopBatchArguments, false), Is.False);
        }

        /// <summary>
        /// Verifies a batch Editor without uloop's exact launch flag, such as a CI run, is not one.
        /// </summary>
        [TestCase("-nographics")]
        [TestCase("-launchedByUloopX")]
        public void Matches_NeedsTheLaunchFlag(string otherArgument)
        {
            string[] commandLineArgs = { "Unity", "-batchmode", otherArgument };

            Assert.That(UloopBatchEditor.Matches(true, commandLineArgs, false), Is.False);
        }

        /// <summary>
        /// Verifies an asset import worker, which inherits the launch arguments, is not one.
        /// </summary>
        [Test]
        public void Matches_RejectsAnImportWorker()
        {
            Assert.That(UloopBatchEditor.Matches(true, UloopBatchArguments, true), Is.False);
        }
    }
}
