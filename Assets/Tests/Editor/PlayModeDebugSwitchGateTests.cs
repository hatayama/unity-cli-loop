using NUnit.Framework;
using UnityEditor.Compilation;

using io.github.hatayama.UnityCliLoop.Infrastructure;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies when a Debug switch is refused, so a switch in Play Mode never leaves a recompile
    /// that Unity holds until Play ends or that stops Play.
    /// </summary>
    [TestFixture]
    public sealed class PlayModeDebugSwitchGateTests
    {
        /// <summary>
        /// Release in Play Mode under a setting that does not recompile while playing is refused.
        /// </summary>
        [Test]
        public void RefusesSwitch_ReleaseInPlayModeWithoutRecompileWhilePlaying_IsTrue()
        {
            Assert.That(PlayModeDebugSwitchGate.RefusesSwitch(true, false, CodeOptimization.Release), Is.True);
        }

        /// <summary>
        /// Outside Play Mode the switch goes ahead whatever the setting.
        /// </summary>
        [Test]
        public void RefusesSwitch_OutsidePlayMode_IsFalse()
        {
            Assert.That(PlayModeDebugSwitchGate.RefusesSwitch(false, false, CodeOptimization.Release), Is.False);
        }

        /// <summary>
        /// A setting that recompiles and keeps playing lets the switch go ahead in Play Mode.
        /// </summary>
        [Test]
        public void RefusesSwitch_InPlayModeRecompilingWhilePlaying_IsFalse()
        {
            Assert.That(PlayModeDebugSwitchGate.RefusesSwitch(true, true, CodeOptimization.Release), Is.False);
        }

        /// <summary>
        /// Already in Debug, the switch changes nothing, so it is never refused.
        /// </summary>
        [Test]
        public void RefusesSwitch_AlreadyDebug_IsFalse()
        {
            Assert.That(PlayModeDebugSwitchGate.RefusesSwitch(true, false, CodeOptimization.Debug), Is.False);
        }
    }
}
