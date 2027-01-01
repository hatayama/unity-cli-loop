using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Spells a use of a member so that the compiler can be asked about it on its own.
/// </summary>
internal static class StandaloneExpression
{
    /// <summary>
    /// The use itself, or for one behind a '?.' the same use of a default value of the receiver's
    /// type: the receiver is no part of the expression there, and only its type decides what the use
    /// means. Null when that type is unknown.
    /// </summary>
    internal static ExpressionSyntax FindOrNull(SemanticModel semanticModel, ExpressionSyntax use)
    {
        ExpressionSyntax binding = use.DescendantNodesAndSelf()
            .OfType<ExpressionSyntax>()
            .FirstOrDefault(node => node is MemberBindingExpressionSyntax or ElementBindingExpressionSyntax
                && !use.Span.Contains(ConditionalAccessOf(node).Span));
        if (binding == null)
        {
            return use;
        }

        ITypeSymbol receiverType = WithoutNullable(
            semanticModel.GetTypeInfo(ConditionalAccessOf(binding).Expression).Type);
        return receiverType == null ? null : use.ReplaceNode(binding, OnDefaultOf(receiverType, binding));
    }

    private static ConditionalAccessExpressionSyntax ConditionalAccessOf(ExpressionSyntax binding)
    {
        return binding.Ancestors()
            .OfType<ConditionalAccessExpressionSyntax>()
            .First(access => access.WhenNotNull.Span.Contains(binding.Span));
    }

    private static ITypeSymbol WithoutNullable(ITypeSymbol type)
    {
        return type is INamedTypeSymbol { OriginalDefinition: { SpecialType: SpecialType.System_Nullable_T } } nullable
            ? nullable.TypeArguments[0]
            : type;
    }

    private static ExpressionSyntax OnDefaultOf(ITypeSymbol type, ExpressionSyntax binding)
    {
        ExpressionSyntax receiver = SyntaxFactory.DefaultExpression(
            SyntaxFactory.ParseTypeName(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));
        return binding is ElementBindingExpressionSyntax element
            ? SyntaxFactory.ElementAccessExpression(receiver, element.ArgumentList)
            : SyntaxFactory.MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                receiver,
                ((MemberBindingExpressionSyntax)binding).Name);
    }
}
