using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Names the PNG files a screenshot writes: a timestamped default, or a name the caller chose so that
    /// before/after or per-resolution captures land on paths it knows in advance.
    /// </summary>
    internal static class ScreenshotFileNames
    {
        private const string Extension = ".png";
        private const string InvalidCharacters = "<>:\"/\\|?*";

        /// <summary>
        /// Returns the file name of image index out of count. An empty requestedName gives
        /// defaultStem plus timestamp; a chosen one gives just that name, numbered from 1 when count is
        /// above 1. Why no timestamp with a chosen name: the caller picked it to know the path, so a
        /// repeated run overwrites the file instead of piling up new ones.
        /// </summary>
        internal static string Build(string requestedName, string defaultStem, string timestamp, int index, int count)
        {
            if (string.IsNullOrEmpty(requestedName))
            {
                return count == 1
                    ? $"{defaultStem}_{timestamp}{Extension}"
                    : $"{defaultStem}_{index + 1}_{timestamp}{Extension}";
            }

            string stem = StripExtension(requestedName);
            return count == 1
                ? $"{stem}{Extension}"
                : $"{stem}_{index + 1}{Extension}";
        }

        /// <summary>
        /// Returns why requestedName cannot name a screenshot file, or null when it can. An empty name is
        /// fine: it asks for the default.
        /// </summary>
        internal static string FindProblem(string requestedName)
        {
            if (string.IsNullOrEmpty(requestedName))
            {
                return null;
            }

            foreach (char character in requestedName)
            {
                if (character < ' ' || InvalidCharacters.IndexOf(character) >= 0)
                {
                    return $"OutputFileName must be a file name without a folder or any of {InvalidCharacters} or control characters";
                }
            }

            string stem = StripExtension(requestedName);
            if (stem.Trim().Length == 0 || stem.Trim('.').Length == 0)
            {
                return "OutputFileName must contain a name, not only dots, spaces, or the .png extension";
            }

            // Why: Windows drops a trailing dot or space from a file name, so the file would not be
            // where the response says it is.
            if (stem.EndsWith(".", StringComparison.Ordinal) || stem.EndsWith(" ", StringComparison.Ordinal))
            {
                return "OutputFileName must not end with a dot or a space";
            }

            return null;
        }

        private static string StripExtension(string name)
        {
            return name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
                ? name.Substring(0, name.Length - Extension.Length)
                : name;
        }
    }
}
