using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The id that names the directory where one domain keeps its introduced-type artifacts, and how
    /// such a directory is told apart from anything else beside it.
    /// </summary>
    internal static class HotReloadIntroducedTypeSessionId
    {
        // Why not a whole GUID: the paths below this directory already hold an artifact's GUID twice.
        // Why this is enough: the id only has to differ from the few directories that earlier domains
        // left, and even below an id used twice every artifact has a GUID of its own.
        private const int DigitCount = 8;

        internal static string Create()
        {
            return HotReloadShortGuid.Shorten(Guid.NewGuid(), DigitCount);
        }

        /// <summary>
        /// Whether the name is one <see cref="Create"/> gives, in either letter case.
        /// </summary>
        internal static bool IsSessionId(string name)
        {
            return !string.IsNullOrEmpty(name) && HotReloadShortGuid.IsShortened(name, DigitCount);
        }

        /// <summary>
        /// Whether a directory of this name holds the artifacts of a session: one of this version, or
        /// one of an earlier version, which named the directory with a whole GUID.
        /// </summary>
        internal static bool NamesSessionDirectory(string name)
        {
            return IsSessionId(name) || HotReloadShortGuid.IsWhole(name);
        }
    }
}
