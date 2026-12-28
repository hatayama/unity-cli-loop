using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Recognizes a type declaration among the statements of a snippet by its syntax, in the way the compiler
    /// tells it apart from a statement, and finds where it ends.
    /// </summary>
    internal static class TopLevelTypeDeclarationParser
    {
        private const string DelegateKeyword = "delegate";
        private const string RecordKeyword = "record";

        // Reserved words, so no statement can start with them.
        private static readonly string[] ReservedTypeKeywords = { "class", "struct", "interface", "enum" };

        private static readonly string[] Modifiers =
        {
            "public", "internal", "private", "protected", "static", "sealed", "abstract", "partial", "readonly",
            "ref", "unsafe"
        };

        /// <summary>
        /// Reads the type declaration that starts at a position, with its attributes and modifiers.
        /// Returns false when something else starts there.
        /// </summary>
        public static bool TryParse(string source, int position, out TopLevelTypeDeclaration declaration)
        {
            Debug.Assert(source != null, "source must not be null");
            Debug.Assert(position >= 0, "position must be non-negative");

            declaration = default;
            int keywordPosition = SkipModifiers(source, SkipAttributes(source, position));
            if (!TryFindName(source, keywordPosition, out int namePosition))
            {
                return false;
            }

            TopLevelUsingParser.TrySkipIdentifier(source, namePosition, out int nameEnd);
            string name = source.Substring(namePosition, nameEnd - namePosition).TrimStart('@');
            declaration = new TopLevelTypeDeclaration(name, FindEnd(source, keywordPosition));
            return true;
        }

        private static int SkipAttributes(string source, int position)
        {
            int current = position;
            while (current < source.Length && source[current] == '[')
            {
                current = SourceTokenScanner.SkipWhitespaceAndComments(
                    source,
                    SourceTokenScanner.SkipAttributeBlock(source, current));
            }

            return current;
        }

        private static int SkipModifiers(string source, int position)
        {
            int current = position;
            while (TrySkipAnyKeyword(source, current, Modifiers, out int afterModifier))
            {
                current = afterModifier;
            }

            return current;
        }

        // The name can be empty when the declaration is incomplete; the compiler then reports what is missing.
        private static bool TryFindName(string source, int position, out int namePosition)
        {
            if (TrySkipAnyKeyword(source, position, ReservedTypeKeywords, out namePosition))
            {
                return true;
            }

            if (SourceTokenScanner.StartsWithKeyword(source, position, DelegateKeyword))
            {
                return TryFindDelegateName(source, position + DelegateKeyword.Length, out namePosition);
            }

            return SourceTokenScanner.StartsWithKeyword(source, position, RecordKeyword)
                && TryFindRecordName(source, position + RecordKeyword.Length, out namePosition);
        }

        // An anonymous method cannot start a statement, but a function pointer type can.
        private static bool TryFindDelegateName(string source, int position, out int namePosition)
        {
            namePosition = SourceTokenScanner.SkipWhitespaceAndComments(source, position);
            if (namePosition < source.Length && source[namePosition] == '*')
            {
                return false;
            }

            // The name is the last word before the parameter list; a tuple as the return type opens a
            // parenthesis before any word was read.
            bool hasWord = false;
            int current = namePosition;
            while (current < source.Length && source[current] != ';' && !(hasWord && source[current] == '('))
            {
                if (source[current] == '<')
                {
                    current = TopLevelUsingParser.SkipTypeArguments(source, current);
                    continue;
                }

                if (TopLevelUsingParser.TrySkipIdentifier(source, current, out int wordEnd))
                {
                    namePosition = current;
                    hasWord = true;
                    current = wordEnd;
                    continue;
                }

                current = SourceTokenScanner.AdvanceOneToken(source, current);
            }

            return true;
        }

        // "record" is also a legal name of a variable, a method or a type. Like the compiler, only a name
        // followed by what can continue a declaration makes it a type.
        private static bool TryFindRecordName(string source, int position, out int namePosition)
        {
            namePosition = SourceTokenScanner.SkipWhitespaceAndComments(source, position);
            if (TrySkipAnyKeyword(source, namePosition, ReservedTypeKeywords, out int afterKeyword))
            {
                namePosition = afterKeyword;
                return true;
            }

            if (!TopLevelUsingParser.TrySkipIdentifier(source, namePosition, out int nameEnd))
            {
                return false;
            }

            int next = SourceTokenScanner.SkipWhitespaceAndComments(source, nameEnd);
            return next < source.Length && "({:;<".IndexOf(source[next]) >= 0;
        }

        private static bool TrySkipAnyKeyword(string source, int position, string[] keywords, out int next)
        {
            foreach (string keyword in keywords)
            {
                if (SourceTokenScanner.StartsWithKeyword(source, position, keyword))
                {
                    next = SourceTokenScanner.SkipWhitespaceAndComments(source, position + keyword.Length);
                    return true;
                }
            }

            next = position;
            return false;
        }

        // A type ends with its body or, without one, at the semicolon. Braces inside parentheses or brackets
        // belong to an argument, not to the body.
        private static int FindEnd(string source, int position)
        {
            int nesting = 0;
            int current = position;
            while (current < source.Length)
            {
                char character = source[current];
                if (nesting == 0 && character == ';')
                {
                    return current + 1;
                }

                if (nesting == 0 && character == '{')
                {
                    int braceDepth = 0;
                    return SkipOptionalSemicolon(source, SourceTokenScanner.SkipBlock(source, current, ref braceDepth));
                }

                nesting += GetNestingChange(character);
                current = SourceTokenScanner.AdvanceOneToken(source, current);
            }

            return source.Length;
        }

        private static int GetNestingChange(char character)
        {
            if (character == '(' || character == '[')
            {
                return 1;
            }

            return character == ')' || character == ']' ? -1 : 0;
        }

        // C# allows a semicolon after the body. Left behind, it would count as a statement.
        private static int SkipOptionalSemicolon(string source, int position)
        {
            int next = SourceTokenScanner.SkipWhitespaceAndComments(source, position);
            return next < source.Length && source[next] == ';' ? next + 1 : position;
        }
    }

    /// <summary>
    /// Describes one type declaration found by <see cref="TopLevelTypeDeclarationParser"/>.
    /// </summary>
    internal readonly struct TopLevelTypeDeclaration
    {
        public TopLevelTypeDeclaration(string name, int end)
        {
            Name = name;
            End = end;
        }

        public string Name { get; }

        // The position after the last character of the declaration.
        public int End { get; }
    }
}
