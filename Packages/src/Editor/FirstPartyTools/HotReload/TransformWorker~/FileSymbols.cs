using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// The preprocessor symbols of one source file: those of the project, as the '#define' and '#undef'
/// lines at the top of the file change them.
/// </summary>
internal static class FileSymbols
{
    internal static bool IsDefinedIn(SyntaxTree file, string symbol)
    {
        DirectiveTriviaSyntax last = DirectivesOf(file).LastOrDefault(directive => NameOf(directive) == symbol);
        return last == null ? IsDefinedByProject(file, symbol) : last is DefineDirectiveTriviaSyntax;
    }

    /// <summary>
    /// The symbols that at least one of the files defines and the project does not.
    /// </summary>
    internal static IEnumerable<string> DefinedByAnyOf(IEnumerable<SyntaxTree> files)
    {
        return files
            .SelectMany(file => ChangedIn(file).Where(symbol => IsDefinedIn(file, symbol)))
            .Distinct();
    }

    /// <summary>
    /// The lines that give a new file the symbols of this one, or an empty text where the file has
    /// those of the project. Two files with the same lines have the same symbols.
    /// </summary>
    internal static string LinesFor(SyntaxTree file)
    {
        StringBuilder lines = new StringBuilder();
        foreach (string symbol in ChangedIn(file))
        {
            lines.Append(IsDefinedIn(file, symbol) ? "#define " : "#undef ").AppendLine(symbol);
        }

        return lines.ToString();
    }

    private static IEnumerable<string> ChangedIn(SyntaxTree file)
    {
        return DirectivesOf(file)
            .Select(NameOf)
            .Distinct()
            .Where(symbol => IsDefinedIn(file, symbol) != IsDefinedByProject(file, symbol))
            .OrderBy(symbol => symbol, StringComparer.Ordinal);
    }

    private static bool IsDefinedByProject(SyntaxTree file, string symbol)
    {
        return file.Options.PreprocessorSymbolNames.Contains(symbol);
    }

    private static string NameOf(DirectiveTriviaSyntax directive)
    {
        return directive is DefineDirectiveTriviaSyntax define
            ? define.Name.ValueText
            : ((UndefDirectiveTriviaSyntax)directive).Name.ValueText;
    }

    // C# allows both directives only before the first token of a file.
    private static IEnumerable<DirectiveTriviaSyntax> DirectivesOf(SyntaxTree file)
    {
        return file.GetRoot().GetFirstToken(includeZeroWidth: true).LeadingTrivia
            .Where(trivia => trivia.IsKind(SyntaxKind.DefineDirectiveTrivia) || trivia.IsKind(SyntaxKind.UndefDirectiveTrivia))
            .Select(trivia => (DirectiveTriviaSyntax)trivia.GetStructure())
            .Where(directive => directive.IsActive);
    }
}
