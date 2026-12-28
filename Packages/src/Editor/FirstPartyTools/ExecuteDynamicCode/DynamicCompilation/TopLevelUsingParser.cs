using System.Text;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Tells the C# constructs that start with the using keyword apart by their syntax, so everything that
    /// shapes or reads a snippet agrees on which of them are directives.
    /// </summary>
    internal static class TopLevelUsingParser
    {
        private const string GlobalKeyword = "global";
        private const string UsingKeyword = "using";
        private const string StaticKeyword = "static";
        private const string UnsafeKeyword = "unsafe";
        private const string VarKeyword = "var";

        /// <summary>
        /// Classifies the construct at a position. The kind is None when no using starts there.
        /// </summary>
        public static TopLevelUsing Parse(string source, int position)
        {
            Debug.Assert(source != null, "source must not be null");
            Debug.Assert(position >= 0, "position must be non-negative");

            bool isGlobal = SourceTokenScanner.StartsWithKeyword(source, position, GlobalKeyword);
            int usingPosition = isGlobal
                ? SourceTokenScanner.SkipWhitespaceAndComments(source, position + GlobalKeyword.Length)
                : position;
            if (!SourceTokenScanner.StartsWithKeyword(source, usingPosition, UsingKeyword))
            {
                return new TopLevelUsing(TopLevelUsingKind.None, position, null);
            }

            int operandPosition = SourceTokenScanner.SkipWhitespaceAndComments(
                source,
                usingPosition + UsingKeyword.Length);

            // Only a directive can be global, so what follows cannot turn it into a statement.
            if (!isGlobal && HasCharacterAt(source, operandPosition, '('))
            {
                return new TopLevelUsing(TopLevelUsingKind.Statement, operandPosition, null);
            }

            if (!isGlobal && IsDeclaration(source, operandPosition))
            {
                return new TopLevelUsing(TopLevelUsingKind.Declaration, operandPosition, null);
            }

            return ParseDirective(source, operandPosition);
        }

        /// <summary>
        /// Reads the name that a namespace or alias directive refers to, without comments and white space.
        /// </summary>
        public static string ReadDirectiveTarget(string source, TopLevelUsing directive, int semicolonPosition)
        {
            Debug.Assert(source != null, "source must not be null");
            Debug.Assert(semicolonPosition <= source.Length, "semicolonPosition must be inside source");

            StringBuilder target = new();
            int position = SourceTokenScanner.SkipWhitespaceAndComments(source, directive.OperandPosition);
            while (position < semicolonPosition)
            {
                target.Append(source[position]);
                position = SourceTokenScanner.SkipWhitespaceAndComments(source, position + 1);
            }

            return target.ToString();
        }

        private static TopLevelUsing ParseDirective(string source, int operandPosition)
        {
            if (SourceTokenScanner.StartsWithKeyword(source, operandPosition, StaticKeyword))
            {
                return new TopLevelUsing(TopLevelUsingKind.StaticDirective, operandPosition, null);
            }

            int namePosition = SkipUnsafeKeyword(source, operandPosition);
            if (!TrySkipIdentifier(source, namePosition, out int nameEnd))
            {
                return new TopLevelUsing(TopLevelUsingKind.NamespaceDirective, operandPosition, null);
            }

            int equalsPosition = SourceTokenScanner.SkipWhitespaceAndComments(source, nameEnd);
            if (!HasCharacterAt(source, equalsPosition, '='))
            {
                return new TopLevelUsing(TopLevelUsingKind.NamespaceDirective, operandPosition, null);
            }

            // "@Name" and "Name" are the same identifier.
            string aliasName = source.Substring(namePosition, nameEnd - namePosition).TrimStart('@');
            return new TopLevelUsing(TopLevelUsingKind.AliasDirective, equalsPosition + 1, aliasName);
        }

        // A type followed by a name can only be a declaration: a directive has "=" after a single name, or
        // ";" after a namespace. The compiler decides in the same way.
        private static bool IsDeclaration(string source, int position)
        {
            // The scan reads words, so these two keywords of a directive would pass as the type.
            if (SourceTokenScanner.StartsWithKeyword(source, position, StaticKeyword)
                || SourceTokenScanner.StartsWithKeyword(source, position, UnsafeKeyword))
            {
                return false;
            }

            // No directive starts with var, so what follows it is a mistake in a declaration, and the compiler has to
            // find it on its line of the snippet.
            if (SourceTokenScanner.StartsWithKeyword(source, position, VarKeyword))
            {
                return true;
            }

            return TrySkipType(source, position, out int typeEnd) && TrySkipIdentifier(source, typeEnd, out int _);
        }

        // Ends on the first token after the type.
        private static bool TrySkipType(string source, int position, out int end)
        {
            end = position;
            while (true)
            {
                if (!TrySkipIdentifier(source, end, out int identifierEnd))
                {
                    return false;
                }

                end = SourceTokenScanner.SkipWhitespaceAndComments(source, identifierEnd);
                if (HasCharacterAt(source, end, '<'))
                {
                    end = SkipTypeArguments(source, end);
                }

                int separatorLength = GetNameSeparatorLength(source, end);
                if (separatorLength == 0)
                {
                    break;
                }

                end = SourceTokenScanner.SkipWhitespaceAndComments(source, end + separatorLength);
            }

            end = SkipNullableAndArraySuffixes(source, end);
            return true;
        }

        private static int GetNameSeparatorLength(string source, int position)
        {
            if (HasCharacterAt(source, position, '.'))
            {
                return 1;
            }

            return HasCharacterAt(source, position, ':') && HasCharacterAt(source, position + 1, ':') ? 2 : 0;
        }

        internal static int SkipTypeArguments(string source, int position)
        {
            int depth = 0;
            int current = position;
            while (current < source.Length)
            {
                if (source[current] == '<')
                {
                    depth++;
                }
                else if (source[current] == '>')
                {
                    depth--;
                }

                current = SourceTokenScanner.SkipWhitespaceAndComments(source, current + 1);
                if (depth == 0)
                {
                    return current;
                }
            }

            return current;
        }

        private static int SkipNullableAndArraySuffixes(string source, int position)
        {
            int current = position;
            while (HasCharacterAt(source, current, '?') || HasCharacterAt(source, current, '['))
            {
                int suffixEnd = source[current] == '['
                    ? SourceTokenScanner.SkipAttributeBlock(source, current)
                    : current + 1;
                current = SourceTokenScanner.SkipWhitespaceAndComments(source, suffixEnd);
            }

            return current;
        }

        private static int SkipUnsafeKeyword(string source, int position)
        {
            return SourceTokenScanner.StartsWithKeyword(source, position, UnsafeKeyword)
                ? SourceTokenScanner.SkipWhitespaceAndComments(source, position + UnsafeKeyword.Length)
                : position;
        }

        internal static bool TrySkipIdentifier(string source, int position, out int end)
        {
            end = position;
            int current = HasCharacterAt(source, position, '@') ? position + 1 : position;
            if (current >= source.Length || !(char.IsLetter(source[current]) || source[current] == '_'))
            {
                return false;
            }

            while (current < source.Length && (char.IsLetterOrDigit(source[current]) || source[current] == '_'))
            {
                current++;
            }

            end = current;
            return true;
        }

        private static bool HasCharacterAt(string source, int position, char expected)
        {
            return position < source.Length && source[position] == expected;
        }
    }

    /// <summary>
    /// Names the C# constructs that start with the using keyword.
    /// </summary>
    internal enum TopLevelUsingKind
    {
        None,
        NamespaceDirective,
        StaticDirective,
        AliasDirective,
        Declaration,
        Statement
    }

    /// <summary>
    /// Describes one using construct found by <see cref="TopLevelUsingParser"/>.
    /// </summary>
    internal readonly struct TopLevelUsing
    {
        public TopLevelUsing(TopLevelUsingKind kind, int operandPosition, string aliasName)
        {
            Kind = kind;
            OperandPosition = operandPosition;
            AliasName = aliasName;
        }

        public TopLevelUsingKind Kind { get; }

        public bool IsDirective =>
            Kind == TopLevelUsingKind.NamespaceDirective
            || Kind == TopLevelUsingKind.StaticDirective
            || Kind == TopLevelUsingKind.AliasDirective;

        // Where the text after the keyword starts; for an alias, the text after its equals sign.
        public int OperandPosition { get; }

        // Null unless the kind is AliasDirective.
        public string AliasName { get; }
    }
}
