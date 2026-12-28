using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Splits source text the way line numbers count it, on Windows and Unix line endings alike.
    /// </summary>
    internal static class SourceLines
    {
        internal static string[] Split(string sourceText)
        {
            if (string.IsNullOrEmpty(sourceText))
            {
                return Array.Empty<string>();
            }

            return sourceText.Replace("\r\n", "\n").Split('\n');
        }
    }
}
