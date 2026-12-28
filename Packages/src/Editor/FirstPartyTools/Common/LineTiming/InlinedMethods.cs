using System.Reflection;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Guesses which methods the runtime builds into their callers when it optimizes.
    /// </summary>
    internal static class InlinedMethods
    {
        // A little above the limit of the runtime, which does not count every instruction.
        private const int MaxInlinedCodeBytes = 32;

        internal static bool IsLikelyInlined(MethodBase body)
        {
            return body.GetMethodBody().GetILAsByteArray().Length <= MaxInlinedCodeBytes
                || (body.MethodImplementationFlags & MethodImplAttributes.AggressiveInlining) != 0;
        }
    }
}
