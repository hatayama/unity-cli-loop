using System.Collections.Generic;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Lightweight C# source scanner that determines top-level structure without Roslyn.
    /// Tracks string literals, comments, and brace depth to classify source into one of three modes.
    /// </summary>
    internal static class SourceShaper
    {
        private const string NamespaceKeyword = "namespace";

        public static SourceShapeResult Analyze(string source)
        {
            Debug.Assert(source != null, "source must not be null");

            SourceShapeResult result = new();
            int length = source.Length;
            int pos = 0;
            int braceDepth = 0;

            while (pos < length)
            {
                pos = SkipWhitespace(source, pos);
                if (pos >= length) break;

                if (braceDepth == 0)
                {
                    SourceTopLevelStep topLevelStep = AnalyzeTopLevelSourceStep(
                        source,
                        pos,
                        braceDepth,
                        result);
                    pos = topLevelStep.Position;
                    braceDepth = topLevelStep.BraceDepth;
                }
                else
                {
                    pos = SourceTokenScanner.AdvanceInsideBlock(source, pos, ref braceDepth);
                }
            }

            return result;
        }

        private static SourceTopLevelStep AnalyzeTopLevelSourceStep(
            string source,
            int pos,
            int braceDepth,
            SourceShapeResult result)
        {
            SourceTopLevelStep? commentStep = TryAnalyzeTopLevelComment(source, pos, braceDepth);
            if (commentStep.HasValue)
            {
                return commentStep.Value;
            }

            if (IsDirectiveBeforeDeclarationOrEnd(source, pos))
            {
                return AddDirectiveStep(source, pos, braceDepth, result);
            }

            SourceTopLevelStep? usingStep = TryAnalyzeTopLevelUsing(source, pos, braceDepth, result);
            if (usingStep.HasValue)
            {
                return usingStep.Value;
            }

            SourceTopLevelStep? declarationStep = TryAnalyzeTopLevelDeclaration(source, pos, braceDepth, result);
            return declarationStep ?? AnalyzeTopLevelStatement(source, pos, braceDepth, result);
        }

        private static SourceTopLevelStep? TryAnalyzeTopLevelComment(
            string source,
            int pos,
            int braceDepth)
        {
            if (SourceTokenScanner.TryMatchLineComment(source, pos, out int afterComment))
            {
                return new SourceTopLevelStep(afterComment, braceDepth);
            }

            if (SourceTokenScanner.TryMatchBlockComment(source, pos, out int afterBlock))
            {
                return new SourceTopLevelStep(afterBlock, braceDepth);
            }

            return null;
        }

        private static SourceTopLevelStep? TryAnalyzeTopLevelUsing(
            string source,
            int pos,
            int braceDepth,
            SourceShapeResult result)
        {
            TopLevelUsing topLevelUsing = TopLevelUsingParser.Parse(source, pos);
            switch (topLevelUsing.Kind)
            {
                case TopLevelUsingKind.None:
                    return null;
                case TopLevelUsingKind.Declaration:
                case TopLevelUsingKind.Statement:
                    return AnalyzeTopLevelStatement(source, pos, braceDepth, result);
                default:
                    return AddUsingDirectiveStep(source, pos, braceDepth, topLevelUsing, result);
            }
        }

        private static SourceTopLevelStep AddUsingDirectiveStep(
            string source,
            int segmentStart,
            int braceDepth,
            TopLevelUsing directive,
            SourceShapeResult result)
        {
            int semiEnd = SourceTokenScanner.FindSemicolon(source, segmentStart);
            result.UsingDirectiveCollector.AddUsing(source.Substring(segmentStart, semiEnd - segmentStart + 1).TrimEnd());

            // Recorded so WrapperTemplate can skip a default alias the user's code already defines.
            if (directive.AliasName != null)
            {
                result.AliasedNames.Add(directive.AliasName);
            }

            return new SourceTopLevelStep(semiEnd + 1, braceDepth);
        }

        private static SourceTopLevelStep? TryAnalyzeTopLevelDeclaration(
            string source,
            int pos,
            int braceDepth,
            SourceShapeResult result)
        {
            if (StartsWithKeyword(source, pos, NamespaceKeyword))
            {
                result.HasNamespaceDeclaration = true;
                return SkipTopLevelBlock(source, pos, braceDepth);
            }

            if (!TopLevelTypeDeclarationParser.TryParse(source, pos, out TopLevelTypeDeclaration declaration))
            {
                return null;
            }

            result.HasTypeDeclaration = true;
            result.DeclaredTypesBuilder.AppendFragment(source, pos, declaration.End - pos);
            CopyConditionsOfType(source, pos, declaration.End, result);
            return new SourceTopLevelStep(declaration.End, braceDepth);
        }

        // Without this, a directive would be read as the start of the declaration or the using directive after
        // it, or as a statement of its own at the end. Before a statement it stays part of that statement.
        private static bool IsDirectiveBeforeDeclarationOrEnd(string source, int pos)
        {
            if (!SourceTokenScanner.TryMatchDirective(source, pos, out int next))
            {
                return false;
            }

            do
            {
                next = SourceTokenScanner.SkipWhitespaceAndComments(source, next);
            }
            while (SourceTokenScanner.TryMatchDirective(source, next, out next));

            return next >= source.Length
                || StartsWithKeyword(source, next, NamespaceKeyword)
                || TopLevelUsingParser.Parse(source, next).IsDirective
                || TopLevelTypeDeclarationParser.TryParse(source, next, out _);
        }

        private static SourceTopLevelStep AddDirectiveStep(
            string source,
            int pos,
            int braceDepth,
            SourceShapeResult result)
        {
            SourceTokenScanner.TryMatchDirective(source, pos, out int directiveEnd);
            result.TopLevelBodyBuilder.AppendFragment(source, pos, directiveEnd - pos);
            result.DeclaredTypesBuilder.AppendFragment(source, pos, directiveEnd - pos);
            AddCondition(source, pos, directiveEnd, result);
            return new SourceTopLevelStep(directiveEnd, braceDepth);
        }

        private static void AddCondition(string source, int pos, int directiveEnd, SourceShapeResult result)
        {
            if (SourceTokenScanner.IsConditionDirective(source, pos))
            {
                result.UsingDirectiveCollector.AddCondition(source, pos, directiveEnd - pos);
            }
        }

        private static SourceTopLevelStep AnalyzeTopLevelStatement(
            string source,
            int pos,
            int braceDepth,
            SourceShapeResult result)
        {
            result.HasTopLevelStatements = true;
            int nextBraceDepth = braceDepth;
            int stmtEnd = SourceTokenScanner.FindStatementEnd(source, pos, ref nextBraceDepth);
            result.TopLevelBodyBuilder.AppendFragment(source, pos, stmtEnd - pos + 1);
            CopyDirectivesOfStatement(source, pos, stmtEnd + 1, result);
            return new SourceTopLevelStep(stmtEnd + 1, nextBraceDepth);
        }

        // An #if can stand in front of a statement and its #endif behind a type, so the text with the types
        // needs every directive of the snippet to stay balanced.
        private static void CopyDirectivesOfStatement(string source, int start, int end, SourceShapeResult result)
        {
            for (int pos = start; pos < end; pos = SourceTokenScanner.AdvanceOneToken(source, pos))
            {
                if (SourceTokenScanner.TryMatchDirective(source, pos, out int directiveEnd))
                {
                    result.DeclaredTypesBuilder.AppendFragment(source, pos, directiveEnd - pos);
                    AddCondition(source, pos, directiveEnd, result);
                }
            }
        }

        // An #if in front of a type can end inside its header. Other directives in a type only concern the type.
        private static void CopyConditionsOfType(string source, int start, int end, SourceShapeResult result)
        {
            for (int pos = start; pos < end; pos = SourceTokenScanner.AdvanceOneToken(source, pos))
            {
                if (SourceTokenScanner.IsConditionDirective(source, pos)
                    && SourceTokenScanner.TryMatchDirective(source, pos, out int directiveEnd))
                {
                    result.TopLevelBodyBuilder.AppendFragment(source, pos, directiveEnd - pos);
                    AddCondition(source, pos, directiveEnd, result);
                }
            }
        }

        private static SourceTopLevelStep SkipTopLevelBlock(string source, int pos, int braceDepth)
        {
            int nextBraceDepth = braceDepth;
            int nextPosition = SourceTokenScanner.SkipBlock(source, pos, ref nextBraceDepth);
            return new SourceTopLevelStep(nextPosition, nextBraceDepth);
        }

        internal static int SkipWhitespace(string s, int pos)
        {
            return SourceTokenScanner.SkipWhitespace(s, pos);
        }

        private static bool StartsWithKeyword(string s, int pos, string keyword)
        {
            return SourceTokenScanner.StartsWithKeyword(s, pos, keyword);
        }

        internal static int AdvanceOneTokenPublic(string s, int pos)
        {
            return SourceTokenScanner.AdvanceOneToken(s, pos);
        }

        private readonly struct SourceTopLevelStep
        {
            public SourceTopLevelStep(int position, int braceDepth)
            {
                Position = position;
                BraceDepth = braceDepth;
            }

            public int Position { get; }
            public int BraceDepth { get; }
        }
    }

    /// <summary>
    /// Carries the result data produced by Source Shape behavior.
    /// </summary>
    internal sealed class SourceShapeResult
    {
        public SnippetUsingDirectiveCollector UsingDirectiveCollector { get; } = new SnippetUsingDirectiveCollector();
        public IReadOnlyList<string> UsingDirectives => UsingDirectiveCollector.Lines;
        public HashSet<string> AliasedNames { get; } = new HashSet<string>(System.StringComparer.Ordinal);
        public bool HasNamespaceDeclaration { get; set; }
        public bool HasTypeDeclaration { get; set; }
        public bool HasTopLevelStatements { get; set; }
        public SnippetLineAlignedTextBuilder TopLevelBodyBuilder { get; } = new SnippetLineAlignedTextBuilder();
        // The types the snippet declares next to its statements, and the preprocessor directives of the snippet.
        public SnippetLineAlignedTextBuilder DeclaredTypesBuilder { get; } = new SnippetLineAlignedTextBuilder();
    }
}
