using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Infrastructure;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies when a compile counts as held until Play Mode ends, for each Script Changes While Playing setting.
    /// The readiness guard lets control-play-mode through only for a held compile, so a wrong answer either locks a
    /// batch Editor or lets a Play Mode change race a compile that is about to start.
    /// </summary>
    [TestFixture]
    public class PlayModeHeldCompileTests
    {
        // Values of Unity's ScriptCompilationDuringPlay Editor preference (EditorApplication.ScriptChangesDuringPlayOptions).
        private const int RecompileAndContinuePlaying = 0;
        private const int RecompileAfterFinishedPlaying = 1;
        private const int StopPlayingAndRecompile = 2;

        /// <summary>
        /// Verifies a compile accepted in Play Mode under Recompile After Finished Playing counts as held.
        /// </summary>
        [Test]
        public void IsHeldForState_WhenPendingInPlayModeUnderRecompileAfterFinishedPlaying_ReturnsTrue()
        {
            Assert.That(
                PlayModeHeldCompile.IsHeldForState(true, true, RecompileAfterFinishedPlaying),
                Is.True);
        }

        /// <summary>
        /// Verifies a pending compile under Recompile And Continue Playing is not held: it starts within a moment, so
        /// Play Mode must stay locked until it has run.
        /// </summary>
        [Test]
        public void IsHeldForState_WhenPendingUnderRecompileAndContinuePlaying_ReturnsFalse()
        {
            Assert.That(
                PlayModeHeldCompile.IsHeldForState(true, true, RecompileAndContinuePlaying),
                Is.False);
        }

        /// <summary>
        /// Verifies a pending compile under Stop Playing And Recompile is not held: Unity ends Play Mode itself.
        /// </summary>
        [Test]
        public void IsHeldForState_WhenPendingUnderStopPlayingAndRecompile_ReturnsFalse()
        {
            Assert.That(
                PlayModeHeldCompile.IsHeldForState(true, true, StopPlayingAndRecompile),
                Is.False);
        }

        /// <summary>
        /// Verifies a pending compile outside Play Mode is not held, whatever the setting says.
        /// </summary>
        [Test]
        public void IsHeldForState_WhenNotPlaying_ReturnsFalse()
        {
            Assert.That(
                PlayModeHeldCompile.IsHeldForState(false, true, RecompileAfterFinishedPlaying),
                Is.False);
        }

        /// <summary>
        /// Verifies a compile that is already running is not held, even under Recompile After Finished Playing.
        /// </summary>
        [Test]
        public void IsHeldForState_WhenCompileIsNotPending_ReturnsFalse()
        {
            Assert.That(
                PlayModeHeldCompile.IsHeldForState(true, false, RecompileAfterFinishedPlaying),
                Is.False);
        }
    }
}
