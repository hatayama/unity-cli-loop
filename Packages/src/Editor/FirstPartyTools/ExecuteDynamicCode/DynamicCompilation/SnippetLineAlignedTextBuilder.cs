using System.Text;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Collects fragments of a snippet so that each one stays on the line and column it has in the snippet, which
    /// is what the #line directives of the generated file and the columns of compiler errors rely on.
    /// </summary>
    internal sealed class SnippetLineAlignedTextBuilder
    {
        private readonly StringBuilder _text = new();

        // The position in the snippet after the last fragment.
        private int _sourcePosition;

        /// <summary>
        /// Appends a part of the snippet unchanged, and blanks for the text left out before it. Parts must be
        /// appended in the order they have in the snippet.
        /// </summary>
        public void AppendFragment(string source, int start, int length)
        {
            Debug.Assert(source != null, "source must not be null");
            Debug.Assert(start >= _sourcePosition, "fragments must be appended in the order of the snippet");

            for (int position = _sourcePosition; position < start; position++)
            {
                // Line breaks and tabs stay as they are; a comment or a using directive becomes spaces.
                char character = source[position];
                _text.Append(char.IsWhiteSpace(character) ? character : ' ');
            }

            _text.Append(source, start, length);
            _sourcePosition = start + length;
        }

        public override string ToString()
        {
            return _text.ToString();
        }
    }
}
