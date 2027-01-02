using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Brings the initializer of an added field, property or event into the form that runs in a shim. It
/// may run in the shim of any member, of any file, so nothing in it may depend on where it stands.
/// </summary>
internal sealed class AddedInitializerRewriter : CSharpSyntaxRewriter
{
    private readonly SemanticModel _semanticModel;
    private readonly ConditionalCalls _conditionalCalls;

    private AddedInitializerRewriter(WorkerSourceUnit sourceUnit)
    {
        _semanticModel = sourceUnit.SemanticModel;
        _conditionalCalls = sourceUnit.ConditionalCalls;
    }

    /// <summary>
    /// The form of the initializer that a shim can hold, or null for a member without one.
    /// </summary>
    internal static ExpressionSyntax RewriteOrNull(WorkerSourceUnit sourceUnit, ExpressionSyntax initializer)
    {
        return (ExpressionSyntax)new AddedInitializerRewriter(sourceUnit).Visit(initializer);
    }

    public override SyntaxNode Visit(SyntaxNode node)
    {
        return _conditionalCalls.FindReplacementOrNull(node) ?? base.Visit(node);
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
                ? ShimNameClash.FullNameOrNull(visited, symbol) ?? visited
                : visited;
    }
}
