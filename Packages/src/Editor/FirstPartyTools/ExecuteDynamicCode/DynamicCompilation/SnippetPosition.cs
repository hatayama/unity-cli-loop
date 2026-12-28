using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A line and a column in the text of a snippet, both counted from 1 in the way the compiler counts them.
    /// </summary>
    internal readonly struct SnippetPosition
    {
        public int Line { get; }

        public int Column { get; }

        private SnippetPosition(int line, int column)
        {
            Line = line;
            Column = column;
        }

        /// <summary>
        /// Finds the line and the column of a character.
        /// </summary>
        public static SnippetPosition Find(string text, int index)
        {
            Debug.Assert(text != null, "text must not be null");
            Debug.Assert(index >= 0 && index <= text.Length, "index must be inside the text");

            int line = 1;
            int lineStart = 0;
            for (int position = 0; position < index; position++)
            {
                bool isFirstHalfOfCrLf = text[position] == '\r' && position + 1 < text.Length && text[position + 1] == '\n';
                if (isFirstHalfOfCrLf || !IsLineBreak(text[position]))
                {
                    continue;
                }

                line++;
                lineStart = position + 1;
            }

            return new SnippetPosition(line, index - lineStart + 1);
        }

        /// <summary>
        /// Tells whether a character ends a line for the compiler.
        /// </summary>
        public static bool IsLineBreak(char character)
        {
            return character is '\n' or '\r' or '\u0085' or '\u2028' or '\u2029';
        }
    }
}
