using System.Text.RegularExpressions;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Builds the regular expression that finds the object a root path was meant to name.
    /// </summary>
    internal static class RootPathNamePattern
    {
        /// <summary>
        /// Returns a pattern for the last name of the path that ignores letter case and can be copied as it
        /// stands into single quotes in a shell command.
        /// </summary>
        public static string Build(string rootPath)
        {
            string trimmedPath = rootPath.TrimEnd('/');
            string name = trimmedPath.Substring(trimmedPath.LastIndexOf('/') + 1);

            // Why not Regex.Escape: it writes backslashes, and in the JSON of the answer each of them reads as two.
            string escapedName = Regex.Replace(name, @"[.$|?*+(){}\[]", "[$0]");
            // These characters end the quotes or read differently in JSON, so any character may stand in their place.
            string shellSafeName = Regex.Replace(escapedName, "[\\\\^'\"`<>&]", ".");
            return $"(?i){shellSafeName}";
        }
    }
}
