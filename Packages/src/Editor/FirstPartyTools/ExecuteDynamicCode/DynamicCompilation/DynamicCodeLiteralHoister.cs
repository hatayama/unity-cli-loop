using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Provides Dynamic Code Literal Hoister behavior for Unity CLI Loop.
    /// </summary>
    internal static class DynamicCodeLiteralHoister
    {
        internal const string LiteralParameterPrefix = "__uloop_literal_";

        /// <summary>
        /// Replaces the literals of the statements with parameters. A literal that shares its line with a
        /// declared type stays: the compiler reports errors in the statements and in the types with the same
        /// line numbers, and only an unchanged line has one meaning for a column.
        /// </summary>
        /// <param name="source">The statements, on the lines and columns they have in the snippet.</param>
        /// <param name="declaredTypes">The types of the same snippet, on their lines and columns.</param>
        public static HoistedLiteralRewriteResult Rewrite(string source, string declaredTypes = "")
        {
            StringBuilder rewrittenSource = new(source.Length);
            List<HoistedLiteralBinding> bindings = new();
            LiteralHoistScopeTracker scopeTracker = new();
            int index = 0;

            while (index < source.Length)
            {
                if (TryCopyProtectedSyntax(source, rewrittenSource, scopeTracker, ref index))
                {
                    continue;
                }

                if (TryCopyScopePunctuation(source, rewrittenSource, scopeTracker, ref index))
                {
                    continue;
                }

                if (TryHoistOrCopyLiterals(source, declaredTypes, rewrittenSource, bindings, scopeTracker, ref index))
                {
                    continue;
                }

                rewrittenSource.Append(source[index]);
                index++;
            }

            List<string> declarationLines = new();
            foreach (HoistedLiteralBinding binding in bindings)
            {
                declarationLines.Add(
                    $"{binding.TypeName} {binding.ParameterName} = ({binding.TypeName})parameters[\"{binding.ParameterName}\"];");
            }

            return new HoistedLiteralRewriteResult(
                rewrittenSource.ToString(),
                bindings,
                declarationLines);
        }

        // Copies syntax that must stay verbatim (interpolated, verbatim, and raw strings, comments,
        // and static local-function headers). Why a helper: those scanners are one skip-list,
        // and leaving them inline kept Rewrite over CA1502.
        private static bool TryCopyProtectedSyntax(
            string source,
            StringBuilder rewrittenSource,
            LiteralHoistScopeTracker scopeTracker,
            ref int index)
        {
            if (DynamicCodeLiteralSyntaxScanner.TryCopyInterpolatedStringLiteral(source, rewrittenSource, ref index))
            {
                return true;
            }

            if (DynamicCodeLiteralSyntaxScanner.TryCopyVerbatimStringLiteral(source, rewrittenSource, ref index))
            {
                return true;
            }

            if (DynamicCodeLiteralSyntaxScanner.TryCopyRawStringLiteral(source, rewrittenSource, ref index))
            {
                return true;
            }

            if (DynamicCodeLiteralSyntaxScanner.TryCopyCharLiteral(source, rewrittenSource, ref index))
            {
                return true;
            }

            if (DynamicCodeLiteralSyntaxScanner.TryCopyLineComment(source, rewrittenSource, ref index))
            {
                return true;
            }

            if (DynamicCodeLiteralSyntaxScanner.TryCopyBlockComment(source, rewrittenSource, ref index))
            {
                return true;
            }

            return scopeTracker.TryConsumeStaticLocalFunctionHeader(source, index, rewrittenSource, ref index);
        }

        private static bool TryCopyScopePunctuation(
            string source,
            StringBuilder rewrittenSource,
            LiteralHoistScopeTracker scopeTracker,
            ref int index)
        {
            if (source[index] == '{')
            {
                scopeTracker.OnOpenBrace();
                rewrittenSource.Append('{');
                index++;
                return true;
            }

            if (source[index] == '}')
            {
                scopeTracker.OnCloseBrace();
                rewrittenSource.Append('}');
                index++;
                return true;
            }

            if (source[index] == ';')
            {
                scopeTracker.OnSemicolon();
                rewrittenSource.Append(';');
                index++;
                return true;
            }

            return false;
        }

        private static bool TryHoistOrCopyLiterals(
            string source,
            string declaredTypes,
            StringBuilder rewrittenSource,
            List<HoistedLiteralBinding> bindings,
            LiteralHoistScopeTracker scopeTracker,
            ref int index)
        {
            if (scopeTracker.ShouldSuppressLiteralHoisting || SharesLineWithType(source, declaredTypes, index))
            {
                return DynamicCodeLiteralSyntaxScanner.TryCopyRegularStringLiteral(source, rewrittenSource, ref index);
            }

            if (TryHoistRegularStringLiteral(source, rewrittenSource, bindings, ref index))
            {
                return true;
            }

            return TryHoistIntegerLiteral(source, rewrittenSource, bindings, ref index);
        }

        // A character has the same index in both texts; the types can end earlier.
        private static bool SharesLineWithType(string source, string declaredTypes, int index)
        {
            // Most snippets declare no type, and looking for the start of a long line at every character adds up.
            if (declaredTypes.Length == 0)
            {
                return false;
            }

            int lineStart = index;
            while (lineStart > 0 && !SnippetPosition.IsLineBreak(source[lineStart - 1]))
            {
                lineStart--;
            }

            for (int position = lineStart; position < declaredTypes.Length; position++)
            {
                if (SnippetPosition.IsLineBreak(declaredTypes[position]))
                {
                    return false;
                }

                if (!char.IsWhiteSpace(declaredTypes[position]))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryHoistRegularStringLiteral(
            string source,
            StringBuilder rewrittenSource,
            List<HoistedLiteralBinding> bindings,
            ref int index)
        {
            if (source[index] != '"')
            {
                return false;
            }

            if (index > 0 && (source[index - 1] == '@' || source[index - 1] == '$'))
            {
                return false;
            }

            int start = index;
            index++;

            while (index < source.Length)
            {
                char current = source[index];
                // The closing quote is missing. Reading on would hide the error and merge two lines.
                if (SnippetPosition.IsLineBreak(current))
                {
                    break;
                }

                if (current == '\\')
                {
                    DynamicCodeRegularStringLiteralUnescaper.AdvanceEscapedLiteralSequence(source, ref index);
                    continue;
                }

                if (current == '"')
                {
                    index++;
                    string literalToken = source.Substring(start, index - start);
                    if (!DynamicCodeRegularStringLiteralUnescaper.TryUnescapeRegularStringLiteral(literalToken, out string value))
                    {
                        rewrittenSource.Append(literalToken);
                        return true;
                    }

                    AddBinding(source, start, index, "string", value, rewrittenSource, bindings);
                    return true;
                }

                index++;
            }

            index = start;
            return false;
        }

        private static bool TryHoistIntegerLiteral(
            string source,
            StringBuilder rewrittenSource,
            List<HoistedLiteralBinding> bindings,
            ref int index)
        {
            char current = source[index];
            if (!char.IsDigit(current))
            {
                return false;
            }

            if (index > 0)
            {
                char previous = source[index - 1];
                if (char.IsLetterOrDigit(previous) || previous == '_' || previous == '.')
                {
                    return false;
                }
            }

            int start = index;
            index++;
            while (index < source.Length && char.IsDigit(source[index]))
            {
                index++;
            }

            if (index < source.Length && (source[index] == 'L' || source[index] == 'l'))
            {
                int suffixIndex = index;
                index++;
                if (!HasIntegerLiteralBoundary(source, index))
                {
                    index = start;
                    return false;
                }

                string longToken = source.Substring(start, suffixIndex - start);
                if (!long.TryParse(longToken, NumberStyles.None, CultureInfo.InvariantCulture, out long longValue))
                {
                    index = start;
                    return false;
                }

                AddBinding(source, start, index, "long", longValue, rewrittenSource, bindings);
                return true;
            }

            if (!HasIntegerLiteralBoundary(source, index))
            {
                index = start;
                return false;
            }

            string token = source.Substring(start, index - start);
            if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int intValue))
            {
                index = start;
                return false;
            }

            AddBinding(source, start, index, "int", intValue, rewrittenSource, bindings);
            return true;
        }

        private static void AddBinding(
            string source,
            int start,
            int end,
            string typeName,
            object value,
            StringBuilder rewrittenSource,
            List<HoistedLiteralBinding> bindings)
        {
            string parameterName = CreateParameterName(bindings.Count);
            SnippetPosition position = SnippetPosition.Find(source, start);
            bindings.Add(new HoistedLiteralBinding(
                parameterName, typeName, value, position.Line, position.Column, end - start));
            rewrittenSource.Append(parameterName);
        }

        private static bool HasIntegerLiteralBoundary(string source, int index)
        {
            if (index >= source.Length)
            {
                return true;
            }

            char next = source[index];
            return !char.IsLetter(next) && !char.IsDigit(next) && next != '_' && next != '.';
        }

        private static string CreateParameterName(int index)
        {
            return $"{LiteralParameterPrefix}{index}";
        }
    }

    /// <summary>
    /// Carries the result data produced by Hoisted Literal Rewrite behavior.
    /// </summary>
    internal sealed class HoistedLiteralRewriteResult
    {
        public string RewrittenSource { get; }
        public List<HoistedLiteralBinding> Bindings { get; }
        public List<string> DeclarationLines { get; }

        public HoistedLiteralRewriteResult(
            string rewrittenSource,
            List<HoistedLiteralBinding> bindings,
            List<string> declarationLines)
        {
            RewrittenSource = rewrittenSource;
            Bindings = bindings;
            DeclarationLines = declarationLines;
        }
    }
}
