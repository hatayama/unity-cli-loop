using System.Reflection;

using UnityEditor.Compilation;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Guesses which methods the Mono JIT copies into their callers instead of calling them.
    /// </summary>
    internal static class HotReloadJitInliningRisk
    {
        /// <summary>
        /// Whether a caller compiled before the first patch of <paramref name="method"/> may hold a
        /// copy of its body.
        /// </summary>
        /// <remarks>
        /// Why a NoInlining flag does not count as a no: Harmony sets it on every method it patches,
        /// so a method that carries it may have been copied before that.
        /// </remarks>
        internal static bool MayBeInlined(MethodBase method)
        {
            Debug.Assert(method != null, "method must not be null.");

            bool hasAggressiveInlining =
                (method.GetMethodImplementationFlags() & MethodImplAttributes.AggressiveInlining) != 0;
            return Evaluate(
                hasAggressiveInlining,
                method.GetMethodBody()?.GetILAsByteArray()?.Length,
                CompilationPipeline.codeOptimization);
        }

        /// <summary>
        /// The rule behind <see cref="MayBeInlined"/>. In Debug the JIT copies nothing, not even a
        /// body marked [AggressiveInlining].
        /// </summary>
        internal static bool Evaluate(
            bool hasAggressiveInlining,
            int? ilByteLength,
            CodeOptimization codeOptimization)
        {
            if (codeOptimization != CodeOptimization.Release)
            {
                return false;
            }

            return hasAggressiveInlining
                || ilByteLength <= HotReloadConstants.SmallMethodInliningRiskThresholdBytes;
        }
    }
}
