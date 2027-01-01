using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Spells out names that a shim would hide. A shim may bear the name of its member, and a name in
/// its code then means the shim, where the same name in the member could mean a type, as the 'Color'
/// of 'Color Color' does, a namespace, or a static member that a using directive brings in.
/// </summary>
internal static class ShimNameClash
{
    /// <summary>
    /// The full name of what a name at the position of the source means, or null when it is none
    /// that a shim would hide.
    /// </summary>
    internal static ExpressionSyntax QualifyOrNull(
        SemanticModel semanticModel,
        SimpleNameSyntax name,
        int position,
        ISymbol symbol)
    {
        bool mayBeHidden = symbol is INamespaceOrTypeSymbol || (symbol.IsStatic && symbol.ContainingType != null);
        if (!mayBeHidden
            || CallerNames.FindMemberAroundOrNull(semanticModel, position) is not IMethodSymbol member
            || CallerNames.NameGivenBy(member) != name.Identifier.ValueText)
        {
            return null;
        }

        return symbol is INamespaceOrTypeSymbol
            ? FullNameOf(symbol).WithTriviaFrom(name)
            : SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    FullNameOf(symbol.ContainingType),
                    name.WithoutTrivia())
                .WithTriviaFrom(name);
    }

    private static TypeSyntax FullNameOf(ISymbol namespaceOrType)
    {
        return SyntaxFactory.ParseTypeName(namespaceOrType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
    }
}
