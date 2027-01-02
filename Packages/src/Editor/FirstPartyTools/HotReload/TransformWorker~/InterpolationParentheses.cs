using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Keeps the holes of an interpolated string readable for the compiler after a name in them was
/// spelled out.
/// </summary>
internal static class InterpolationParentheses
{
    internal static InterpolationSyntax AddWhereNeeded(InterpolationSyntax interpolation)
    {
        // Why: a top-level ':' in an interpolation hole starts a format clause, so a
        // rewrite that inserts bare `global::` yields CS0103 ('global'). Parenthesizing
        // keeps the alias qualifier out of the format-clause scan and still coexists
        // with alignment/format clauses. Nested positions do not need parentheses, but
        // wrapping whenever an AliasQualifiedNameSyntax is present is always safe.
        // Alignment widths are integer expressions and hit the same ':' scan, so they
        // need the same wrapping; format clauses are literal text and need none.
        ExpressionSyntax parenthesizedExpression = ParenthesizeIfAliasQualified(interpolation.Expression);
        if (!ReferenceEquals(parenthesizedExpression, interpolation.Expression))
        {
            interpolation = interpolation.WithExpression(parenthesizedExpression);
        }

        InterpolationAlignmentClauseSyntax alignmentClause = interpolation.AlignmentClause;
        if (alignmentClause != null)
        {
            ExpressionSyntax parenthesizedAlignment = ParenthesizeIfAliasQualified(alignmentClause.Value);
            if (!ReferenceEquals(parenthesizedAlignment, alignmentClause.Value))
            {
                interpolation = interpolation.WithAlignmentClause(
                    alignmentClause.WithValue(parenthesizedAlignment));
            }
        }

        return interpolation;
    }

    private static ExpressionSyntax ParenthesizeIfAliasQualified(ExpressionSyntax expression)
    {
        if (expression is ParenthesizedExpressionSyntax)
        {
            return expression;
        }

        foreach (SyntaxNode descendant in expression.DescendantNodesAndSelf())
        {
            if (descendant is AliasQualifiedNameSyntax)
            {
                return SyntaxFactory.ParenthesizedExpression(expression);
            }
        }

        return expression;
    }
}
