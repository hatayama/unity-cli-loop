using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The id that names the directory where one domain keeps its introduced-type artifacts, and how
    /// such a directory is told apart from anything else beside it.
    /// </summary>
    internal static class HotReloadIntroducedTypeSessionId
    {
        private const string GuidFormat = "N";

        // Why not a whole GUID: Windows refuses a path of 260 characters or more, and the paths below
        // this directory already hold an artifact's GUID twice. Why this is enough: the id only has to
        // differ from the few directories that earlier domains left, and even below an id used twice
        // every artifact has a GUID of its own.
        private const int IdLength = 8;

        internal static string Create()
        {
            return Guid.NewGuid().ToString(GuidFormat).Substring(0, IdLength);
        }

        /// <summary>
        /// Whether the name is one <see cref="Create"/> gives, in either letter case, or the whole GUID
        /// that earlier versions named the directory with.
        /// </summary>
        internal static bool IsSessionId(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            return IsShortId(name) || Guid.TryParseExact(name, GuidFormat, out Guid _);
        }

        private static bool IsShortId(string name)
        {
            if (name.Length != IdLength)
            {
                return false;
            }

            foreach (char character in name)
            {
                if (!Uri.IsHexDigit(character))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
