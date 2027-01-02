using System;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// The text of code that a patch copies out of a file, without the directives that choose between
/// parts of the file or name them. A copy can hold one of them without its partner, such as an
/// '#endif' whose '#if' stands before the copied part, and that does not compile. What is left out is
/// blank, so every position stays what it is in the file.
/// </summary>
internal static class CopiedSource
{
    /// <summary>
    /// The full text of a part of a file. The symbols that the file defines are left out too, because
    /// a part may come to stand after other code; see <see cref="FileSymbols.LinesFor"/>.
    /// </summary>
    internal static StringBuilder TextOfPart(SyntaxNode part)
    {
        return TextWithout(part, trivia => IsBranchOrRegion(trivia)
            || trivia.IsKind(SyntaxKind.DefineDirectiveTrivia)
            || trivia.IsKind(SyntaxKind.UndefDirectiveTrivia));
    }

    /// <summary>
    /// The text of a whole file, for a copy that takes declarations out of it. It keeps the symbols
    /// that the file defines.
    /// </summary>
    internal static StringBuilder TextOfFile(CompilationUnitSyntax file)
    {
        return TextWithout(file, IsBranchOrRegion);
    }

    /// <summary>
    /// Overwrites this span of the text with spaces and keeps its line ends.
    /// </summary>
    internal static void Blank(StringBuilder text, TextSpan span)
    {
        for (int index = span.Start; index < span.End; index++)
        {
            if (text[index] != '\n' && text[index] != '\r')
            {
                text[index] = ' ';
            }
        }
    }

    private static StringBuilder TextWithout(SyntaxNode node, Func<SyntaxTrivia, bool> isLeftOut)
    {
        StringBuilder text = new StringBuilder(node.ToFullString());
        foreach (SyntaxTrivia trivia in node.DescendantTrivia())
        {
            if (isLeftOut(trivia))
            {
                Blank(text, new TextSpan(trivia.FullSpan.Start - node.FullSpan.Start, trivia.FullSpan.Length));
            }
        }

        return text;
    }

    private static bool IsBranchOrRegion(SyntaxTrivia trivia)
    {
        return trivia.Kind() switch
        {
            SyntaxKind.IfDirectiveTrivia => true,
            SyntaxKind.ElifDirectiveTrivia => true,
            SyntaxKind.ElseDirectiveTrivia => true,
            SyntaxKind.EndIfDirectiveTrivia => true,
            SyntaxKind.DisabledTextTrivia => true,
            SyntaxKind.RegionDirectiveTrivia => true,
            SyntaxKind.EndRegionDirectiveTrivia => true,
            // Any directive in a part that is switched off, such as an '#error', would come to life
            // without the '#if' around it.
            _ => trivia.GetStructure() is DirectiveTriviaSyntax { IsActive: false }
        };
    }
}
