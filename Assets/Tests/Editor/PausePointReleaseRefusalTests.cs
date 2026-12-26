using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which refusal a file:line pause point gets in Release, so a request in Play Mode
    /// never starts a Debug switch whose recompile Unity would hold or that would stop Play Mode.
    /// </summary>
    [TestFixture]
    public sealed class PausePointReleaseRefusalTests
    {
        /// <summary>
        /// Outside Play Mode the refusal keeps the code the CLI answers with an automatic Debug switch.
        /// </summary>
        [Test]
        public void Create_OutsidePlayMode_AllowsTheAutomaticSwitch()
        {
            PausePointResponse response = PausePointReleaseRefusal.Create(
                false, false);

            Assert.That(response.Success, Is.False);
            Assert.That(response.ErrorCode, Is.EqualTo(SourcePausePointConstants.ErrorCodeReleaseCodeOptimization));
        }

        /// <summary>
        /// In Play Mode, a setting that recompiles and keeps playing still allows the automatic switch.
        /// </summary>
        [Test]
        public void Create_InPlayModeRecompilingWhilePlaying_AllowsTheAutomaticSwitch()
        {
            PausePointResponse response = PausePointReleaseRefusal.Create(
                true, true);

            Assert.That(response.ErrorCode, Is.EqualTo(SourcePausePointConstants.ErrorCodeReleaseCodeOptimization));
        }

        /// <summary>
        /// In Play Mode, a setting that holds the recompile until Play ends or stops Play refuses before any switch.
        /// </summary>
        [Test]
        public void Create_InPlayModeRecompilingAfterPlay_RefusesBeforeTheSwitch()
        {
            PausePointResponse response = PausePointReleaseRefusal.Create(true, false);

            Assert.That(response.Success, Is.False);
            Assert.That(
                response.ErrorCode,
                Is.EqualTo(SourcePausePointConstants.ErrorCodeReleaseCodeOptimizationInPlayMode));
            StringAssert.Contains("set-code-optimization debug", response.RecommendedNextAction);
        }
    }
}
