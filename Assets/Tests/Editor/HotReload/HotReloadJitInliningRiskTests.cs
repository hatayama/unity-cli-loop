using NUnit.Framework;

using UnityEditor.Compilation;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Pure-function coverage for the guess of which bodies the JIT copies into their callers.
    /// </summary>
    public class HotReloadJitInliningRiskTests
    {
        /// <summary>
        /// What: a body marked [AggressiveInlining] is at risk however long it is, but only in Release,
        /// because the JIT copies nothing in Debug.
        /// </summary>
        [Test]
        public void Evaluate_AggressiveInlining_IsAtRiskOnlyInRelease()
        {
            Assert.That(
                HotReloadJitInliningRisk.Evaluate(
                    hasAggressiveInlining: true,
                    ilByteLength: HotReloadConstants.SmallMethodInliningRiskThresholdBytes + 100,
                    codeOptimization: CodeOptimization.Debug),
                Is.False);
            Assert.That(
                HotReloadJitInliningRisk.Evaluate(
                    hasAggressiveInlining: true,
                    ilByteLength: HotReloadConstants.SmallMethodInliningRiskThresholdBytes + 100,
                    codeOptimization: CodeOptimization.Release),
                Is.True);
        }

        /// <summary>
        /// What: the IL-size heuristic fires only under Release code optimization.
        /// </summary>
        [Test]
        public void Evaluate_SmallIlBody_IsAtRiskOnlyInRelease()
        {
            Assert.That(
                HotReloadJitInliningRisk.Evaluate(
                    hasAggressiveInlining: false,
                    ilByteLength: HotReloadConstants.SmallMethodInliningRiskThresholdBytes,
                    codeOptimization: CodeOptimization.Debug),
                Is.False);
            Assert.That(
                HotReloadJitInliningRisk.Evaluate(
                    hasAggressiveInlining: false,
                    ilByteLength: HotReloadConstants.SmallMethodInliningRiskThresholdBytes,
                    codeOptimization: CodeOptimization.Release),
                Is.True);
        }

        /// <summary>
        /// What: bodies larger than the threshold are not flagged by the IL-size heuristic.
        /// </summary>
        [Test]
        public void Evaluate_LargeIlBody_IsNotAtRiskFromSizeAlone()
        {
            Assert.That(
                HotReloadJitInliningRisk.Evaluate(
                    hasAggressiveInlining: false,
                    ilByteLength: HotReloadConstants.SmallMethodInliningRiskThresholdBytes + 1,
                    codeOptimization: CodeOptimization.Release),
                Is.False);
            Assert.That(
                HotReloadJitInliningRisk.Evaluate(
                    hasAggressiveInlining: false,
                    ilByteLength: null,
                    codeOptimization: CodeOptimization.Release),
                Is.False);
        }
    }
}
