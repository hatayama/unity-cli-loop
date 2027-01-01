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
    /// The initializer of an added field or property with every such name spelled out, because it may
    /// run in the shim of any member. Null for none.
    /// </summary>
    internal static ExpressionSyntax SpellOutOrNull(SemanticModel semanticModel, ExpressionSyntax initializer)
    {
        return (ExpressionSyntax)new NameSpeller(semanticModel).Visit(initializer);
    }

    private static ExpressionSyntax FullNameOrNull(SimpleNameSyntax name, ISymbol symbol)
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

    private sealed class NameSpeller : CSharpSyntaxRewriter
    {
        private readonly SemanticModel _semanticModel;

        internal NameSpeller(SemanticModel semanticModel)
        {
            _semanticModel = semanticModel;
        }

        public override SyntaxNode VisitIdentifierName(IdentifierNameSyntax node)
        {
            return node.IsVar ? node : SpellOut(node, node);
        }

        public override SyntaxNode VisitGenericName(GenericNameSyntax node)
        {
            return SpellOut(node, (GenericNameSyntax)base.VisitGenericName(node));
        }

        // Why not the operand of nameof: a full name that consists of one name alone is none.
        public override SyntaxNode VisitInvocationExpression(InvocationExpressionSyntax node)
        {
            if (!NameofRules.IsNameofInvocation(node))
            {
                return base.VisitInvocationExpression(node);
            }

            // Why the value where it is known: a shim may hide the first name of a longer operand.
            return NameofRules.FindBoundNameofValueOrNull(node, _semanticModel) is string name
                ? SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(name))
                    .WithTriviaFrom(node)
                : node;
        }

        public override SyntaxNode VisitInterpolation(InterpolationSyntax node)
        {
            return InterpolationParentheses.AddWhereNeeded((InterpolationSyntax)base.VisitInterpolation(node));
        }

        private ExpressionSyntax SpellOut(SimpleNameSyntax node, SimpleNameSyntax visited)
        {
            return !HarmonyAccessorShimRewrite.IsNameSideOfLargerExpression(node)
                && _semanticModel.GetSymbolInfo(node).Symbol is ISymbol symbol
                    ? FullNameOrNull(visited, symbol) ?? visited
                    : visited;
        }
    }
}
