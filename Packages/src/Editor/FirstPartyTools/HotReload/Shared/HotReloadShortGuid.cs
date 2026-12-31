using System;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The first digits of a GUID, for names in paths. Windows refuses a path of 260 characters or
    /// more, and a whole GUID takes 32 of them where a few digits already tell the names apart.
    /// </summary>
    internal static class HotReloadShortGuid
    {
        private const string WholeGuidFormat = "N";
        private const int WholeGuidDigitCount = 32;

        internal static string Shorten(Guid guid, int digitCount)
        {
            Debug.Assert(digitCount > 0 && digitCount < WholeGuidDigitCount, "digitCount must shorten the GUID.");

            return guid.ToString(WholeGuidFormat).Substring(0, digitCount);
        }

        /// <summary>
        /// Whether the text has the form <see cref="Shorten"/> gives, in either letter case.
        /// </summary>
        internal static bool IsShortened(string text, int digitCount)
        {
            Debug.Assert(text != null, "text must not be null.");

            if (text.Length != digitCount)
            {
                return false;
            }

            foreach (char character in text)
            {
                if (!Uri.IsHexDigit(character))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Whether the text is a whole GUID written in digits only, which is how earlier versions
        /// wrote the names that are shortened now.
        /// </summary>
        internal static bool IsWhole(string text)
        {
            return Guid.TryParseExact(text, WholeGuidFormat, out Guid _);
        }
    }
}
