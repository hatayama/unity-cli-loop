using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The id of one introduced-type artifact. It names the artifact's directory, ends the name of its
    /// assembly, and is how a file made from the artifact is traced back to it.
    /// </summary>
    internal static class HotReloadIntroducedTypeArtifactId
    {
        // Why not a whole GUID: a path below the artifact holds the id twice. Why this is enough: the
        // ids only have to differ among the artifacts one domain loads and those earlier ones left.
        private const int DigitCount = 16;

        internal static string Create()
        {
            return HotReloadShortGuid.Shorten(Guid.NewGuid(), DigitCount);
        }

        /// <summary>
        /// Whether the text is the id of an artifact: one of this version, or one of an earlier version,
        /// which used a whole GUID.
        /// </summary>
        internal static bool IsArtifactId(string text)
        {
            return HotReloadShortGuid.IsShortened(text, DigitCount) || HotReloadShortGuid.IsWhole(text);
        }
    }
}
