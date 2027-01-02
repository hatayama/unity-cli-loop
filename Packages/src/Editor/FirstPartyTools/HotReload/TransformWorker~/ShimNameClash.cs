using System;
using System.Collections.Generic;
using System.Linq;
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
    /// that the shim of the member around it would hide.
    /// </summary>
    internal static ExpressionSyntax QualifyOrNull(
        SemanticModel semanticModel,
        SimpleNameSyntax name,
        int position,
        ISymbol symbol)
    {
        return CallerNames.FindMemberAroundOrNull(semanticModel, position) is IMethodSymbol member
            && CallerNames.NameGivenBy(member) == name.Identifier.ValueText
                ? FullNameOrNull(name, symbol)
                : null;
    }

    /// <summary>
    /// The full name of the type, the namespace or the static member that a name means, or null for
    /// any other name.
    /// </summary>
    internal static ExpressionSyntax FullNameOrNull(SimpleNameSyntax name, ISymbol symbol)
    {
        if (symbol is INamespaceOrTypeSymbol)
        {
            return FullNameOf(symbol).WithTriviaFrom(name);
        }

        return symbol.IsStatic && symbol.ContainingType != null
            ? SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    FullNameOf(symbol.ContainingType),
                    name.WithoutTrivia())
                .WithTriviaFrom(name)
            : null;
    }

    private static TypeSyntax FullNameOf(ISymbol namespaceOrType)
    {
        return SyntaxFactory.ParseTypeName(namespaceOrType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
    }
}
