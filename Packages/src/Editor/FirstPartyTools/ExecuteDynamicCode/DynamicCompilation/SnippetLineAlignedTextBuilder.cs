using System.Text;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Collects fragments of a snippet so that each one stays on the line it has in the snippet, which is what
    /// the #line directives of the generated file rely on.
    /// </summary>
    internal sealed class SnippetLineAlignedTextBuilder
    {
        private readonly StringBuilder _text = new();

        // The line the last fragment ended on; the next fragment of that same original line continues it
        // instead of starting a new line.
        private int _currentLine1Based = 1;

        /// <summary>
        /// Appends a part of the snippet. Parts must be appended in the order they have in the snippet.
        /// </summary>
        public void AppendFragment(string source, int start, int length)
        {
            Debug.Assert(source != null, "source must not be null");

            int originalLine1Based = GetLineNumber1Based(source, start);
            while (_currentLine1Based < originalLine1Based)
            {
                _text.Append('\n');
                _currentLine1Based++;
            }

            // Multi-line fragments are copied verbatim, so CRLF input would leak
            // platform line endings into the emitted text unless normalized here.
            string fragment = source.Substring(start, length).TrimEnd()
                .Replace("\r\n", "\n")
                .Replace('\r', '\n');
            // Two fragments can share one original line: a block inside an expression statement
            // ends the fragment at its closing brace, and a line may simply hold two statements.
            if (HasTextOnCurrentLine())
            {
                _text.Append(' ');
            }

            _text.Append(fragment);
            _currentLine1Based = originalLine1Based + CountLineBreaks(fragment);
        }

        public override string ToString()
        {
            return _text.ToString();
        }

        private bool HasTextOnCurrentLine()
        {
            return _text.Length > 0 && _text[_text.Length - 1] != '\n';
        }

        private static int GetLineNumber1Based(string source, int index)
        {
            int lineNumber = 1;
            for (int position = 0; position < index && position < source.Length; position++)
            {
                // A standalone CR is a line break too; CRLF must count as one break,
                // matching the LF-normalized text this builder emits.
                if (source[position] == '\r')
                {
                    lineNumber++;
                    if (position + 1 < index && source[position + 1] == '\n')
                    {
                        position++;
                    }
                }
                else if (source[position] == '\n')
                {
                    lineNumber++;
                }
            }

            return lineNumber;
        }

        private static int CountLineBreaks(string text)
        {
            int count = 0;
            foreach (char character in text)
            {
                if (character == '\n')
                {
                    count++;
                }
            }

            return count;
        }
    }
}
