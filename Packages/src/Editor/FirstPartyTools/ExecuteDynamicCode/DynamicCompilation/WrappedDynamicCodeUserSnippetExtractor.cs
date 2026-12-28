using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Extracts the user-authored snippet region from wrapped execute-dynamic-code sources.
    /// </summary>
    internal static class WrappedDynamicCodeUserSnippetExtractor
    {
        /// <summary>
        /// Extracts the statements of the snippet, which form the method body.
        /// </summary>
        internal static bool TryExtract(string wrappedSource, out string userSnippet)
        {
            userSnippet = string.Empty;
            return !string.IsNullOrEmpty(wrappedSource)
                && TryExtractRegion(wrappedSource, 0, out userSnippet, out int _);
        }

        /// <summary>
        /// Extracts the types the snippet declares next to its statements; empty when it declares none.
        /// </summary>
        internal static string ExtractDeclaredTypes(string wrappedSource)
        {
            Debug.Assert(wrappedSource != null, "wrappedSource must not be null");

            if (!TryExtractRegion(wrappedSource, 0, out string _, out int statementsEnd))
            {
                return string.Empty;
            }

            TryExtractRegion(wrappedSource, statementsEnd, out string declaredTypes, out int _);
            return declaredTypes;
        }

        private static bool TryExtractRegion(string wrappedSource, int searchStart, out string region, out int regionEnd)
        {
            region = string.Empty;
            regionEnd = wrappedSource.Length;
            int startIndex = wrappedSource.IndexOf(
                WrapperTemplate.UserCodeStartMarker,
                searchStart,
                System.StringComparison.Ordinal);
            if (startIndex < 0)
            {
                return false;
            }

            int codeStart = wrappedSource.IndexOf('\n', startIndex);
            if (codeStart < 0)
            {
                return false;
            }
            codeStart++;

            int endIndex = wrappedSource.IndexOf(WrapperTemplate.UserCodeEndMarker, codeStart, System.StringComparison.Ordinal);
            if (endIndex >= 0)
            {
                regionEnd = endIndex;
            }

            region = wrappedSource.Substring(codeStart, regionEnd - codeStart);
            return true;
        }

        internal static string[] SplitNormalizedLines(string userSnippet)
        {
            Debug.Assert(userSnippet != null, "userSnippet must not be null");

            if (userSnippet.Length == 0)
            {
                return System.Array.Empty<string>();
            }

            string[] rawLines = userSnippet.Split('\n');
            string[] normalizedLines = new string[rawLines.Length];
            for (int index = 0; index < rawLines.Length; index++)
            {
                normalizedLines[index] = rawLines[index].TrimStart().TrimEnd('\r');
            }

            return DynamicCodeUserSnippetLines.TrimTrailingEmptyLines(normalizedLines);
        }
    }
}
